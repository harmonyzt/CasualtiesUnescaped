using System;
using BepInEx.Logging;
using CasualtiesUnescaped.Coop;
using Comfort.Common;
using EFT;
using EFT.Ballistics;
using EFT.HealthSystem;
using EFTEffectManager;
using UnityEngine;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// The minute between "Tarkov says you are dead" and being dead, as in C:U: you lie there, brain health
    /// drains, and once per raid a last stand may bring you back.
    /// <para>
    /// Rule for everything here: when something goes wrong, the real death happens. The player is only
    /// protected from damage while <see cref="_covered"/> is set, and every way out of a phase ends in
    /// <see cref="Uncover"/>.
    /// </para>
    /// </summary>
    internal sealed class CuDying
    {
        private enum Phase
        {
            None,

            /// <summary>A death was stopped inside the game's damage code. The next Update deals with it.</summary>
            Stopped,

            /// <summary>Brain health drains. Ends in death, a last stand or, rarely, by itself.</summary>
            Dying,

            /// <summary>Getting up after a last stand, protected until standing.</summary>
            LastStand,

            /// <summary>Survived a head hit. Protected for a moment only, against the rest of the same burst.</summary>
            Dazed
        }

        private const float DrainPerSecond = 1.5f * 3.5f;
        private const float RollBelow = 15f;
        private const float RecoverPressure = 20f;
        private const float DyingLimit = 60f;
        private const float LastStandLimit = 30f;
        private const float DazedSeconds = 1.5f;
        private const float GetUpLimit = 10f;
        private const float StaleSeconds = 3f;
        private const float LastStandSeconds = 300f;
        private const float MoodSampleSeconds = 60f;

        // The flat line stays on the screen for a moment before the game's own death takes over.
        private const float FlatSeconds = 1.5f;
        private const float WeakBeat = 35f;
        private const string FlatSound = "flatline.ogg";
        private const float FewestBrainAtHeadshot = 25f;

        // C:U, TurretScript.Shoot and Limb: a bullet to the head.
        private const float HeadBrainMin = 10f;
        private const float HeadBrainMax = 85f;
        private const float WakesAbove = 30f;

        // C:U, WorldGeneration.CreateExplosion.
        private const float BlastBrainChance = 0.7f;
        private const float BlastBrainMax = 30f;

        private const EDamageType Blasts = EDamageType.Explosion | EDamageType.GrenadeFragment | EDamageType.Landmine | EDamageType.Artillery | EDamageType.ThermobaricExplosion;

        private const EDamageType HeadHits = Blasts | EDamageType.Bullet | EDamageType.Sniper | EDamageType.Melee | EDamageType.Blunt | EDamageType.Impact | EDamageType.Btr;

        private static readonly EBodyPart[] Parts =
        {
            EBodyPart.Head, EBodyPart.Chest, EBodyPart.Stomach, EBodyPart.LeftArm, EBodyPart.RightArm, EBodyPart.LeftLeg, EBodyPart.RightLeg
        };

        /// <summary>
        /// Mood, chance. Straight between the keys. The shape is C:U's lastLastChanceHappiness, but a neutral mood
        /// gives 40% instead of 20%, and a bad one twice C:U's chance. Fixed on purpose, there is no setting.
        /// </summary>
        private static readonly float[,] ChanceKeys = { { -30f, 0f }, { -10.02f, 0.2f }, { -10f, 0.4f }, { 0f, 0.4f }, { 10f, 0.5f }, { 70f, 1f } };

        private readonly CuConfig _config;
        private readonly ManualLogSource _log;
        private readonly CuVitals _vitals;
        private readonly CuConsciousness _mind;
        private readonly float[] _moods = new float[10];

        /// <summary>The body lies limp from a fall. The player's own feet are not on the ground then.</summary>
        internal bool LimpFromFall { get; set; }

        private Phase _phase;
        private Player _player;
        private ActiveHealthController _health;
        private float _phaseStart;
        private float _lastTick;
        private EDamageType _type;
        private bool _stoppedDeath;
        private bool _headHit;
        private bool _hitAgain;
        private bool _rolled;
        private bool _broken;
        private bool _killing;
        private bool _flat;
        private float _emptyTime;
        private float _moodTimer;
        private float _lastStandTime;
        private float _ignoredUntil;
        private bool _guarding;
        private float _guardLimit;

        private bool _covered;
        private float _savedCoeff = 1f;

        private bool _hasKiller;
        private DamageInfo _killerInfo;
        private IPlayer _killer;
        private EDamageType _killerType;
        private EBodyPart _killerPart;

        internal CuDying(CuConfig config, ManualLogSource log, CuVitals vitals, CuConsciousness mind)
        {
            _config = config;
            _log = log;
            _vitals = vitals;
            _mind = mind;
        }

        /// <summary>The red ring: the player is dead unless something happens.</summary>
        internal bool IsDying => _phase == Phase.Dying || _phase == Phase.Stopped;

        /// <summary>For the line in the ring: a weak beat until the last stand is lost, then none.</summary>
        internal float ShownHeartRate => !IsDying ? Blood.HeartRate : _flat ? 0f : Mathf.Max(Blood.HeartRate, WeakBeat);

        internal bool IsLastStand => _phase == Phase.LastStand;

        /// <summary>
        /// Knocked out, not asleep: nothing from outside can hurt the player until they are up again. What is already
        /// wrong with them goes on, so blood loss can still end in dying.
        /// </summary>
        internal bool Guarding => _guarding;

        /// <summary>Bots leave the player alone: while out or dying, during a last stand, and for a few seconds once they are up.</summary>
        internal bool BotsIgnore => _guarding || Time.unscaledTime < _ignoredUntil || (_config.LastStandTruce.Value > 0f && (IsDying || IsLastStand));

        /// <summary>True for five minutes after a last stand.</summary>
        internal bool LastStandActive => _lastStandTime > 0f;

        private CuBlood Blood => _vitals.Blood;

        internal void Reset(Player player)
        {
            // A destroyed player took its protection along; the next raid has a new health controller.
            if (_covered && _player != null)
            {
                Attempt("ending the protection", Uncover);
            }

            _covered = false;
            _guarding = false;
            _phase = Phase.None;
            _player = player;
            _health = player == null ? null : player.ActiveHealthController;
            _rolled = false;
            _broken = false;
            _killing = false;
            _flat = false;
            _stoppedDeath = false;
            _hitAgain = false;
            _lastStandTime = 0f;
            _ignoredUntil = 0f;
            _moodTimer = 0f;
            _lastTick = Time.unscaledTime;
            _mind.Held = false;
            ForgetKiller();
            for (int i = 0; i < _moods.Length; i++)
            {
                _moods[i] = _config.StartMood.Value;
            }

            CasualtiesUnescapedPlugin.LastStandScreen?.End();
        }

        /// <summary>
        /// Asked before the game kills the local player. False stops the death. Runs inside the game's damage
        /// code, so it only takes notes; <see cref="Tick"/> does the work.
        /// </summary>
        internal bool AllowKill(ActiveHealthController health, EDamageType type)
        {
            if (_killing || _broken || CuCoop.BleedingOut || _player == null || health == null || _health == null || health.Pointer != _health.Pointer)
            {
                return true;
            }

            // Nobody is driving this any more: let the game do what it wants.
            if (Time.unscaledTime - _lastTick > StaleSeconds)
            {
                return true;
            }

            if (_phase != Phase.None)
            {
                _hitAgain = true;
                return false;
            }

            if (!Enabled || !health.IsAlive || (health.DamageCoeff <= 0f && !_guarding) || !CanStop(type))
            {
                return true;
            }

            bool head = health.GetBodyPartHealth(EBodyPart.Head).Current <= 0f && (type & HeadHits) != 0;
            RememberKiller();
            _type = type;
            _headHit = head;
            _stoppedDeath = true;
            _phaseStart = Time.unscaledTime;
            _phase = Phase.Stopped;
            return false;
        }

        /// <summary>Something threw while deciding: the death goes through and later ones do too.</summary>
        internal void GiveUp()
        {
            _broken = true;
            if (_phase == Phase.Stopped)
            {
                _phase = Phase.None;
            }
        }

        /// <summary>
        /// The raid is ending. Returns true when the player was dying, so that it must count as a death.
        /// </summary>
        internal bool OnRaidEnding()
        {
            if (!IsDying)
            {
                return false;
            }

            Die();
            return true;
        }

        /// <summary>
        /// False when the hooks for death and for the end of the raid are not both in place. Everybody then dies
        /// at once, because nothing would stop a dying player from leaving the raid as a survivor.
        /// </summary>
        internal static bool HooksReady { get; set; }

        private bool Enabled => HooksReady && CuCoop.RaidEndWatched && _config.Enabled.Value && _config.DyingEnabled.Value;

        /// <summary>Places and kinds of death where a body left lying could get stuck or break a sequence.</summary>
        private bool CanStop(EDamageType type)
        {
            if (type == 0 || (type & (EDamageType.Undefined | EDamageType.Environment)) != 0)
            {
                return false;
            }

            if (!IsSafePlace())
            {
                return false;
            }

            return (type & EDamageType.Fall) == 0 || LimpFromFall || _player.MovementContext.IsGrounded;
        }

        internal bool IsSafePlace()
        {
            AbstractGame game = Singleton<AbstractGame>.Instance;
            return game != null && game.Status == GameStatus.Started && _player.BtrState == EPlayerBtrState.Outside && !_player.IsInBufferZone;
        }

        /// <summary>Call every frame while tracked, before consciousness. <paramref name="down"/>: still on the ground.</summary>
        internal void Tick(bool down)
        {
            float now = Time.unscaledTime;
            _lastTick = now;
            try
            {
                if (!_health.IsAlive)
                {
                    // Died by some other way, for example another mod.
                    _phase = Phase.None;
                    _covered = false;
                    _guarding = false;
                    _mind.Held = false;
                    return;
                }

                TickMood();
                _lastStandTime = Mathf.Max(0f, _lastStandTime - Time.deltaTime);
                if (_phase == Phase.None)
                {
                    TickGuard(now, down);
                    WatchForDying();
                    return;
                }

                // The phase has its own protection, which takes over from this one.
                _guarding = false;
                KeepCovered();
                if (_hitAgain && _phase != Phase.Stopped)
                {
                    // Something got through the protection. Nobody walks away without a head.
                    _hitAgain = false;
                    RestoreVitalParts();
                    _health.SetDamageCoeff(0f);
                }

                switch (_phase)
                {
                    case Phase.Stopped:
                        BeginStopped();
                        break;
                    case Phase.Dying:
                        TickDying(now);
                        break;
                    case Phase.LastStand:
                        if ((_mind.Conscious && !down) || now - _phaseStart > LastStandLimit)
                        {
                            EndProtection();
                        }

                        break;
                    case Phase.Dazed:
                        if (now - _phaseStart > DazedSeconds)
                        {
                            EndProtection();
                        }

                        break;
                }

                if (_phase == Phase.None && _health.IsAlive)
                {
                    TickGuard(now, down);
                }
            }
            catch (Exception exception)
            {
                _log.LogError($"Casualties Unescaped: the dying code failed: {exception}");
                Abandon();
            }
        }

        /// <summary>
        /// Mod turned off, or an error: whoever is dying dies now, whoever is protected no longer is.
        /// </summary>
        internal void Abandon()
        {
            _broken = true;
            if (IsDying)
            {
                Die();
                return;
            }

            if (_phase != Phase.None)
            {
                Attempt("ending the protection", () => EndProtection());
                _phase = Phase.None;
            }

            _guarding = false;
            Attempt("ending the protection", Uncover);
            _mind.Held = false;
        }

        private void TickGuard(float now, bool down)
        {
            // A nap is your own choice, and must not be a way to become untouchable.
            bool knockedOut = !_mind.Conscious && !_mind.Napping;
            if (knockedOut)
            {
                _guardLimit = now + GetUpLimit;
            }

            bool wanted = !_broken && _config.UnconsciousProtection.Value && (knockedOut || (_guarding && down && now < _guardLimit)) && IsSafePlace();
            if (_guarding)
            {
                if (wanted)
                {
                    KeepCovered();
                    return;
                }

                _guarding = false;
                _ignoredUntil = Mathf.Max(_ignoredUntil, now + _config.LastStandTruce.Value);
                Uncover();
                return;
            }

            // Not in the middle of a fall, the ground still counts. And not while someone else protects the player.
            if (wanted && !LimpFromFall && _health.DamageCoeff > 0f)
            {
                Cover(_health.DamageCoeff);
                _guarding = true;
            }
        }

        /// <summary>Dying from blood loss, not from a hit.</summary>
        private void WatchForDying()
        {
            bool failing = Blood.IsFailing(_mind.Level);
            bool gone = Blood.Brain <= RollBelow && Blood.Oxygen < 65f && !_mind.Conscious;
            if (!failing && !gone && Blood.Brain > 0f)
            {
                return;
            }

            // Someone else protects the player, for example a cutscene. Wait for it to end.
            if (_health.DamageCoeff <= 0f && !_guarding)
            {
                return;
            }

            _type = EffectsManager.HasEffect<IHeavyBleeding>(_health) || !EffectsManager.IsBleeding(_health) ? EDamageType.HeavyBleeding : EDamageType.LightBleeding;
            _headHit = false;
            _stoppedDeath = false;
            RememberKiller();

            if (_broken || !Enabled || !IsSafePlace())
            {
                Die();
                return;
            }

            _phase = Phase.Dying;
            EnterDying();
        }

        private void BeginStopped()
        {
            float coeff = _health.DamageCoeff;
            _hitAgain = false;
            RestoreVitalParts();
            Cover(coeff);

            if (_headHit)
            {
                bool blast = (_type & Blasts) != 0;
                float damage = !blast ? UnityEngine.Random.Range(HeadBrainMin, HeadBrainMax) :
                    UnityEngine.Random.value < BlastBrainChance ? UnityEngine.Random.Range(0f, BlastBrainMax) : 0f;
                float left = Blood.Brain - damage;
                float chance = _config.HeadshotSurvival.Value;
                bool wound = UnityEngine.Random.value < chance;
                if (wound && left > WakesAbove)
                {
                    Blood.HurtBrain(damage);
                    _mind.ForceOut();
                    _phase = Phase.Dazed;
                    _phaseStart = Time.unscaledTime;
                    ForgetKiller();
                    return;
                }

                // Never empty from the start: the ring has to be seen, and the last stand needs its chance.
                Blood.SetBrain(Mathf.Min(Blood.Brain, Mathf.Max(left, FewestBrainAtHeadshot)));
            }

            Blood.Arrest();
            _phase = Phase.Dying;
            EnterDying();
        }

        private void EnterDying()
        {
            _phaseStart = Time.unscaledTime;
            _flat = false;
            _emptyTime = 0f;
            CasualtiesUnescapedPlugin.Soundtrack?.Prepare(FlatSound);
            if (!_covered)
            {
                Cover(_health.DamageCoeff);
            }

            _mind.Held = true;
            _mind.ForceOut();
        }

        private void TickDying(float now)
        {
            // Pressure came back by itself. Not after a death Tarkov already decided.
            if (!_stoppedDeath && !Blood.Arrested && Blood.Pressure > RecoverPressure && Blood.Brain > RollBelow)
            {
                EndProtection();
                return;
            }

            Blood.HurtBrain(DrainPerSecond * Mathf.Min(Time.unscaledDeltaTime, 0.1f));
            if (Blood.Brain <= RollBelow && !_rolled)
            {
                _rolled = true;
                if (RollLastStand())
                {
                    BeginLastStand();
                    return;
                }
            }

            // No last stand any more: the line goes flat while the last of the ring runs out.
            if (Blood.Brain <= RollBelow)
            {
                Flatline();
            }

            if (Blood.Brain <= 0f)
            {
                _emptyTime += Time.unscaledDeltaTime;
            }

            if (_emptyTime > FlatSeconds || now - _phaseStart > DyingLimit)
            {
                Die();
            }
        }

        /// <summary>
        /// C:U plays it once when the heart stops. Here that is always near the end of the ring, also for a hit
        /// that stopped the heart at once, so that the six seconds of sound carry on over the death screen.
        /// </summary>
        private void Flatline()
        {
            if (_flat)
            {
                return;
            }

            _flat = true;
            Blood.Arrest();
            CasualtiesUnescapedPlugin.Soundtrack?.PlayOwn(FlatSound, 0.8f, false);
        }

        /// <summary>The real thing. Whatever fails on the way, the protection is gone afterwards.</summary>
        private void Die()
        {
            _phase = Phase.None;
            _guarding = false;
            _killing = true;
            bool god = false;
            bool alive = true;
            try
            {
                Attempt("ending the protection", Uncover);
                Attempt("restoring who did it", RestoreKiller);
                Attempt("looking for the health controller", UseCurrentHealth);
                Attempt("the flatline", Flatline);
                god = CuKillCheck.GodMode;
                Attempt("the game's own death", () => _health.Kill(_type));
                alive = _health.IsAlive;
                if (alive && !god)
                {
                    KillDirectly();
                    alive = _health.IsAlive;
                }
            }
            catch (Exception exception)
            {
                _log.LogError($"Casualties Unescaped: dying failed: {exception}");
            }
            finally
            {
                _killing = false;
                _mind.Held = false;
                ForgetKiller();
            }

            // An error while others hear about the death does not undo it.
            Attempt("checking the death", () => alive = _health.IsAlive);
            if (!alive)
            {
                return;
            }

            // Nobody may be left lying there for ever. The next dying is a normal one again.
            Blood.Reset();
            if (god)
            {
                _log.LogWarning("Casualties Unescaped: SPT's god mode cancelled your death, so you wake up. " + "Turn it off by typing god into the console.");
                return;
            }

            _broken = true;
            _log.LogError("Casualties Unescaped: still alive although both ways to die were tried, waking up instead.");
        }

        /// <summary>
        /// The body of ActiveHealthController.Kill, step by step. No patch on Kill can stop it.
        /// </summary>
        private void KillDirectly()
        {
            _health.IsAlive = false;
            Attempt("reporting the death", () => _health.NetworkSyncIsAlive(_type));
            _health.DiedEventField?.Invoke(_type);
        }

        private void UseCurrentHealth()
        {
            ActiveHealthController current = _player == null ? null : _player.ActiveHealthController;
            if (current != null && current.Pointer != _health.Pointer)
            {
                _log.LogWarning("Casualties Unescaped: the health controller was replaced during the raid, using the new one.");
                _health = current;
            }
        }

        private bool RollLastStand()
        {
            float mood = _moods[_moods.Length - 1];
            float chance = Chance(mood);
            return UnityEngine.Random.value < chance;
        }

        private static float Chance(float mood)
        {
            int last = ChanceKeys.GetLength(0) - 1;
            if (mood <= ChanceKeys[0, 0])
            {
                return ChanceKeys[0, 1];
            }

            for (int i = 0; i < last; i++)
            {
                if (mood <= ChanceKeys[i + 1, 0])
                {
                    return Mathf.Lerp(ChanceKeys[i, 1], ChanceKeys[i + 1, 1], Mathf.InverseLerp(ChanceKeys[i, 0], ChanceKeys[i + 1, 0], mood));
                }
            }

            return ChanceKeys[last, 1];
        }

        private void BeginLastStand()
        {
            _phase = Phase.LastStand;
            _phaseStart = Time.unscaledTime;
            _lastStandTime = LastStandSeconds;

            Blood.Revive(UnityEngine.Random.Range(75f, 90f));
            _vitals.ReviveLastStand(_health);
            HealBody();

            // Restoring a body part can reset the game's damage coefficient.
            _health.SetDamageCoeff(0f);

            // From zero, consciousness needs ten seconds to come back, the same as C:U's sequence.
            _mind.Reset();
            _mind.ForceOut();
            _mind.Held = false;
            ForgetKiller();
            CasualtiesUnescapedPlugin.LastStandScreen?.Begin();
        }

        private void HealBody()
        {
            foreach (EBodyPart part in Parts)
            {
                EBodyPart current = part;
                Attempt($"healing {part}", () => HealPart(current));
            }

            Attempt("stamina", () => EffectsManager.AddStamina(_player, EffectsManager.GetMaxStamina(_player)));
            Attempt("energy and hydration", _vitals.RefillHalf);
        }

        private void HealPart(EBodyPart part)
        {
            if (EffectsManager.IsBleeding(_health, part))
            {
                EffectsManager.ClearBleeds(_health, part);
            }

            RemoveFracture(part);
            if (_health.IsBodyPartDestroyed(part))
            {
                if (IsVital(part))
                {
                    RestoreToOne(part);
                }
                else
                {
                    EffectsManager.RestoreBodyPart(_health, part);
                }
            }

            ValueStruct health = _health.GetBodyPartHealth(part);
            EffectsManager.HealPart(_health, part, (health.Maximum - health.Current) * 0.3f);
        }

        private void RemoveFracture(EBodyPart part)
        {
            for (int i = 0; i < 3; i++)
            {
                IHealthEffect fracture = EffectsManager.FindEffect<IFracture>(_health, part);
                ActiveHealthController.Effect effect = (fracture as Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase)?.TryCast<ActiveHealthController.Effect>();
                if (effect == null)
                {
                    return;
                }

                effect.ForceRemove();
            }
        }

        /// <summary>The game treats a destroyed head or chest as dead, so they come back with 1 HP.</summary>
        private void RestoreVitalParts()
        {
            RestoreToOne(EBodyPart.Head);
            RestoreToOne(EBodyPart.Chest);
        }

        private void RestoreToOne(EBodyPart part)
        {
            if (!_health.IsBodyPartDestroyed(part) && _health.GetBodyPartHealth(part).Current > 0f)
            {
                return;
            }

            _health.FullRestoreBodyPart(part);
            float current = _health.GetBodyPartHealth(part).Current;
            if (current > 1f)
            {
                _health.ChangeHealth(part, 1f - current, new DamageInfo
                {
                    DamageType = EDamageType.Medicine
                });
            }

            if (_health.IsBodyPartDestroyed(part) || _health.GetBodyPartHealth(part).Current <= 0f)
            {
                throw new InvalidOperationException($"could not restore the {part}");
            }
        }

        private static bool IsVital(EBodyPart part)
        {
            return part == EBodyPart.Head || part == EBodyPart.Chest;
        }

        /// <param name="coeff">The game's damage coefficient from before anything here changed it.</param>
        private void Cover(float coeff)
        {
            if (!_covered)
            {
                _savedCoeff = coeff > 0f ? coeff : 1f;
                _covered = true;
            }

            _health.SetDamageCoeff(0f);
        }

        private void KeepCovered()
        {
            if (_covered && _health.DamageCoeff > 0f)
            {
                _savedCoeff = _health.DamageCoeff;
                _health.SetDamageCoeff(0f);
            }
        }

        private void Uncover()
        {
            if (!_covered)
            {
                return;
            }

            _covered = false;
            if (_health != null && _health.DamageCoeff <= 0f)
            {
                _health.SetDamageCoeff(_savedCoeff);
            }
        }

        private void EndProtection()
        {
            if (_phase == Phase.LastStand || _phase == Phase.Dying)
            {
                _ignoredUntil = Time.unscaledTime + _config.LastStandTruce.Value;
            }

            _phase = Phase.None;
            _stoppedDeath = false;
            _mind.Held = false;
            ForgetKiller();
            Uncover();
        }

        /// <summary>For the death screen and the statistics: later hits must not take the credit.</summary>
        private void RememberKiller()
        {
            _killerInfo = _player.LastDamageInfo;
            _killer = _player.LastAggressor;
            _killerType = _player.LastDamageType;
            _killerPart = _player.LastDamagedBodyPart;
            _hasKiller = true;
        }

        private void RestoreKiller()
        {
            if (!_hasKiller || _player == null)
            {
                return;
            }

            _player.LastDamageInfo = _killerInfo;
            _player.LastAggressor = _killer;
            _player.LastDamageType = _killerType;
            _player.LastDamagedBodyPart = _killerPart;
        }

        private void ForgetKiller()
        {
            _hasKiller = false;
            _killerInfo = default;
            _killer = null;
        }

        /// <summary>Ten samples a minute apart, as C:U keeps them.</summary>
        private void TickMood()
        {
            _moodTimer += Time.deltaTime;
            if (_moodTimer < MoodSampleSeconds)
            {
                return;
            }

            _moodTimer = 0f;
            for (int i = _moods.Length - 1; i > 0; i--)
            {
                _moods[i] = _moods[i - 1];
            }

            _moods[0] = _vitals.Mood;
        }

        private void Attempt(string what, Action action)
        {
            try
            {
                action();
            }
            catch (Exception exception)
            {
                _log.LogError($"Casualties Unescaped: {what} failed: {exception}");
            }
        }
    }
}
