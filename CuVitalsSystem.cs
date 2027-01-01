using System;
using System.Collections.Generic;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using CasualtiesUnescaped.Coop;
using CasualtiesUnescaped.Effects;
using CasualtiesUnescaped.Patches;
using Comfort.Common;
using EFT;
using EFT.Ballistics;
using EFT.HealthSystem;
using EFT.InputSystem;
using EFT.InventoryLogic;
using EFTEffectManager;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// Owns the raid-time loop: advances <see cref="CuVitals"/>, maps values to
    /// moodle tiers, and adds/removes the registered effects through EFTEffectManager.
    /// </summary>
    internal sealed class CuVitalsSystem
    {
        private const float TickInterval = 0.5f;
        private const float CarriedSaveInterval = 60f;
        private const EBodyPart EffectPart = EBodyPart.Head;

        /// <summary>GUID of Winter Outbreak, which owns a native-temperature cold system.</summary>
        internal const string WinterOutbreakGuid = "com.harmonyzt.winteroutbreak";

        private static readonly float[] ColdThresholds = { 35.5f, 34.0f, 32.5f, 28.0f };
        private static readonly float[] HeatThresholds = { 38.0f, 39.0f, 40.25f, 41.5f };
        private static readonly float[] TraumaThresholds = { 10f, 25f, 45f, 80f };
        private static readonly float[] DepressionThresholds = { -10f, -30f, -50f, -75f };

        private static readonly float[] HappinessThresholds = { 10f, 30f, 50f, 75f };

        // On the number the player sees. Later than C:U's 80, 60, 40, 17.5 and 75, 60, 40, 20.
        private static readonly float[] HungerThresholds = { 75f, 55f, 35f, 15f };
        private static readonly float[] ThirstThresholds = { 70f, 55f, 37.5f, 17.5f };
        private static readonly float[] FatigueThresholds = { 35f, 25f, 15f, 7f };
        private static readonly float[] WetnessThresholds = { 5f, 20f, 45f, 70f };
        private static readonly float[] PainThresholds = { 10f, 30f, 55f, 80f };
        private static readonly float[] InfectionThresholds = { 25f, 40f, 60f, 80f };
        private static readonly float[] SepsisThresholds = { 88f, CuVitals.SevereSepsisFrom, CuVitals.SepticShockFrom };
        private static readonly float[] ExertionThresholds = { 30f, 50f, 65f, 85f };
        private static readonly float[] SicknessThresholds = { 10f, 30f, 50f, 75f };
        private static readonly float[] HearingThresholds = { 15f, 40f, 70f };
        private static readonly float[] ConsciousnessThresholds = { 90f, 72f, 55f, 30f, 20f };
        private static readonly float[] EyeDebrisThresholds = { 8f, 35f, 70f };
        private static readonly float[] ArmorTraumaThresholds = { 10f, 35f, CuArmorTrauma.Battered };

        private static readonly float[] HypotensionThresholds = { 110f, 96f, 83f, 60f };
        private static readonly float[] HypoxemiaThresholds = { 90f, 75f, 60f, 45f };
        private static readonly float[] BrainThresholds = { 95f, 80f, 60f, 30f };
        private static readonly float[] BrainBleedThresholds = { 10f, CuHeadTrauma.ConfusedFrom };
        private static readonly float[] ArrhythmiaThresholds = { 15f, 50f, 75f };
        private static readonly float[] OpioidThresholds = { 5f, 20f, 50f, 80f };
        private static readonly float[] WithdrawalThresholds = { -5f, -15f, -25f, -34f };
        private static readonly float[] InternalBleedingThresholds = { 5f, 26f, 51f, 76f };
        private static readonly float[] TachycardiaThresholds = { 110f, 160f, 200f };
        private static readonly float[] BradycardiaThresholds = { 60f, 40f };
        private static readonly float[] BreathingThresholds = { 90f, 50f, 10f };

        private const float HeadKnockPerDamage = 1.6f;
        private const float BlastKnock = 70f;
        private const float WetBed = 20f;
        private const float RevivedBrain = 60f;
        private const float InsideShareOfHit = 0.15f;
        private const float InsideFromBlast = 25f;

        /// <summary>An overdose makes you cold, but does not freeze you to death by itself.</summary>
        private const float DrugCoolingLimit = 33f;

        private static readonly float[] OverfedThresholds = { 100.01f, 120f };
        private static readonly float[] OverhydratedThresholds = { 100.01f, 125f, 175f };
        private static readonly float[] UnderweightThresholds = { -15f, -30f, -40f, -50f };
        private static readonly float[] OverweightThresholds = { 15f, 30f, 40f, 50f };
        private static readonly float[] AdrenalineThresholds = { 20f, 65f };

        // C:U's antiseptic injection: 10 at once, then 400 seconds of disinfection.
        private const float BalmAmount = 10f;

        private static readonly Dictionary<string, float> Balms = new Dictionary<string, float>
        {
            ["5755383e24597772cb798966"] = 400f, // Vaseline
            ["5751a89d24597722aa0e8db0"] = 300f // Golden Star
        };

        // C:U's antibiotic pills work for 500 seconds a dose.
        private const string Augmentin = "590c695186f7741e566b64a2";
        private const float AntibioticAmount = 15f;
        private const float AntibioticSeconds = 500f;

        private const float SecondDoseSeconds = 20f;
        private const string DoseSound = "mindwipe.ogg";

        private readonly CuConfig _config;
        private readonly ManualLogSource _log;
        private readonly CuVitals _vitals = new CuVitals();
        private readonly Dictionary<Type, EffectRegistration> _byType = new Dictionary<Type, EffectRegistration>();

        /// <summary>
        /// Effects we currently want active. The penalty providers read this instead of
        /// searching the health controller for every effect on each refresh.
        /// </summary>
        private readonly HashSet<Type> _active = new HashSet<Type>();

        /// <summary>
        /// What a kit does to you. Pain is added to the operated part over the whole operation, and about 14 of it fades
        /// meanwhile. Shock adds up over operations, fades by 0.09 a minute, and above 0.66 you pass out.
        /// </summary>
        private readonly record struct SurgeryKit(float Pain, float PainLimit, float Shock);

        // The second CMS in a row knocks you out, but only the third Surv12.
        private static readonly SurgeryKit OtherKit = new SurgeryKit(60f, 62f, 0.4f);

        private static readonly Dictionary<string, SurgeryKit> SurgeryKits = new Dictionary<string, SurgeryKit>
        {
            ["5d02778e86f774203e7dedbe"] = new SurgeryKit(95f, 73f, 0.5f), // CMS
            ["5d02797c86f774203f38e30a"] = new SurgeryKit(45f, 50f, 0.31f) // Surv12
        };

        // What the worst possible sewing leaves behind, and the chance that even a slightly bad seam bleeds.
        private const float MessInfection = 20f;
        private const float MessBleedChance = 0.25f;

        private readonly CuSurgery _surgery;
        private readonly CuSplinting _splinting;
        private readonly CuConsciousness _consciousness = new CuConsciousness();
        private readonly CuLimpBody _limp;
        private readonly CuDying _dying;
        private readonly CuBrainFits _fits;
        private readonly CuUnwilling _unwilling;
        private readonly CuConcussion _concussion = new CuConcussion();
        private readonly CuSpeakerBlock _voice;
        private readonly CuVomitView _vomitView;
        private readonly CuVomitFx _vomitFx;
        private readonly CuSway _sway;
        private readonly CuGlass _glass;
        private readonly CuBarbs _barbs;
        private readonly CuFall _fall;
        private readonly CuLensDirt _lensDirt = new CuLensDirt();
        private readonly CuEyeDebris _eyes;
        private readonly CuHomeward _homeward;
        private readonly CuArmorTrauma _armor;
        private bool _armorFailed;
        private bool _silent;
        private bool _dark;
        private bool _deathPlayed;

        private Player _player;
        private float _accumulator;
        private float _carriedTimer;
        private float _shakeTimer;
        private bool _useNativeTemperature;

        private readonly CuCloseKills _closeKills = new CuCloseKills();
        private readonly CuSeverity _severity = new CuSeverity();

        /// <summary>Tarkov's body figure must not hide itself now.</summary>
        internal bool HoldsHealthPanel => _severity.HoldsPanel;

        private readonly Dictionary<Type[], int> _levels = new Dictionary<Type[], int>();

        internal CuVitals Vitals => _vitals;

        internal CuConsciousness Consciousness => _consciousness;

        internal CuDying Dying => _dying;

        internal CuBrainFits Fits => _fits;

        internal CuUnwilling Unwilling => _unwilling;

        internal CuFall Fall => _fall;

        internal CuSurgery Surgery => _surgery;

        internal CuSplinting Splinting => _splinting;

        internal CuEyeDebris EyeDebris => _eyes;

        internal CuArmorTrauma ArmorTrauma => _armor;

        internal CuMindwipe Hollow { get; }

        /// <summary>0 to 1, dirt on the lens after a blast.</summary>
        internal float LensDirt => _lensDirt.Amount;

        /// <summary>How far body temperature is off, either way. 0 is fine, 4 is deadly.</summary>
        internal int TemperatureTier => Mathf.Max(LevelBelow(_vitals.Temperature, ColdThresholds), LevelAbove(_vitals.Temperature, HeatThresholds));

        /// <summary>0 is fine, 4 is deadly.</summary>
        internal int PressureTier => LevelBelow(_vitals.Blood.Pressure, HypotensionThresholds);

        internal Player LocalPlayer => _player;

        /// <summary>True while the player is awake and allowed to make a sound.</summary>
        internal bool CanSpeak => IsTracking && !_silent && !_voice.Active && _consciousness.Conscious && !_dying.IsDying && !_dying.IsLastStand;

        /// <summary>False when bleeding must hurt the way it does in the plain game.</summary>
        internal bool SimulatesBlood => _config.Enabled.Value && _config.BloodLossSpeed.Value > 0f && IsTracking;

        /// <summary>True while the player cannot act: unconscious, or the body is still on the ground.</summary>
        internal bool BlocksInput => IsTracking && (_limp.IsDown || !_consciousness.Conscious);

        /// <summary>True while vomiting builds up and the view sinks by itself. Walking still works.</summary>
        internal bool DragsView => _vomitView.Dragging && IsTracking;

        /// <summary>True from blacking out until the body lies still again, so that getting it back is never seen.</summary>
        internal bool ScreenDark => IsTracking && _dark;

        internal bool IsLocal(Player player)
        {
            return player != null && player == _player;
        }

        /// <summary>A broken spine: no running, jumping or climbing.</summary>
        internal bool SpineBroken => IsTracking && _vitals.Bones.SpineBroken;

        /// <summary>True until the first vitals step of a raid, which sets the starting values.</summary>
        internal bool JustStarted { get; private set; } = true;

        /// <summary>True while the local player is alive in a raid and being tracked.</summary>
        internal bool IsTracking
        {
            get
            {
                ActiveHealthController health = _player == null ? null : _player.ActiveHealthController;
                return health != null && health.IsAlive;
            }
        }

        /// <param name="installIcons">Puts the item icon hooks in place, the first time they are needed.</param>
        internal CuVitalsSystem(CuConfig config, IEnumerable<EffectRegistration> registrations, ManualLogSource log, Func<bool> installIcons)
        {
            Hollow = new CuMindwipe(log, installIcons);
            _config = config;
            _log = log;
            _limp = new CuLimpBody(log);
            _surgery = new CuSurgery(config, log);
            _splinting = new CuSplinting(config, log, _vitals);
            _dying = new CuDying(config, log, _vitals, _consciousness);
            _unwilling = new CuUnwilling(config, log);
            _fits = new CuBrainFits(config, log, _vitals, _unwilling);
            _voice = new CuSpeakerBlock(log);
            _vomitView = new CuVomitView(log);
            _vomitFx = new CuVomitFx(log);
            _sway = new CuSway(log);
            _eyes = new CuEyeDebris(log);
            _glass = new CuGlass(config, log, _vitals, _eyes);
            _barbs = new CuBarbs(config, _vitals, _glass);
            _fall = new CuFall(config, log, _vitals, _consciousness, _concussion, _glass, _limp);
            _homeward = new CuHomeward(log, _vitals);
            _lethalStim = new CuLethalStim(log);
            _plainDrinks = new CuPlainDrinks(log);
            _armor = new CuArmorTrauma(config, _vitals, _consciousness, _fall);

            foreach (EffectRegistration registration in registrations)
            {
                _byType[registration.EffectType] = registration;
            }

            _vitals.Reset(config);
            RegisterPenaltyProviders();
        }

        internal void OnHit(HitInfo hit)
        {
            if (hit == null || _player == null || hit.Player != _player)
            {
                return;
            }

            if (_dying.Guarding)
            {
                return;
            }

            _surgery.Jolt();
            _splinting.Jolt();

            // Barbed wire tears the skin, nothing deeper.
            if (hit.DamageType == EDamageType.Barbed)
            {
                return;
            }

            // What a helmet stopped counts by its force, a moment later.
            bool stopped = _armor.OnHit(hit);

            // A limp fall has already done all of this, with C:U's own numbers.
            if (_fall.Hurting)
            {
                _vitals.RegisterHit(hit.Damage, _config);
                return;
            }

            _vitals.RegisterHit(hit.Damage, _config);
            if (!_dying.IsDying && !_dying.IsLastStand)
            {
                _vitals.Bones.OnHit(hit, _vitals, _config);
                _vitals.Arteries.OnHit(hit);
                if (!stopped)
                {
                    _vitals.Skull.OnHit(hit, _config);
                }
            }

            if (hit.BodyPart == EBodyPart.Head)
            {
                _consciousness.Knock(hit.Damage * HeadKnockPerDamage);
                _concussion.OnHeadHit(hit.Damage);
            }

            // C:U: a hard hit to the body bleeds inside two times out of three.
            if (hit.Damage > 0f && UnityEngine.Random.value < 0.66f && (hit.BodyPart == EBodyPart.Chest || hit.BodyPart == EBodyPart.Stomach))
            {
                _vitals.HurtInside(hit.Damage * InsideShareOfHit);
            }
        }

        /// <summary>Called right before Tarkov deals the damage of a bullet that armour has stopped.</summary>
        internal void OnArmorStopped(DamageInfo damage, EBodyPart part)
        {
            if (_config.Enabled.Value && _config.ArmorTrauma.Value > 0f)
            {
                _armor.Note(damage, part);
            }
        }

        /// <summary>A surgery kit at work. Its pain stays just below what knocks you out by itself.</summary>
        /// <param name="share">Part of the operation done since the last call.</param>
        internal void OnSurgery(string kit, EBodyPart part, float share)
        {
            if (_player == null || _dying.IsDying || _dying.IsLastStand)
            {
                return;
            }

            _surgery.Report();
            SurgeryKit used = KitOf(kit);
            _vitals.HurtPart(part, used.Pain * _surgery.PainFactor * share, used.PainLimit);
            _consciousness.Operate(used.Shock, share, SmokerHook.HasRealPainkiller(_player.ActiveHealthController, out _));
        }

        private static SurgeryKit KitOf(string template)
        {
            return template != null && SurgeryKits.TryGetValue(template, out SurgeryKit kit) ? kit : OtherKit;
        }

        internal void OnSurgeryStarted(EBodyPart part, float seconds)
        {
            _splinting.Drop();
            _consciousness.BeginOperation();
            if (_config.Enabled.Value && IsTracking && !_dying.IsDying && !_dying.IsLastStand)
            {
                _surgery.Begin(part, seconds);
            }
        }

        /// <param name="completed">False when it was cancelled: the part is still gone, and nothing was sewn into it.</param>
        internal void OnSurgeryEnded(EBodyPart part, bool completed)
        {
            _consciousness.EndOperation(_surgery.ShockFactor);
            float mess = _surgery.End();
            if (completed)
            {
                _vitals.Splints.Mend(part);
            }

            if (!completed || mess <= 0f || _player == null)
            {
                return;
            }

            _vitals.Infection = Mathf.Min(100f, _vitals.Infection + mess * MessInfection);

            // The part has one point of health now. A bleed that takes health would destroy it again at once.
            if (SimulatesBlood && _config.BleedingDamage.Value <= 0f && UnityEngine.Random.value < MessBleedChance + mess)
            {
                EffectsManager.ApplyBleed(_player.ActiveHealthController, part);
            }
        }

        internal void OnSplintStarted(EBodyPart part, CuSplintKind kind)
        {
            _splinting.Drop();
            if (!_config.Enabled.Value || !IsTracking || _dying.IsDying || _dying.IsLastStand)
            {
                return;
            }

            _splinting.Begin(_vitals.Splints.Prepare(_player.ActiveHealthController, part), kind);
        }

        /// <param name="completed">False when it was cancelled: the limb is still broken.</param>
        internal void OnSplintEnded(EBodyPart part, CuSplintKind kind, bool completed)
        {
            if (!completed || !_config.Enabled.Value)
            {
                _splinting.Drop();
                return;
            }

            _vitals.Splints.Fasten(part, kind);
            _splinting.Applied();
        }

        /// <summary>Called right before the game's own death code.</summary>
        internal void OnPlayerDying(Player player)
        {
            if (CuCoop.IsRemote(player, out CuRemoteBody remote))
            {
                remote.OnDying();
                return;
            }

            if (IsLocal(player))
            {
                // Before the game's own death cry.
                _voice.Release(false);
                _fits.Clear();
                EndVomit();
                EndHollow();
                _limp.Release(true);
                if (!_deathPlayed)
                {
                    // Two hooks can report the same death.
                    _deathPlayed = true;
                    CasualtiesUnescapedPlugin.Soundtrack?.StopOwn(DoseSound);
                    CasualtiesUnescapedPlugin.Soundtrack?.PlayCue("DrawYourLastBreath2.ogg", 0.31f);
                }
            }
        }

        /// <summary>After everything else has moved: the view follows a falling body.</summary>
        internal void LateUpdate()
        {
            _fits.Watch();
            _limp.LateTick();
            _vomitFx.LateTick();
        }

        /// <summary>The mouse works again and nothing more comes out. Puddles stay.</summary>
        private void EndVomit()
        {
            _vomitView.End();
            StopVomitStream();
        }

        private float _vomitUntil;

        private void StopVomitStream()
        {
            _vomitFx.StopStream();
            if (Time.time < _vomitUntil)
            {
                _vomitUntil = 0f;
                CuCoop.ShareOwn(new CuMessage
                {
                    Kind = CuMessageKind.VomitStop
                });
            }
        }

        internal void Update()
        {
            if (!_config.Enabled.Value)
            {
                if (!ReferenceEquals(_player, null))
                {
                    SaveCarried();
                    _vomitFx.Clear();
                }

                if (_player != null)
                {
                    AbandonDying();
                    WakeForGood();
                    ClearAll(_player.ActiveHealthController);
                }

                _player = null;
                _dying.Reset(null);

                return;
            }

            // A headless host's own player only stands around, nothing may happen to it.
            Player player = CuCoop.IsHeadless || IsVisiting(EffectsManager.RaidPlayer) ? null : EffectsManager.RaidPlayer;
            if (player == null || player.ActiveHealthController == null)
            {
                if (!ReferenceEquals(_player, null))
                {
                    SaveCarried();
                    WakeForGood();
                    _vomitFx.Clear();
                    _player = null;
                    _dying.Reset(null);
                    _active.Clear();
                    _accumulator = 0f;
                }

                return;
            }

            if (player != _player)
            {
                WakeForGood();
                _vomitFx.Clear();
                if (_player != null)
                {
                    ClearAll(_player.ActiveHealthController);
                }

                _player = player;
                _active.Clear();
                _vitals.Reset(_config);
                _concussion.Reset();
                _dying.Reset(player);
                JustStarted = true;
                _wasAlive = true;
                _deathPlayed = false;
                _closeKills.Reset();
                _glass.Reset();
                _barbs.Reset();
                _fall.Reset();
                _lensDirt.Reset();
                _eyes.Reset();
                _homeward.Reset();
                _armor.Reset();
                _sway.Reset();
                _severity.Reset();
                _levels.Clear();
                _useNativeTemperature = ResolveTemperatureSource();
                _accumulator = 0f;
                _carriedTimer = 0f;
                FoodHook.ForgetMeals();
            }

            FollowRevival(player);
            _vitals.ReadBars(player.ActiveHealthController);
            FeelCloseKills(player);
            TickConsciousness(player);
            KeepTicking(player);
            _lensDirt.Tick(Time.deltaTime);
            _eyes.Tick(Time.deltaTime);
            _homeward.Tick(player, _config.AlmostHome.Value && !JustStarted && player.ActiveHealthController.IsAlive && !_dying.IsDying && !_dying.IsLastStand);
            if (player.ActiveHealthController.IsAlive && !_dying.IsDying && !_dying.IsLastStand)
            {
                _glass.Tick(player, _limp.IsDown);
            }

            _accumulator += Time.deltaTime;
            if (_accumulator < TickInterval)
            {
                return;
            }

            float step = _accumulator;
            _accumulator = 0f;

            _lethalStim.Disarm();
            _plainDrinks.Tick(_config.PlainFoodAndDrink.Value);
            _vitals.Update(player, player.ActiveHealthController, step, _config, _useNativeTemperature);
            TickConcussion(player, step);
            ApplyTiers(player.ActiveHealthController);
            _severity.Tick(player.IsInventoryOpened);
            JustStarted = false;

            _carriedTimer += step;
            if (_carriedTimer >= CarriedSaveInterval)
            {
                _carriedTimer = 0f;
                SaveCarried();
            }
        }

        private readonly CuLethalStim _lethalStim;
        private readonly CuPlainDrinks _plainDrinks;
        private Player _checkedPlayer;
        private GameWorld _checkedWorld;
        private bool _visiting;

        /// <summary>
        /// The hideout and a visit to a trader each have a player and a world of their own. A plain "is" does not see that: the object arrives
        /// wrapped as an ordinary Player, only a native cast knows better.
        /// </summary>
        private bool IsVisiting(Player player)
        {
            if (player == null)
            {
                return false;
            }

            GameWorld world = Singleton<GameWorld>.Instance;
            if (player == _checkedPlayer && world == _checkedWorld)
            {
                return _visiting;
            }

            _checkedPlayer = player;
            _checkedWorld = world;
            _visiting = player.TryCast<HideoutPlayer>() != null || player.TryCast<NarratePlayer>() != null
                                                                || (world != null && (world.TryCast<HideoutGameWorld>() != null || world.TryCast<NarrateGameWorld>() != null))
                                                                || string.Equals(player.Location, "hideout", StringComparison.OrdinalIgnoreCase);
            if (_visiting)
            {
                _log.LogInfo("Casualties Unescaped: this is the hideout or a trader, not a raid. Staying off.");
            }

            return _visiting;
        }

        private bool _wasAlive;

        /// <summary>
        /// With Fika a teammate can bring you back. Your blood and brain come back far enough to stay up
        /// </summary>
        private void FollowRevival(Player player)
        {
            bool alive = player.ActiveHealthController.IsAlive;
            if (alive && !_wasAlive && !JustStarted)
            {
                _vitals.Blood.Revive(Mathf.Max(_vitals.Blood.Brain, RevivedBrain));
                _vitals.InternalBleeding *= 0.3f;
                _vitals.EaseLungs();
                _vitals.Drugs.Ease();
                _vitals.Clots.Reset();
                _vitals.Smoking.Ease();
                _vitals.Skull.Reset();
                _vitals.Vomit.Stop();
                _consciousness.Reset();
                _deathPlayed = false;
                ResendEffects();
            }

            _wasAlive = alive;
        }

        /// <summary>
        /// Fika leaves out a player whose component is off, and it is while limp
        /// </summary>
        private void KeepTicking(Player player)
        {
            if (CuCoop.Active && _limp.IsLimp && !player.enabled)
            {
                player.UpdateTick();
            }
        }

        /// <summary>The ragdoll has the local body. The others then get its pose.</summary>
        internal bool IsBodyLimp => _limp.IsLimp;

        internal bool IsVoiceSilent => _voice.Active;

        /// <summary>Takes every effect away. The next step puts them back, as if they were new to the others.</summary>
        internal void ResendEffects()
        {
            ActiveHealthController health = _player == null ? null : _player.ActiveHealthController;
            if (health == null)
            {
                return;
            }

            foreach (Type[] group in CuGroups.All)
            {
                foreach (Type type in group)
                {
                    if (_byType.TryGetValue(type, out EffectRegistration registration) && registration.Find(health, EffectPart) != null)
                    {
                        _active.Remove(type);
                        registration.Remove(health, EffectPart);
                    }
                }
            }

            SetOnLimbs(health, false);
            _active.Clear();
        }

        /// <summary>Removes every CU effect and unregisters the penalty providers. Safe to call twice.</summary>
        internal void Dispose()
        {
            AbandonDying();
            WakeForGood();
            _vomitFx.Clear();
            if (_player != null)
            {
                SaveCarried();
                ClearAll(_player.ActiveHealthController);
                _player = null;
            }

            EffectsManager.MovementSpeedPenalties.Remove(CasualtiesUnescapedPlugin.PluginGuid);
            EffectsManager.ErgonomicsPenalties.Remove(CasualtiesUnescapedPlugin.PluginGuid);
        }

        private void TickConsciousness(Player player)
        {
            if (!player.ActiveHealthController.IsAlive)
            {
                _voice.Release(false);
                _fits.Clear();
                _surgery.Drop();
                _splinting.Drop();
                _unwilling.Drop();
                EndVomit();
                _limp.Release(true);
                _fall.Reset();
                _dark = false;
                return;
            }

            ReadKeys();

            float stamina = player.Physical == null ? 1f : EffectsManager.GetStaminaFraction(player);
            if (!JustStarted && !_dying.IsLastStand)
            {
                TickBlood(player, stamina);
            }

            _dying.Tick(_limp.IsDown);
            if (!player.ActiveHealthController.IsAlive)
            {
                EndVomit();
                return;
            }

            _vitals.AdrenalineRising = _dying.LastStandActive;
            if (Focused && !JustStarted)
            {
                _vitals.Focus(Time.deltaTime);
            }

            TickArmor();
            TickBodyChemistry(player);
            _consciousness.Tick(_vitals, stamina, _vitals.Misery, SleepQuality(player), Time.deltaTime, _config);

            bool conscious = _consciousness.Conscious;
            TickHollow(conscious);
            TickFits(player, conscious);
            TickFall(player);
            if (_consciousness.Down || _fall.Active || _limp.IsDown || _dying.IsDying)
            {
                // Before the hands are emptied, so that it falls instead of vanishing with them.
                SmokerHook.DropCigarette();
            }

            _limp.Tick(player, _consciousness.Down || _fall.Active, _config.LimpBody.Value);
            _dying.LimpFromFall = _limp.IsFalling;
            TickVomitView(player, conscious);
            _sway.Tick(player, Mathf.Max(_vitals.Alcohol.Sway, _vitals.Smoking.Sway), !JustStarted && conscious && !_limp.IsDown && !_vomitView.Dragging && !_dying.IsDying && !_dying.IsLastStand);

            bool able = conscious && !_limp.IsDown && !_dying.IsDying && !_dying.IsLastStand && !_vitals.Regrowth.EyesGone;
            _unwilling.Tick(player, able && !JustStarted && !Hollow.Active, ActiveTier(CuGroups.Depression));
            _surgery.Tick(player, able, _vitals.Pain, _consciousness.Level * 0.01f);
            _splinting.KeepGoing();
            _splinting.Tick(player, able, _vitals.Pain, _consciousness.Level * 0.01f);

            // Silent until the body is up again.
            _silent = !conscious || _dying.IsDying || _dying.IsLastStand || Hollow.Active || (_silent && _limp.IsDown);
            _voice.Tick(player, _silent);
            _dark = _consciousness.Out || _limp.IsSettling || _fall.Blinking || (_dark && _limp.IsDown);
        }

        /// <summary>An error here costs blunt trauma for this session, never the rest of the mod.</summary>
        private void TickArmor()
        {
            if (_armorFailed)
            {
                return;
            }

            try
            {
                _armor.Tick(!JustStarted && !_dying.IsDying && !_dying.IsLastStand, _consciousness.Conscious, Time.deltaTime);
            }
            catch (Exception exception)
            {
                _armorFailed = true;
                _armor.Reset();
                _log.LogError($"Casualties Unescaped: blunt trauma failed, none from now on: {exception}");
            }

            _vitals.HeadAche = _armor.HeadAche;
            _vitals.ChestAche = _armor.ChestAche;
            _vitals.BlowBreathLoss = _armor.BreathLoss;
        }

        private bool _fallFailed;

        /// <summary>An error here costs the limp falls of this session, never the rest of the mod.</summary>
        private void TickFall(Player player)
        {
            if (_fallFailed)
            {
                return;
            }

            try
            {
                StepFall(player);
            }
            catch (Exception exception)
            {
                _fallFailed = true;
                _fall.Reset();
                _log.LogError($"Casualties Unescaped: falling failed, Tarkov's own falls from now on: {exception}");
            }
        }

        private void StepFall(Player player)
        {
            bool dying = _dying.IsDying;
            bool able = !JustStarted && !dying && !_dying.IsLastStand && _dying.IsSafePlace();
            _fall.Tick(player, able, dying);
            if (_vitals.Alcohol.Trips(able && player.IsSprintEnabled && !_limp.IsDown, Time.deltaTime))
            {
                if (!_fall.Trip(player, able))
                {
                    CuBodyActs.Shake(0.4f, 0.8f);
                    DrainStamina(player.Physical?.Stamina, 0.3f);
                }
            }
        }

        /// <summary>A head this badly hurt puts you out for a while. You come round groggy, healed or not.</summary>
        private void TickConcussion(Player player, float step)
        {
            bool able = !JustStarted && player.ActiveHealthController.IsAlive && !_dying.IsDying && !_dying.IsLastStand;
            bool drop = _concussion.Step(_vitals.Concussed, _vitals.HeadDamage, _consciousness.Conscious, able, step);
            float seconds = _config.ConcussionSeconds.Value;
            if (!drop || seconds <= 0f)
            {
                return;
            }

            _consciousness.KnockOut(seconds);
        }

        /// <summary>C:U's mindwipe: a last fit, out cold, and for a while nothing is left of you, not even pain.</summary>
        private void TickHollow(bool conscious)
        {
            bool before = Hollow.Active;
            if (Hollow.Tick(conscious, _config.HollowMinutes.Value * 60f) && !_dying.IsDying && !_dying.IsLastStand)
            {
                _vitals.EasePain(100f);
                _consciousness.KnockOut(CuMindwipe.OutSeconds);
            }

            if (Hollow.Active)
            {
                if (!before)
                {
                    float room = Mathf.Max(0f, _vitals.Blood.Brain - CuMindwipe.BrainFloor);
                    _vitals.Blood.HurtBrain(Mathf.Min(CuMindwipe.BrainLoss, room));
                }

                _vitals.EasePain(100f * Time.deltaTime);
            }

            _vitals.Hollow = Hollow.Active;
        }

        private void EndHollow()
        {
            Hollow.End();
            _vitals.Hollow = false;
        }

        /// <summary>After the body, so that a fall in this same frame already gives the view back.</summary>
        private void TickVomitView(Player player, bool conscious)
        {
            CuVomit vomit = _vitals.Vomit;
            bool wanted = vomit.BuildingUp && conscious && !_limp.IsDown && !_dying.IsDying && !_dying.IsLastStand;
            _vomitView.Tick(player, wanted && _config.VomitDragView.Value, vomit.Progress);
            if (wanted && _config.VisibleVomit.Value)
            {
                _vomitFx.Prepare(vomit.IsBlood);
            }

            if (!conscious || _limp.IsDown)
            {
                StopVomitStream();
            }
        }

        private void TickFits(Player player, bool conscious)
        {
            try
            {
                bool awake = conscious && !_dying.IsDying && !_dying.IsLastStand;
                _fits.Tick(player, awake, FitsAllowed);
            }
            catch (Exception exception)
            {
                _fits.Clear();
                if (!_fitsFailed)
                {
                    _fitsFailed = true;
                    _log.LogError($"Casualties Unescaped: a brain damage fit failed: {exception}");
                }
            }
        }

        private bool _fitsFailed;

        private bool FitsAllowed => !_limp.IsDown && _dying.IsSafePlace();

        /// <summary>Stands still while someone else protects the player, for example a cutscene.</summary>
        private void TickBlood(Player player, float stamina)
        {
            if (_dying.IsDying || _dying.Guarding || player.ActiveHealthController.DamageCoeff > 0f)
            {
                _vitals.Blood.Tick(_vitals, stamina, _consciousness.Level, _dying.IsDying, Time.deltaTime);
            }
        }

        /// <summary>Drugs work on you while you are out too, but you only vomit awake.</summary>
        private void TickBodyChemistry(Player player)
        {
            if (JustStarted || _dying.IsDying || _dying.IsLastStand)
            {
                _vitals.Vomit.Stop();
                _lastStamina = -1f;
                return;
            }

            _vitals.Regrowth.Tick(_vitals, Time.deltaTime);
            _vitals.Bones.Tick(player, _vitals, _consciousness.Conscious && !_limp.IsDown, Time.deltaTime);
            _vitals.Skull.Tick(player, _vitals, Time.deltaTime);

            // Like the blood, drugs stand still while someone else protects the player.
            if (_dying.Guarding || player.ActiveHealthController.DamageCoeff > 0f)
            {
                _vitals.Drugs.Tick(_vitals, _consciousness.Knock, Time.deltaTime);
            }

            TickAlcohol(player);
            FollowStims();
            TickSmoking(player);
            FollowClots(player.ActiveHealthController);

            _shakeTimer -= Time.deltaTime;
            if (_vitals.Drugs.Shake > 0f && _shakeTimer <= 0f)
            {
                _shakeTimer = 1f;
                CuBodyActs.Shake(_vitals.Drugs.Shake * 0.3f, 2f);
            }

            if (_vitals.WantedStaminaLoss > 0f)
            {
                DrainStamina(player.Physical?.Stamina, Mathf.Min(1f, _vitals.WantedStaminaLoss));
                _vitals.WantedStaminaLoss = 0f;
            }

            if (_vitals.WantedCooling > 0f)
            {
                float cooling = Mathf.Min(_vitals.WantedCooling, _vitals.Temperature - DrugCoolingLimit);
                _vitals.WantedCooling = 0f;
                if (cooling > 0f)
                {
                    if (_useNativeTemperature)
                    {
                        player.ActiveHealthController.ChangeTemperature(-cooling);
                    }

                    _vitals.Temperature -= cooling;
                }
            }

            if (_vitals.WantedWarming > 0f)
            {
                if (_useNativeTemperature)
                {
                    player.ActiveHealthController.ChangeTemperature(_vitals.WantedWarming);
                }

                _vitals.Temperature += _vitals.WantedWarming;
                _vitals.WantedWarming = 0f;
            }

            if (_vitals.WantedStaminaGain > 0f)
            {
                RaiseStamina(player, _vitals.WantedStaminaGain);
                _vitals.WantedStaminaGain = 0f;
            }

            _lastStamina = player.Physical?.Stamina?.Current ?? -1f;

            if (!_consciousness.Conscious || _limp.IsDown)
            {
                _vitals.Vomit.Stop();
                return;
            }

            if (_vitals.Vomit.Tick(_vitals, Time.deltaTime, _config.VomitPause.Value, PlayVomitSound))
            {
                _vomitView.End();
                bool visible = _config.VisibleVomit.Value;
                _vomitUntil = Time.time + 1f;
                CuCoop.ShareOwn(new CuMessage
                {
                    Kind = CuMessageKind.Vomit,
                    Blood = _vitals.Vomit.IsBlood,
                    OwnPuddle = !visible
                });
                if (visible)
                {
                    _vomitFx.Begin(_vitals.Vomit.IsBlood, true, CuCoop.SharePuddle);
                }

                CuBodyActs.SayCough();
            }
        }

        private void TickAlcohol(Player player)
        {
            CuAlcohol alcohol = _vitals.Alcohol;
            if (!_config.Drunkenness.Value)
            {
                alcohol.Reset();
                return;
            }

            alcohol.Tick(_vitals, _consciousness.Conscious && !_limp.IsDown, _consciousness.Sleeping && !_consciousness.Conscious, alcohol.HungOver && Daylight(player),
                Time.deltaTime);
            if (alcohol.WantedKnockOut > 0f)
            {
                _consciousness.KnockOut(alcohol.WantedKnockOut);
                alcohol.WantedKnockOut = 0f;
            }
        }

        private float _lastStamina = -1f;

        private void TickSmoking(Player player)
        {
            CuSmoking smoking = _vitals.Smoking;
            if (!SmokerHook.Active)
            {
                smoking.Reset();
                return;
            }

            smoking.Tick(_vitals, _consciousness.Conscious && !_limp.IsDown, _config, Time.deltaTime);
            if (smoking.WantedKnockOut > 0f)
            {
                _consciousness.KnockOut(smoking.WantedKnockOut);
                smoking.WantedKnockOut = 0f;
            }

            // Slower to get your breath back: a part of what came back since the last frame is taken again.
            Stamina stamina = player.Physical?.Stamina;
            if (stamina == null || stamina.ForceMode || smoking.StaminaFactor >= 1f || _lastStamina < 0f)
            {
                return;
            }

            float gained = stamina.Current - _lastStamina;
            if (gained > 0f)
            {
                stamina.UpdateStamina(stamina.Current - gained * (1f - smoking.StaminaFactor));
            }
        }

        /// <summary>Called by the Smoker hook once a cigarette or cigar is lit.</summary>
        internal void OnSmoked(bool cigar)
        {
            if (_player == null || JustStarted || _dying.IsDying || _dying.IsLastStand)
            {
                return;
            }

            _vitals.Smoking.Smoke(cigar, _vitals, _config);
        }

        private float _nextDaylight;
        private bool _daylight;
        private bool _daylightFailed;

        /// <summary>Looked at twice a second. Without an answer it counts as dark.</summary>
        private bool Daylight(Player player)
        {
            if (_daylightFailed || Time.time < _nextDaylight)
            {
                return _daylight;
            }

            _nextDaylight = Time.time + 0.5f;
            try
            {
                _daylight = CuExposure.InDaylight(player);
            }
            catch (Exception exception)
            {
                _daylight = false;
                _daylightFailed = true;
                _log.LogError($"Casualties Unescaped: reading the time of day failed, a hangover ignores daylight: {exception}");
            }

            return _daylight;
        }

        /// <summary>A clot in the lungs eats the chest's own health, as in C:U, so healing the chest buys time.</summary>
        private void FollowClots(ActiveHealthController health)
        {
            CuClots clots = _vitals.Clots;
            if (clots.WantedChestLoss > 0f)
            {
                float points = clots.WantedChestLoss * 0.01f * health.GetBodyPartHealth(EBodyPart.Chest).Maximum;
                clots.WantedChestLoss = 0f;
                if (points > 0f && !health.IsBodyPartDestroyed(EBodyPart.Chest))
                {
                    health.ChangeHealth(EBodyPart.Chest, -points, new DamageInfo
                    {
                        DamageType = EDamageType.Stimulator,
                        Damage = points
                    });
                }
            }
        }

        /// <summary>What a single stim wants from the rest of the body.</summary>
        private void FollowStims()
        {
            CuStims stims = _vitals.Drugs.Stims;
            stims.HollowChance = _config.HollowChance.Value;
            if (stims.WantedFlash)
            {
                stims.WantedFlash = false;
                _fits.Stroke();
            }

            if (stims.WantedHollow)
            {
                stims.WantedHollow = false;
                CasualtiesUnescapedPlugin.Soundtrack?.PlayOwn(DoseSound, 0.4f * _config.MindwipeVolume.Value, false);
                CuBodyActs.Shake(0.8f, 3f);
                Hollow.Begin();
            }

            if (stims.WantedKnockOut > 0f)
            {
                _consciousness.KnockOut(stims.WantedKnockOut);
                stims.WantedKnockOut = 0f;
            }
        }

        private static void RaiseStamina(Player player, float share)
        {
            Stamina stamina = player.Physical?.Stamina;
            float most = EffectsManager.GetMaxStamina(player);
            if (stamina != null && !stamina.ForceMode && most > 0f && stamina.Current < most)
            {
                stamina.UpdateStamina(Mathf.Min(most, stamina.Current + most * share));
            }
        }

        private void PlayVomitSound(string file, float volume)
        {
            CuCoop.PlayBodySound(file, volume);
            if (_vitals.Vomit.BuildingUp)
            {
                CuCoop.ShareOwn(new CuMessage
                {
                    Kind = CuMessageKind.VomitSoon,
                    Blood = _vitals.Vomit.IsBlood
                });
            }
        }

        /// <summary>
        /// Takes a share of the full bar. UpdateStamina is the game's own setter: unlike writing the field it
        /// tells the listeners. Only running empty has to be reported separately, as Consume does.
        /// </summary>
        internal static void DrainStamina(Stamina stamina, float share)
        {
            if (stamina == null || stamina.ForceMode)
            {
                return;
            }

            float current = stamina.Current;
            float normal = stamina.NormalValue;
            if (!(current > 0f) || !(normal > 0f))
            {
                return;
            }

            float left = current * Mathf.Clamp01(1f - share / normal);
            stamina.UpdateStamina(left);
            if (left <= 0f && stamina.Current <= 0f)
            {
                stamina.HandleExpiration();
            }
        }

        /// <summary>Called by the food hook when the local player has used up a medical item or a drink.</summary>
        internal void OnItemUsed(string template, bool injector, float share)
        {
            _eyes.OnDrink(template, share);
            _vitals.Drugs.Take(template, injector, share, _vitals);
            _vitals.Comfort.Take(template, share, _config.ComfortFood.Value, _vitals);
            if (_config.Drunkenness.Value && !_vitals.Alcohol.Take(template, share, _vitals) && CuEyeDebris.IsWater(template))
            {
                _vitals.Alcohol.DrinkWater(share);
            }

            _vitals.EatCold(template, share * _config.CannedFoodSickness.Value);
            _vitals.Clots.Take(template, _vitals.Skull);
            if (Balms.TryGetValue(template, out float seconds))
            {
                _vitals.Disinfect(BalmAmount, seconds);
            }

            if (template == Augmentin)
            {
                _vitals.TakeAntibiotic(AntibioticAmount, AntibioticSeconds);
            }

            if (_config.RegrowthEnabled.Value && CuRegrowth.IsRegrowth(template))
            {
                TakeRegrowth();
            }
        }

        /// <summary>Called when a medkit's animation shows the local player an injection or a pill.</summary>
        internal void OnMedkitDrug(bool pill)
        {
            _vitals.Drugs.TakeFromKit(pill, _config.MedkitPainkillers.Value);
        }

        /// <summary>Any drink cools you a little, whatever is in it.</summary>
        internal void OnDrink(string template, float share)
        {
            _vitals.CoolByDrink(template, share * _config.DrinkCooling.Value);
        }

        private void TakeRegrowth()
        {
            if (JustStarted || _dying.IsDying || _dying.IsLastStand)
            {
                return;
            }

            CuRegrowth.Dose dose = _vitals.Regrowth.Take(_vitals);
            if (dose == CuRegrowth.Dose.Nothing)
            {
                return;
            }

            bool second = dose == CuRegrowth.Dose.Second;
            if (second || _config.RegrowthFirstSound.Value)
            {
                // C:U plays it past its mixer. Here that also keeps it clear while you black out.
                CasualtiesUnescapedPlugin.Soundtrack?.PlayOwn(DoseSound, 0.4f * _config.MindwipeVolume.Value, false);
            }

            if (second)
            {
                _consciousness.KnockOut(SecondDoseSeconds);
            }
            else
            {
                _vitals.Vomit.StartNow();
            }
        }

        /// <summary>The mod stops working now: nobody may be left dying or protected.</summary>
        internal void AbandonDying()
        {
            _dying.Abandon();
        }

        /// <summary>The key that puts you to sleep right now, or null while it would do nothing.</summary>
        internal string SleepHint => _config.SleepKey.Value != KeyCode.None && !_dying.IsDying && _consciousness.CanNap(_vitals) ? KeyName(_config.SleepKey.Value) : null;

        /// <summary>Short enough for a key cap: "Alpha1" is the 1 above the letters.</summary>
        private static string KeyName(KeyCode key)
        {
            return key.ToString().Replace("Alpha", "").Replace("Keypad", "Num ").Replace("Left", "L").Replace("Right", "R").Replace("Control", "Ctrl");
        }

        private void ReadKeys()
        {
            if (_dying.IsDying)
            {
                return;
            }

            if (!Input.GetKeyDown(_config.SleepKey.Value) || IsTyping())
            {
                return;
            }

            if (!_consciousness.CanNap(_vitals))
            {
                _log.LogInfo("Casualties Unescaped: cannot sleep now. " + $"Energy {_vitals.Fatigue:0.0} (must be below 35), pain {_vitals.Pain:0.0} (below 31), "
                                                                        + $"sickness {_vitals.Sickness:0.0} (below 80).");
                return;
            }

            CuCoop.PlayBodySound("stretch.ogg", 0.5f);
            _consciousness.Nap();
        }

        private static bool IsTyping()
        {
            EventSystem events = EventSystem.current;
            GameObject selected = events == null ? null : events.currentSelectedGameObject;
            if (selected == null)
            {
                return false;
            }

            TMP_InputField field = selected.GetComponent<TMP_InputField>();
            return field != null && field.isFocused;
        }

        /// <summary>Under a roof is fine, outside is not great, and a wet bed is one step worse.</summary>
        private CuConsciousness.Quality SleepQuality(Player player)
        {
            bool wet = _vitals.Wetness > WetBed;
            if (player.Environment == EnvironmentType.Indoor)
            {
                return wet ? CuConsciousness.Quality.Mediocre : CuConsciousness.Quality.Okay;
            }

            return wet ? CuConsciousness.Quality.Bad : CuConsciousness.Quality.Mediocre;
        }

        /// <summary>
        /// The update loop failed
        /// </summary>
        internal void EmergencyWake()
        {
            _dying.Abandon();
            _voice.Release(false);
            _fits.Clear();
            _surgery.Drop();
            _splinting.Drop();
            _unwilling.Drop();
            EndVomit();
            if (_limp.IsDown || !_consciousness.Conscious)
            {
                _log.LogWarning("Casualties Unescaped: waking the player up after an error.");
                WakeForGood();
            }
        }

        /// <summary>Raid over, player gone or mod turned off: nobody stays asleep or on the ground.</summary>
        private void WakeForGood()
        {
            CasualtiesUnescapedPlugin.Soundtrack?.StopOwn(DoseSound);
            _lethalStim.Restore();
            _plainDrinks.Restore();
            EndHollow();
            _voice.Release(false);
            _silent = false;
            _fits.Clear();
            _surgery.Drop();
            _splinting.Drop();
            _unwilling.Reset();
            EndVomit();
            _limp.Release(true);
            _fall.Reset();
            _dying.LimpFromFall = false;
            _consciousness.Reset();
            _dark = false;
        }

        private bool ResolveTemperatureSource()
        {
            switch (_config.TemperatureSourceValue)
            {
                case CuTemperatureSource.Native:
                    return true;
                case CuTemperatureSource.Simulated:
                    return false;
                default:
                    return IsWinterOutbreakLoaded();
            }
        }

        internal static bool IsWinterOutbreakLoaded()
        {
            try
            {
                return IL2CPPChainloader.Instance.Plugins.ContainsKey(WinterOutbreakGuid);
            }
            catch
            {
                return false;
            }
        }

        /// <summary>Called right before the game's own death code, for everyone who dies.</summary>
        internal void OnSomeoneDying(Player victim)
        {
            if (victim == null || !IsTracking || IsLocal(victim))
            {
                return;
            }

            IPlayer killer = victim.LastAggressor;
            if (killer != null && killer.IsYourPlayer)
            {
                _closeKills.OnKill(_player.Position, victim.Position, _config.CloseKillRange.Value, _config.CloseKillDelay.Value);
            }
        }

        private void FeelCloseKills(Player player)
        {
            if (!player.ActiveHealthController.IsAlive)
            {
                return;
            }

            int due = _closeKills.Tick(Time.deltaTime);
            for (int i = 0; i < due; i++)
            {
                _vitals.FeelKill(_config);
            }
        }

        /// <summary>Many bots are after the player, who is awake and can do something about it.</summary>
        private bool Focused => CuHunters.Focused && _config.FocusedEnemies.Value > 0f && _consciousness.Conscious && !_dying.BotsIgnore;

        private void ApplyTiers(ActiveHealthController health)
        {
            SetGroup(CuGroups.Cold, LevelBelow(_vitals.Temperature, ColdThresholds), health);
            SetGroup(CuGroups.Heat, LevelAbove(_vitals.Temperature, HeatThresholds), health);
            SetGroup(CuGroups.Focused, Focused ? 1 : 0, health);
            SetGroup(CuGroups.Trauma, LevelAbove(_vitals.Trauma, TraumaThresholds), health);
            SetGroup(CuGroups.Depression, LevelBelow(_vitals.Mood, DepressionThresholds), health);
            SetGroup(CuGroups.Happiness, LevelAbove(_vitals.Mood, HappinessThresholds), health);
            SetGroup(CuGroups.Hunger, LevelBelow(_vitals.ShownHunger / Mathf.Clamp(1f + _vitals.Happiness * 0.005f, 0.1f, 1f), HungerThresholds), health);
            SetGroup(CuGroups.Thirst, LevelBelow(_vitals.ShownThirst, ThirstThresholds), health);
            SetGroup(CuGroups.Fatigue, LevelBelow(_vitals.Fatigue, FatigueThresholds), health);
            SetGroup(CuGroups.Wetness, LevelAbove(_vitals.Wetness, WetnessThresholds), health);
            SetGroup(CuGroups.Pain, LevelAbove(_vitals.Pain, PainThresholds), health);
            SetGroup(CuGroups.Bleeding, _vitals.BleedingTier, health);
            SetOnLimbs(health, true);
            SetGroup(CuGroups.Infection, LevelAbove(_vitals.Infection, InfectionThresholds), health);
            SetGroup(CuGroups.Sepsis, LevelAbove(_vitals.Infection, SepsisThresholds), health);
            SetGroup(CuGroups.Exertion, LevelAbove(_vitals.Exertion, ExertionThresholds), health);
            SetGroup(CuGroups.Sickness, LevelAbove(_vitals.Sickness, SicknessThresholds), health);
            SetGroup(CuGroups.Overfed, LevelAbove(_vitals.Hunger, OverfedThresholds), health);
            SetGroup(CuGroups.Overhydrated, LevelAbove(_vitals.Thirst, OverhydratedThresholds), health);
            SetGroup(CuGroups.Underweight, LevelBelow(_vitals.Weight, UnderweightThresholds), health);
            SetGroup(CuGroups.Overweight, LevelAbove(_vitals.Weight, OverweightThresholds), health);
            SetGroup(CuGroups.Adrenaline, LevelAbove(_vitals.Adrenaline, AdrenalineThresholds), health);
            SetGroup(CuGroups.Hearing, LevelAbove(_vitals.HearingDamage, HearingThresholds), health);
            SetGroup(CuGroups.EyeDebris, _vitals.Regrowth.EyesGone ? 0 : LevelAbove(_eyes.Amount, EyeDebrisThresholds), health);
            SetGroup(CuGroups.ArmorTrauma, LevelAbove(_armor.Level, ArmorTraumaThresholds), health);
            SetGroup(CuGroups.AlmostHome, _homeward.Near ? 1 : 0, health);
            SetGroup(CuGroups.ComfortFood, _vitals.Comfort.Left > 0f ? 1 : 0, health);
            SetGroup(CuGroups.Drunkenness, _vitals.Alcohol.Tier, health);
            SetGroup(CuGroups.Hangover, _vitals.Alcohol.HungOver ? 1 : 0, health);
            SetGroup(CuGroups.Nicotine, _vitals.Smoking.Tier, health);
            SetGroup(CuGroups.Amputation, _vitals.Amputated ? 1 : 0, health);
            SetGroup(CuGroups.Fracture, _vitals.FracturedBone ? 1 : 0, health);
            SetGroup(CuGroups.Ribs, _vitals.Bones.RibsBroken ? 1 : 0, health);
            SetGroup(CuGroups.Spine, _vitals.Bones.SpineBroken ? 1 : 0, health);
            SetGroup(CuGroups.Concussion, _vitals.Concussed ? 1 : 0, health);
            SetGroup(CuGroups.Hemothorax, _vitals.Hemothorax ? 1 : 0, health);
            SetGroup(CuGroups.LungFailure, _vitals.LungFailure ? 1 : 0, health);

            CuBlood blood = _vitals.Blood;
            bool arrest = blood.Arrested;

            // C:U: a stopped heart replaces the two moodles it causes.
            SetGroup(CuGroups.Hypotension, arrest ? 0 : LevelBelow(blood.Pressure, HypotensionThresholds), health);
            SetGroup(CuGroups.Arrhythmia, arrest ? 0 : LevelAbove(blood.Fibrillation, ArrhythmiaThresholds), health);
            SetGroup(CuGroups.CardiacArrest, arrest ? 1 : 0, health);
            SetGroup(CuGroups.Tachycardia, arrest ? 0 : LevelAbove(blood.HeartRate, TachycardiaThresholds), health);
            SetGroup(CuGroups.Bradycardia, arrest ? 0 : LevelBelow(blood.HeartRate, BradycardiaThresholds), health);
            SetGroup(CuGroups.Breathing, LevelBelow(blood.Respiration, BreathingThresholds), health);
            SetGroup(CuGroups.InternalBleeding, LevelAbove(_vitals.InternalBleeding, InternalBleedingThresholds), health);
            SetGroup(CuGroups.Shock, _consciousness.PainShock > 0.3f ? 1 : 0, health);
            SetGroup(CuGroups.Opioid, LevelAbove(_vitals.Drugs.Opioid, OpioidThresholds), health);
            SetGroup(CuGroups.Withdrawal, LevelBelow(_vitals.Drugs.Opioid, WithdrawalThresholds), health);
            SetGroup(CuGroups.Stimulated, _vitals.Drugs.Stimulated ? 1 : 0, health);
            SetGroup(CuGroups.DrugOverdose, _vitals.Drugs.Overdosed ? 1 : 0, health);
            SetGroup(CuGroups.Energized, _vitals.Drugs.Energized ? 1 : 0, health);
            CuStims stims = _vitals.Drugs.Stims;
            SetGroup(CuGroups.AdrenalineCrash, stims.Crashing ? 1 : 0, health);
            SetGroup(CuGroups.Obdolbos, stims.ObdolbosTier, health);
            SetGroup(CuGroups.Hollow, Hollow.Active ? 1 : 0, health);
            SetGroup(CuGroups.Sj12, stims.Sj12Tier, health);
            SetGroup(CuGroups.Clotting, stims.ClotTier, health);
            SetGroup(CuGroups.Embolism, _vitals.Clots.Embolism ? 1 : 0, health);
            SetGroup(CuGroups.Sj6, stims.Sj6Tier, health);
            SetGroup(CuGroups.Vomiting, _vitals.Vomit.Active ? 1 : 0, health);
            SetGroup(CuGroups.Hypoxemia, LevelBelow(blood.Oxygen, HypoxemiaThresholds), health);
            SetGroup(CuGroups.BrainDamage, LevelBelow(blood.Brain, BrainThresholds), health);
            SetGroup(CuGroups.BrainBleed, LevelAbove(_vitals.Skull.Pressure, BrainBleedThresholds), health);
            SetGroup(CuGroups.NeuronSickness, _vitals.Regrowth.Sick ? 1 : 0, health);
            SetGroup(CuGroups.Blind, _vitals.Regrowth.EyesGone ? 2 : _vitals.Regrowth.LostEye != 0 ? 1 : 0, health);
            SetGroup(CuGroups.LastStand, _dying.LastStandActive ? 1 : 0, health);

            bool asleep = _consciousness.Sleeping && _consciousness.Level <= 20f;
            SetGroup(CuGroups.Consciousness, asleep ? 0 : LevelBelow(_consciousness.Level, ConsciousnessThresholds), health);
            SetGroup(CuGroups.Asleep, asleep ? 1 : 0, health);
            SetGroup(CuGroups.BadSleep, _consciousness.BadSleep ? 1 : 0, health);
        }

        internal bool IsLocal(ActiveHealthController health)
        {
            ActiveHealthController own = _player == null ? null : _player.ActiveHealthController;
            return health != null && own != null && health.Pointer == own.Pointer;
        }

        /// <summary>Called by the food hook for the local player, with what was consumed before the game cuts it.</summary>
        internal void OnNourished(float energy)
        {
            _vitals.Nourish(energy);
        }

        /// <summary>The part of a finished meal that Tarkov's bars had no room for.</summary>
        internal void OnOvereaten(float energy, float hydration)
        {
            _vitals.Overeat(energy, hydration);
        }

        /// <summary>Tarkov's own hunger or thirst took its share.</summary>
        internal void OnDrained(ActiveHealthController health, float amount, bool energy)
        {
            if (IsLocal(health))
            {
                _vitals.OnDrained(amount, energy);
            }
        }

        /// <summary>Energy or hydration from a stim, a buff or another mod.</summary>
        internal void OnRestored(ActiveHealthController health, float amount, bool energy)
        {
            if (energy && IsLocal(health))
            {
                _vitals.Restore(amount);
            }
        }

        /// <summary>Weight and tiredness carry over to the next raid.</summary>
        private void SaveCarried()
        {
            float energy = Mathf.Round(_vitals.Fatigue * 10f) / 10f;
            if (!Mathf.Approximately(energy, _config.Energy.Value))
            {
                _config.Energy.Value = energy;
            }

            float weight = Mathf.Round(_vitals.Weight * 100f) / 100f;
            if (!Mathf.Approximately(weight, _config.Weight.Value))
            {
                _config.Weight.Value = weight;
            }
        }

        /// <summary>Called by the firearm patch for every shot in the raid.</summary>
        internal void OnGunshot(Player shooter, Ammo ammo, bool suppressed)
        {
            Player local = _player;
            if (local == null || shooter == null)
            {
                return;
            }

            bool self = shooter == local;
            float radius = _config.GunshotHearingRadius.Value;
            float distance = self ? 0f : Vector3.Distance(local.Position, shooter.Position);
            if (distance > radius)
            {
                return;
            }

            float falloff = radius <= 0f ? 1f : 1f - Mathf.Clamp01(distance / radius);
            _vitals.AddNoise(
                CuHearing.Shot(_config.GunshotHearingDamage.Value, falloff, local.Environment == EnvironmentType.Indoor, _config.IndoorNoiseMultiplier.Value,
                    CuHearing.HasHeadset(local), _config.HeadsetProtection.Value, suppressed, ammo, _vitals.HearingDamage), 0f);
        }

        /// <summary>Called by the grenade patch for every non-smoke explosion.</summary>
        /// <param name="range">How far this explosive hurts, in metres.</param>
        internal void OnExplosion(Vector3 position, float range)
        {
            Player local = _player;
            if (local == null)
            {
                return;
            }

            if (_config.LensDirt.Value > 0f && IsTracking)
            {
                _lensDirt.Blast(position, range, _config.LensDirtSeconds.Value);
            }

            if (IsTracking && !JustStarted && !_dying.IsDying && !_dying.IsLastStand && !_vitals.Regrowth.EyesGone)
            {
                _eyes.Blast(local, position, range, _config.EyeDebris.Value);
            }

            float radius = _config.ExplosionHearingRadius.Value;
            float distance = Vector3.Distance(local.Position, position);
            if (distance > radius)
            {
                return;
            }

            float falloff = radius <= 0f ? 1f : 1f - Mathf.Clamp01(distance / radius);
            float loudness = falloff * falloff;
            float ears = CuHearing.HasHeadset(local) ? 1f - _config.HeadsetProtection.Value : 1f;
            _vitals.AddNoise(_config.ExplosionHearingDamage.Value * loudness * ears, _config.ExplosionTrauma.Value * loudness);
            if (_dying.Guarding)
            {
                return;
            }

            _vitals.HurtInside(InsideFromBlast * loudness);
            _consciousness.Knock(BlastKnock * loudness);
            if (IsTracking && !JustStarted && !_dying.IsDying && !_dying.IsLastStand)
            {
                _vitals.Skull.OnBlast(loudness, _config);
            }
        }

        /// <summary>Called by the glass patch when the local body touches a piece stuck in a window frame.</summary>
        internal void OnWindowGlass(EFT.Interactive.WindowBreaker window, Vector3 piece)
        {
            if (!JustStarted && !_dying.IsDying && !_dying.IsLastStand)
            {
                _glass.OnWindow(_player, window, piece);
            }
        }

        internal bool WantsWire => IsTracking && !JustStarted && !_barbs.Waiting && !_dying.IsDying && !_dying.IsLastStand;

        /// <summary>Called by the wire patch for each part of the local body inside barbed wire.</summary>
        internal void OnBarbedWire(EBodyPart part)
        {
            _barbs.Touch(_player, part);
        }

        private void SetGroup(Type[] group, int level, ActiveHealthController health)
        {
            _levels.TryGetValue(group, out int previousLevel);
            _levels[group] = level;

            for (int i = 0; i < group.Length; i++)
            {
                if (!_byType.TryGetValue(group[i], out EffectRegistration registration))
                {
                    continue;
                }

                bool want = i == level - 1;
                bool has = registration.Find(health, EffectPart) != null;
                if (want == has)
                {
                    continue;
                }

                // Update the set first: adding or removing an effect refreshes the penalties right away.
                if (!want)
                {
                    _active.Remove(group[i]);
                    registration.Remove(health, EffectPart);
                    _severity.Forget(group[i]);
                    continue;
                }

                _active.Add(group[i]);
                if (!registration.Add(health, EffectPart))
                {
                    _active.Remove(group[i]);
                    continue;
                }

                _severity.Announce(group[i], registration.Find(health, EffectPart), level > previousLevel, _config.SeverityAnimations.Value,
                    _player != null && _player.IsInventoryOpened);
            }
        }

        /// <summary>
        /// The two effects that sit on the limb they belong to, next to Tarkov's own. All others are on the head.
        /// </summary>
        private void SetOnLimbs(ActiveHealthController health, bool allowed)
        {
            SetOnLimbs(typeof(Effects.CuArterialBleeding), health, allowed, _vitals.Arteries.Torn);
            SetOnLimbs(typeof(Effects.CuSplinted), health, allowed, _vitals.Splints.InCanvas);
            SetOnLimbs(typeof(Effects.CuFoamSplinted), health, allowed, _vitals.Splints.InFoam);
        }

        private void SetOnLimbs(Type type, ActiveHealthController health, bool allowed, Func<EBodyPart, bool> wanted)
        {
            if (!_byType.TryGetValue(type, out EffectRegistration registration))
            {
                return;
            }

            bool any = false;
            foreach (EBodyPart part in CuArteries.Limbs)
            {
                bool want = allowed && wanted(part);
                bool has = registration.Find(health, part) != null;
                if (want && !has)
                {
                    // The set first: adding an effect refreshes the penalties right away.
                    bool added = _active.Add(type);
                    has = registration.Add(health, part);
                    if (has)
                    {
                        _severity.Announce(type, registration.Find(health, part), true, _config.SeverityAnimations.Value, _player != null && _player.IsInventoryOpened);
                    }
                    else if (added)
                    {
                        _active.Remove(type);
                    }
                }
                else if (!want && has)
                {
                    registration.Remove(health, part);
                    has = false;
                }

                any |= want && has;
            }

            if (any)
            {
                _active.Add(type);
            }
            else if (_active.Remove(type))
            {
                _severity.Forget(type);
            }
        }

        private void ClearAll(ActiveHealthController health)
        {
            if (health == null)
            {
                _active.Clear();
                return;
            }

            foreach (Type[] group in CuGroups.All)
            {
                SetGroup(group, 0, health);
            }

            SetOnLimbs(health, false);

            _active.Clear();
        }

        /// <summary>Highest tier reached. Thresholds run from mildest to worst, so they descend.</summary>
        private static int LevelBelow(float value, float[] thresholds)
        {
            int level = 0;
            while (level < thresholds.Length && value <= thresholds[level])
            {
                level++;
            }

            return level;
        }

        /// <summary>Highest tier reached. Thresholds run from mildest to worst, so they ascend.</summary>
        private static int LevelAbove(float value, float[] thresholds)
        {
            int level = 0;
            while (level < thresholds.Length && value >= thresholds[level])
            {
                level++;
            }

            return level;
        }

        private void RegisterPenaltyProviders()
        {
            EffectsManager.MovementSpeedPenalties.Add(CasualtiesUnescapedPlugin.PluginGuid, SpeedFraction);
            EffectsManager.ErgonomicsPenalties.Add(CasualtiesUnescapedPlugin.PluginGuid, ErgonomicsPenalty);
        }

        /// <summary>1 = normal speed, smaller = slower. Null lets vanilla handle it.</summary>
        private float? SpeedFraction(IHealthController health)
        {
            float fraction = 1f;
            bool penalized = false;

            void Apply(Type type, float value)
            {
                if (!Has(type))
                {
                    return;
                }

                penalized = true;
                fraction = Mathf.Min(fraction, value);
            }

            Apply(typeof(Effects.CuChilly), 0.97f);
            Apply(typeof(Effects.CuCold), 0.93f);
            Apply(typeof(Effects.CuHypothermia), 0.82f);
            Apply(typeof(Effects.CuFreezingToDeath), 0.60f);
            Apply(typeof(Effects.CuVeryTired), 0.95f);
            Apply(typeof(Effects.CuHalfAsleep), 0.85f);
            Apply(typeof(Effects.CuSeverePain), 0.85f);
            Apply(typeof(Effects.CuAgony), 0.70f);
            Apply(typeof(Effects.CuShellShocked), 0.90f);
            Apply(typeof(Effects.CuWaterLogged), 0.90f);
            Apply(typeof(Effects.CuSlightlyExerted), 0.97f);
            Apply(typeof(Effects.CuExerted), 0.92f);
            Apply(typeof(Effects.CuHighlyExerted), 0.78f);
            Apply(typeof(Effects.CuTotallyExhausted), 0.55f);
            Apply(typeof(Effects.CuSevereSepsis), 0.88f);
            Apply(typeof(Effects.CuSepticShock), 0.70f);
            Apply(typeof(Effects.CuAmputated), 0.80f);
            Apply(typeof(Effects.CuFracturedBone), 0.88f);
            Apply(Has(typeof(Effects.CuSplinted)) ? typeof(Effects.CuSplinted) : typeof(Effects.CuFoamSplinted), 0.94f);
            Apply(typeof(Effects.CuBrokenRibs), 0.90f);
            Apply(typeof(Effects.CuBrokenSpine), 0.35f);
            Apply(typeof(Effects.CuBrainBleed), 0.85f);
            Apply(typeof(Effects.CuConcussed), 0.78f);
            Apply(typeof(Effects.CuHemothorax), 0.85f);
            Apply(typeof(Effects.CuLungFailure), 0.65f);
            Apply(typeof(Effects.CuSick), 0.95f);
            Apply(typeof(Effects.CuGrosslySick), 0.80f);
            Apply(typeof(Effects.CuStuffed), 0.95f);
            Apply(typeof(Effects.CuWaterIntoxication), 0.85f);
            Apply(typeof(Effects.CuOverweight), 0.96f);
            Apply(typeof(Effects.CuVeryOverweight), 0.92f);
            Apply(typeof(Effects.CuObese), 0.85f);
            Apply(typeof(Effects.CuVeryUnderweight), 0.96f);
            Apply(typeof(Effects.CuEmaciated), 0.88f);
            Apply(typeof(Effects.CuHypotension), 0.92f);
            Apply(typeof(Effects.CuSevereHypotension), 0.80f);
            Apply(typeof(Effects.CuCirculatoryCollapse), 0.60f);
            Apply(typeof(Effects.CuHypoxemia), 0.92f);
            Apply(typeof(Effects.CuSevereHypoxemia), 0.80f);
            Apply(typeof(Effects.CuCriticalHypoxemia), 0.60f);
            Apply(typeof(Effects.CuNeurologicalDamage), 0.95f);
            Apply(typeof(Effects.CuNeuroDeterioration), 0.88f);
            Apply(typeof(Effects.CuComatose), 0.75f);
            Apply(typeof(Effects.CuVomiting), 0.40f);
            Apply(typeof(Effects.CuDrugOverdose), 0.85f);
            Apply(typeof(Effects.CuHighlyDrugged), 0.90f);
            Apply(typeof(Effects.CuOpioidOverdose), 0.75f);
            Apply(typeof(Effects.CuSevereWithdrawal), 0.92f);
            Apply(typeof(Effects.CuDyingOfWithdrawal), 0.80f);
            Apply(typeof(Effects.CuAdrenalineCrash), 0.90f);
            Apply(typeof(Effects.CuStroke), 0.80f);
            Apply(typeof(Effects.CuSj6Withdrawal), 0.92f);
            Apply(typeof(Effects.CuArmorTrauma2), 0.95f);
            Apply(typeof(Effects.CuArmorTrauma3), 0.88f);
            Apply(typeof(Effects.CuDrunk), 0.95f);
            Apply(typeof(Effects.CuWasted), 0.90f);
            Apply(typeof(Effects.CuAlcoholPoisoning), 0.45f);
            Apply(typeof(Effects.CuNicotinePoisoning), 0.85f);

            return penalized ? fraction : (float?)null;
        }

        /// <summary>Negative values only; 0 = no penalty.</summary>
        private float ErgonomicsPenalty(IHealthController health)
        {
            float penalty = 0f;

            void Apply(Type type, float value)
            {
                if (Has(type))
                {
                    penalty += value;
                }
            }

            Apply(typeof(Effects.CuDiscomfort), -0.03f);
            Apply(typeof(Effects.CuPain), -0.08f);
            Apply(typeof(Effects.CuSeverePain), -0.18f);
            Apply(typeof(Effects.CuAgony), -0.35f);
            Apply(typeof(Effects.CuAnxious), -0.02f);
            Apply(typeof(Effects.CuScared), -0.05f);
            Apply(typeof(Effects.CuTraumatized), -0.12f);
            Apply(typeof(Effects.CuShellShocked), -0.25f);
            Apply(typeof(Effects.CuFeelingDown), -0.02f);
            Apply(typeof(Effects.CuGloomy), -0.05f);
            Apply(typeof(Effects.CuDepressed), -0.10f);
            Apply(typeof(Effects.CuMiserable), -0.20f);
            Apply(typeof(Effects.CuDrowsy), -0.01f);
            Apply(typeof(Effects.CuTired), -0.02f);
            Apply(typeof(Effects.CuVeryTired), -0.05f);
            Apply(typeof(Effects.CuHalfAsleep), -0.10f);
            Apply(typeof(Effects.CuSlightlyExerted), -0.02f);
            Apply(typeof(Effects.CuExerted), -0.05f);
            Apply(typeof(Effects.CuHighlyExerted), -0.15f);
            Apply(typeof(Effects.CuTotallyExhausted), -0.30f);
            Apply(typeof(Effects.CuSepsis), -0.05f);
            Apply(typeof(Effects.CuSevereSepsis), -0.12f);
            Apply(typeof(Effects.CuSepticShock), -0.30f);
            Apply(typeof(Effects.CuAmputated), -0.20f);
            Apply(typeof(Effects.CuFracturedBone), -0.10f);
            Apply(Has(typeof(Effects.CuSplinted)) ? typeof(Effects.CuSplinted) : typeof(Effects.CuFoamSplinted), -0.05f);
            Apply(typeof(Effects.CuBrokenRibs), -0.15f);
            Apply(typeof(Effects.CuBrokenSpine), -0.20f);
            Apply(typeof(Effects.CuHalfBlind), -0.08f);
            Apply(typeof(Effects.CuBrainBleed), -0.12f);
            Apply(typeof(Effects.CuConcussed), -0.25f);
            Apply(typeof(Effects.CuHemothorax), -0.10f);
            Apply(typeof(Effects.CuLungFailure), -0.25f);
            Apply(typeof(Effects.CuQueasy), -0.01f);
            Apply(typeof(Effects.CuNauseous), -0.03f);
            Apply(typeof(Effects.CuSick), -0.08f);
            Apply(typeof(Effects.CuGrosslySick), -0.18f);
            Apply(typeof(Effects.CuUnderweight), -0.03f);
            Apply(typeof(Effects.CuVeryUnderweight), -0.08f);
            Apply(typeof(Effects.CuEmaciated), -0.15f);
            Apply(typeof(Effects.CuConfused), -0.03f);
            Apply(typeof(Effects.CuVeryConfused), -0.08f);
            Apply(typeof(Effects.CuBadSleep), -0.02f);
            Apply(typeof(Effects.CuHypotension), -0.05f);
            Apply(typeof(Effects.CuSevereHypotension), -0.15f);
            Apply(typeof(Effects.CuCirculatoryCollapse), -0.30f);
            Apply(typeof(Effects.CuCognitiveImpairment), -0.03f);
            Apply(typeof(Effects.CuNeurologicalDamage), -0.08f);
            Apply(typeof(Effects.CuNeuroDeterioration), -0.18f);
            Apply(typeof(Effects.CuComatose), -0.30f);
            Apply(typeof(Effects.CuVomiting), -0.50f);
            Apply(typeof(Effects.CuDrugOverdose), -0.20f);
            Apply(typeof(Effects.CuDrugged), -0.04f);
            Apply(typeof(Effects.CuHighlyDrugged), -0.12f);
            Apply(typeof(Effects.CuOpioidOverdose), -0.30f);
            Apply(typeof(Effects.CuWithdrawal), -0.05f);
            Apply(typeof(Effects.CuSevereWithdrawal), -0.15f);
            Apply(typeof(Effects.CuDyingOfWithdrawal), -0.25f);
            Apply(typeof(Effects.CuAdrenalineCrash), -0.10f);
            Apply(typeof(Effects.CuObdolbosBad), -0.10f);
            Apply(typeof(Effects.CuStroke), -0.20f);
            Apply(typeof(Effects.CuSj6Withdrawal), -0.10f);
            Apply(typeof(Effects.CuEyeDebris2), -0.04f);
            Apply(typeof(Effects.CuEyeDebris3), -0.10f);
            Apply(typeof(Effects.CuArmorTrauma2), -0.04f);
            Apply(typeof(Effects.CuArmorTrauma3), -0.10f);
            Apply(typeof(Effects.CuTipsy), -0.03f);
            Apply(typeof(Effects.CuDrunk), -0.10f);
            Apply(typeof(Effects.CuWasted), -0.20f);
            Apply(typeof(Effects.CuAlcoholPoisoning), -0.30f);
            Apply(typeof(Effects.CuLightheaded), -0.05f);
            Apply(typeof(Effects.CuNicotinePoisoning), -0.20f);

            return Mathf.Clamp(penalty, -0.90f, 0f);
        }

        /// <summary>The tier of a group that is active right now, 1 being the mildest. 0 when none is.</summary>
        internal int ActiveTier(Type[] group)
        {
            for (int i = group.Length - 1; i >= 0; i--)
            {
                if (_active.Contains(group[i]))
                {
                    return i + 1;
                }
            }

            return 0;
        }

        private bool Has(Type effectType)
        {
            return _active.Contains(effectType);
        }
    }
}
