using System;
using System.Collections.Generic;
using BepInEx.Logging;
using Comfort.Common;
using EFT;
using EFT.Ballistics;
using EFT.InputSystem;
using EFT.InventoryLogic;
using GameEffects = Il2CppSystems.Effects.Effects;
using UnityEngine;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// What a damaged brain does to you, following Body.HandlePeriodicChecks in C:U: every 30 seconds each fit is
    /// rolled against brain health. C:U lets them overlap; here the winners of a roll take turns.
    /// Everything a fit changes is read from this class every frame, so <see cref="Clear"/> undoes all of it.
    /// </summary>
    internal sealed class CuBrainFits
    {
        private enum Fit
        {
            None,
            Flash,
            Mirror,
            Freeze,
            Inventory,
            Voice,
            Jump,
            Arms,
            Ringing,
            Trigger,
            Fumble,
            Phantom
        }

        private const float RollSeconds = 30f;
        private const float HealthyAbove = 95f;
        private const float SpeechCooldown = 16f;
        private const float SilentBelow = 50f;
        private const float TriggerBelow = 75f;

        // One shot needs the trigger only for a moment. On automatic this is one to four rounds.
        private const float SingleHold = 0.15f;
        private const float BurstHoldMin = 0.06f;
        private const float BurstHoldMax = 0.25f;
        private const float TriggerLimit = 0.6f;

        private const float EarHeight = 1.6f;
        private const float ShotNear = 25f;
        private const float ShotFar = 60f;
        private const int FlybyRolloff = 20;
        private const float ShotAdrenaline = 25f;
        private const float ShotRushDelay = 1f;

        private const string RingSound = "tinnitus.ogg";
        private const float RingVolume = 0.5f;
        private const float RingFade = 2f;

        private static readonly EPhraseTrigger[] Phrases =
        {
            EPhraseTrigger.OnMutter, EPhraseTrigger.DontKnow, EPhraseTrigger.LostVisual, EPhraseTrigger.Negative, EPhraseTrigger.Roger, EPhraseTrigger.Greetings,
            EPhraseTrigger.NeedHelp, EPhraseTrigger.Toxic
        };

        private readonly CuConfig _config;
        private readonly ManualLogSource _log;
        private readonly CuVitals _vitals;
        private readonly CuUnwilling _unwilling;
        private readonly CuFlashScreen _flash;
        private readonly List<Fit> _queue = new List<Fit>();

        private Fit _fit;
        private float _rollTimer;
        private float _left;
        private float _pause;
        private Player.FirearmController _gun;
        private float _gunUntil;
        private float _gunLimit;
        private bool _triggerFailed;
        private float _sinceSpeech = SpeechCooldown;
        private int _bursts;
        private Vector3 _shotFrom;
        private bool _shotLands;
        private float _rushIn;
        private FlyingBulletSoundPlayer _flyby;

        /// <param name="unwilling">A fit is not your own will, so a low mood does not stop it.</param>
        internal CuBrainFits(CuConfig config, ManualLogSource log, CuVitals vitals, CuUnwilling unwilling)
        {
            _unwilling = unwilling;
            _config = config;
            _log = log;
            _vitals = vitals;
            _flash = new CuFlashScreen(log);
        }

        internal bool Enabled => _config.BrainFits.Value;

        /// <summary>The picture is mirrored and walking is reversed.</summary>
        internal bool Mirrored { get; private set; }

        /// <summary>The legs do not listen. Looking around still works.</summary>
        internal bool Frozen => _fit == Fit.Freeze;

        /// <summary>The arms are too weak to aim. Firing from the hip still works.</summary>
        internal bool ArmsWeak => _fit == Fit.Arms;

        /// <summary>0 to 1: how deaf the ringing makes you right now.</summary>
        internal float Deafness => _fit == Fit.Ringing ? Mathf.Clamp01(_left / RingFade) : 0f;

        /// <summary>Brain health for the picture.</summary>
        internal float SeenBrain => Enabled ? _vitals.Blood.Brain : 100f;

        /// <summary>Call every frame from a second place: the trigger may never stay pulled, whatever else fails.</summary>
        internal void Watch()
        {
            if (!ReferenceEquals(_gun, null) && Time.unscaledTime >= _gunLimit)
            {
                ReleaseTrigger();
            }
        }

        /// <param name="awake">False ends everything: unconscious, dying, last stand.</param>
        /// <param name="free">False while on the ground or somewhere a fit could break something.</param>
        internal void Tick(Player player, bool awake, bool free)
        {
            if (!awake || !Enabled)
            {
                Clear();
                return;
            }

            float deltaTime = Time.deltaTime;
            _sinceSpeech += deltaTime;
            _flash.Tick(true);

            // The fit is over before the rush sets in, so it has its own clock.
            if (_rushIn > 0f)
            {
                _rushIn -= deltaTime;
                if (_rushIn <= 0f)
                {
                    _vitals.AddAdrenaline(ShotAdrenaline);
                }
            }

            if (!free)
            {
                _queue.Clear();
                Finish();
                return;
            }

            if (_vitals.Blood.Brain < HealthyAbove && _config.BrainFitRate.Value > 0f)
            {
                _rollTimer += deltaTime * _config.BrainFitRate.Value;
                if (_rollTimer >= RollSeconds)
                {
                    _rollTimer = 0f;
                    Roll(_vitals.Blood.Brain);
                }
            }

            if (_fit != Fit.None)
            {
                Continue(player, deltaTime);
                return;
            }

            _pause -= deltaTime;
            if (_queue.Count > 0 && _pause <= 0f)
            {
                Fit next = _queue[0];
                _queue.RemoveAt(0);
                Begin(player, next);
            }
        }

        internal void Clear()
        {
            ReleaseTrigger();
            _queue.Clear();
            _rollTimer = 0f;
            _rushIn = 0f;
            Finish();
            _flash.End();
        }

        /// <summary>A stroke: the same flash a badly damaged brain gives, right now.</summary>
        internal void Stroke()
        {
            if (Enabled)
            {
                _flash.Begin();
            }
        }

        private void Roll(float brain)
        {
            _queue.Clear();
            float damage = 1f - brain * 0.01f;
            Add(Fit.Flash, brain < 90f ? damage : 0f);
            Add(Fit.Mirror, brain < 90f ? damage * 0.8f : 0f);

            // C:U jumps and drops its attacks at a flat 2.5% each, which here would mean about never.
            Add(Fit.Jump, brain < 90f ? damage * 0.3f : 0f);
            Add(Fit.Arms, brain < 85f ? damage * 0.4f : 0f);
            Add(Fit.Ringing, brain < 90f ? damage * 0.4f : 0f);

            // C:U uses whatever you hold at a flat 44%. A gunshot costs more, so this is the rarest fit:
            // 4% just below 75 brain health, 11% at 50, 16% at 30.
            Add(Fit.Trigger, brain < TriggerBelow && _config.BrainTrigger.Value ? 0.04f + 0.2f * (TriggerBelow - brain) / TriggerBelow : 0f);

            // Not in C:U. Put custom ones here.
            Add(Fit.Freeze, brain < 80f ? 1f - brain * 0.006f : 0f);
            Add(Fit.Fumble, brain < 85f && _config.BrainFumble.Value ? damage * 0.5f : 0f);
            Add(Fit.Phantom, brain < 80f && _config.BrainPhantomShots.Value ? damage * 0.4f : 0f);

            // C:U rolls the health screen and the crafting screen at half the damage each.
            Add(Fit.Inventory, 1f - (1f - damage * 0.5f) * (1f - damage * 0.5f));
            Add(Fit.Voice, brain > SilentBelow ? damage * 0.75f : 0f);

            for (int i = _queue.Count - 1; i > 0; i--)
            {
                int other = UnityEngine.Random.Range(0, i + 1);
                (_queue[i], _queue[other]) = (_queue[other], _queue[i]);
            }
        }

        private void Add(Fit fit, float chance)
        {
            if (UnityEngine.Random.value < chance)
            {
                _queue.Add(fit);
            }
        }

        private void Begin(Player player, Fit fit)
        {
            _fit = fit;
            switch (fit)
            {
                case Fit.Flash:
                    _flash.Begin();
                    break;
                case Fit.Mirror:
                    _bursts = UnityEngine.Random.Range(6, 12);
                    Mirrored = true;
                    _left = UnityEngine.Random.Range(0.25f, 2f);
                    break;
                case Fit.Freeze:
                    _left = UnityEngine.Random.Range(1f, 3f);
                    break;
                case Fit.Jump:
                    Jump(player);
                    Finish();
                    break;
                case Fit.Arms:
                    _left = UnityEngine.Random.Range(3f, 5f);
                    DropArms(player);
                    break;
                case Fit.Ringing:
                    _left = UnityEngine.Random.Range(6f, 10f);
                    CasualtiesUnescapedPlugin.Soundtrack?.PlayOwn(RingSound, RingVolume, true);
                    break;
                case Fit.Trigger:
                    PullTrigger(player);
                    if (ReferenceEquals(_gun, null))
                    {
                        Finish();
                    }

                    break;
                case Fit.Fumble:
                    Fumble(player);
                    Finish();
                    break;
                case Fit.Phantom:
                    _left = UnityEngine.Random.Range(0.1f, 0.25f);
                    PhantomShot(player);
                    break;
                case Fit.Inventory:
                    ToggleInventory(player);
                    Finish();
                    break;
                case Fit.Voice:
                    Speak();
                    Finish();
                    break;
            }
        }

        private void Continue(Player player, float deltaTime)
        {
            _left -= deltaTime;
            switch (_fit)
            {
                case Fit.Flash:
                    if (!_flash.Running)
                    {
                        Finish();
                    }

                    return;
                case Fit.Mirror:
                    if (_left > 0f)
                    {
                        return;
                    }

                    if (Mirrored)
                    {
                        Mirrored = false;
                        _left = UnityEngine.Random.Range(0.6f, 2.5f);
                        _bursts--;
                        if (_bursts <= 0)
                        {
                            Finish();
                        }
                    }
                    else
                    {
                        Mirrored = true;
                        _left = UnityEngine.Random.Range(0.25f, 2f);
                    }

                    return;
                case Fit.Trigger:
                    if (Time.unscaledTime >= _gunUntil)
                    {
                        ReleaseTrigger();
                        Finish();
                    }

                    return;
                case Fit.Ringing:
                    CasualtiesUnescapedPlugin.Soundtrack?.SetOwnVolume(RingSound, RingVolume * Deafness);
                    break;
                case Fit.Phantom:
                    if (_left <= 0f)
                    {
                        PhantomBullet(player);
                    }

                    break;
            }

            if (_left <= 0f)
            {
                Finish();
            }
        }

        /// <summary>Ends the current fit only. The flash has its own time and is ended by <see cref="Clear"/>.</summary>
        private void Finish()
        {
            ReleaseTrigger();
            if (_fit == Fit.Ringing)
            {
                CasualtiesUnescapedPlugin.Soundtrack?.StopOwn(RingSound);
            }

            if (_fit != Fit.None)
            {
                _pause = UnityEngine.Random.Range(1f, 3f);
            }

            _fit = Fit.None;
            _left = 0f;
            _bursts = 0;
            Mirrored = false;
        }

        private void Speak()
        {
            if (_sinceSpeech < SpeechCooldown)
            {
                return;
            }

            EPhraseTrigger phrase = Phrases[UnityEngine.Random.Range(0, Phrases.Length)];
            if (CuBodyActs.Say(phrase))
            {
                _sinceSpeech = 0f;
            }
        }

        /// <summary>
        /// Presses the inventory key, so the game's own rules apply. Left alone while the hands are busy.
        /// </summary>
        private void ToggleInventory(Player player)
        {
            try
            {
                if (HandsBusy(player))
                {
                    return;
                }

                GamePlayerOwner owner = player.GetComponent<GamePlayerOwner>();
                if (owner == null)
                {
                    return;
                }

                if (player.IsInventoryOpened)
                {
                    owner.CloseInventoryIfOpen();
                }
                else
                {
                    _unwilling.PressThrough(owner, ECommand.ToggleInventory);
                }
            }
            catch (Exception exception)
            {
                _log.LogError($"Casualties Unescaped: toggling the inventory failed: {exception}");
            }
        }

        /// <summary>Presses the jump key, so the game's own rules and stamina apply.</summary>
        private void Jump(Player player)
        {
            if (InMenu(player) || HandsBusy(player))
            {
                return;
            }

            player.GetComponent<GamePlayerOwner>()?.TranslateCommand(ECommand.Jump);
        }

        /// <summary>
        /// Reloads once or pulls the charging handle for no reason, through the game's own keys.
        /// </summary>
        private void Fumble(Player player)
        {
            try
            {
                if (InMenu(player) || HandsBusy(player) || player.HandsController.TryCast<Player.FirearmController>() == null)
                {
                    return;
                }

                ECommand command = UnityEngine.Random.value < 0.5f ? ECommand.ReloadWeapon : ECommand.CheckChamber;
                _unwilling.PressThrough(player.GetComponent<GamePlayerOwner>(), command);
            }
            catch (Exception exception)
            {
                _log.LogError($"Casualties Unescaped: handling the weapon failed: {exception}");
            }
        }

        /// <summary>A shot nobody fired, from somewhere around you. Only you hear it.</summary>
        private void PhantomShot(Player player)
        {
            try
            {
                Vector2 way = UnityEngine.Random.insideUnitCircle.normalized;
                _shotFrom = player.transform.position + Vector3.up * EarHeight + new Vector3(way.x, 0f, way.y) * UnityEngine.Random.Range(ShotNear, ShotFar);
                _shotLands = UnityEngine.Random.value < 0.5f;

                SoundBank bank = NearbyGunBank();
                if (bank == null || !MonoBehaviourSingleton<BetterAudio>.Instantiated)
                {
                    return;
                }

                PlayOptions options = PlayOptions.Default;
                MonoBehaviourSingleton<BetterAudio>.Instance.PlayAtPoint(_shotFrom, bank, ref options);
                _rushIn = ShotRushDelay;
            }
            catch (Exception exception)
            {
                _log.LogError($"Casualties Unescaped: the phantom shot failed: {exception}");
            }
        }

        /// <summary>The bullet of the phantom shot: into the ground next to you, or past your head.</summary>
        private void PhantomBullet(Player player)
        {
            try
            {
                Vector3 feet = player.transform.position;
                Vector2 way = UnityEngine.Random.insideUnitCircle.normalized;
                Vector3 beside = new Vector3(way.x, 0f, way.y);
                if (_shotLands)
                {
                    Vector3 above = feet + beside * UnityEngine.Random.Range(0.6f, 1.8f) + Vector3.up;
                    if (!Physics.Raycast(above, Vector3.down, out RaycastHit hit, 3f, LayersMaskController.HighPolyWithTerrainMask))
                    {
                        return;
                    }

                    BallisticCollider ground = hit.collider.GetComponent<BallisticCollider>();
                    if (ground != null && Singleton<GameEffects>.Instantiated)
                    {
                        Singleton<GameEffects>.Instance.Emit(ground.TypeOfMaterial, ground, hit.point, hit.normal, (hit.point - _shotFrom).normalized);
                    }

                    return;
                }

                if (_flyby == null)
                {
                    _flyby = UnityEngine.Object.FindObjectOfType<FlyingBulletSoundPlayer>();
                }

                if (_flyby == null || !MonoBehaviourSingleton<BetterAudio>.Instantiated)
                {
                    return;
                }

                var clips = _flyby._sources;
                if (clips == null || clips.Length == 0)
                {
                    return;
                }

                PlayOptions options = PlayOptions.Default;
                MonoBehaviourSingleton<BetterAudio>.Instance.PlayAtPoint(feet + Vector3.up * EarHeight + beside, clips[UnityEngine.Random.Range(0, clips.Length)],
                    BetterAudio.AudioSourceGroupType.Gunshots, FlybyRolloff, ref options);
            }
            catch (Exception exception)
            {
                _log.LogError($"Casualties Unescaped: the phantom bullet failed: {exception}");
            }
        }

        /// <summary>
        /// The report of a weapon someone in the raid really holds, so it sounds like an enemy.
        /// Automatics give their double shot: the single shot bank holds a whole burst.
        /// </summary>
        private static SoundBank NearbyGunBank()
        {
            GameWorld world = Singleton<GameWorld>.Instance;
            if (world == null || world.AllAlivePlayersList.Count == 0)
            {
                return null;
            }

            var players = world.AllAlivePlayersList;
            int start = UnityEngine.Random.Range(0, players.Count);
            for (int i = 0; i < players.Count; i++)
            {
                Player other = players[(start + i) % players.Count];
                WeaponSoundPlayer sound = other?.HandsController?.TryCast<Player.FirearmController>()?.WeaponSoundPlayer;
                if (sound == null)
                {
                    continue;
                }

                SoundBank bank = sound.GetTargetBank(sound.IsAutoWeapon, false);
                if (bank == null)
                {
                    bank = sound.Body;
                }

                if (bank != null)
                {
                    return bank;
                }
            }

            return null;
        }

        /// <summary>Empties the arm stamina and lowers the sights. They come back up at the game's own pace.</summary>
        private static void DropArms(Player player)
        {
            CuVitalsSystem.DrainStamina(player.Physical?.HandsStamina, 1f);
            Player.FirearmController gun = player.HandsController?.TryCast<Player.FirearmController>();
            if (gun != null && gun.IsAiming)
            {
                gun.SetAim(false);
            }
        }

        /// <summary>
        /// Moves the game's own trigger, so safety, misfires, empty chambers and the fire mode all count.
        /// </summary>
        private void PullTrigger(Player player)
        {
            if (_triggerFailed || InMenu(player) || HandsBusy(player))
            {
                return;
            }

            Player.FirearmController gun = player.HandsController.TryCast<Player.FirearmController>();
            if (gun == null || gun.IsTriggerPressed || gun.IsInLauncherMode() || !gun.CanPressTrigger())
            {
                return;
            }

            bool automatic = gun.Item.FireMode.FireMode == Weapon.EFireMode.fullauto;
            float hold = automatic ? UnityEngine.Random.Range(BurstHoldMin, BurstHoldMax) : SingleHold;

            // Remembered before it is pulled: if pulling fails halfway, it is still let go.
            _gun = gun;
            _gunUntil = Time.unscaledTime + hold;
            _gunLimit = Time.unscaledTime + TriggerLimit;
            try
            {
                gun.SetTriggerPressed(true);
            }
            catch (Exception exception)
            {
                _triggerFailed = true;
                _log.LogError($"Casualties Unescaped: pulling the trigger failed, not trying again: {exception}");
                ReleaseTrigger();
            }
        }

        /// <summary>
        /// Always lets go, even when the player has pulled the trigger meanwhile: they can pull again, but a
        /// trigger that sticks would empty the magazine.
        /// </summary>
        private void ReleaseTrigger()
        {
            if (ReferenceEquals(_gun, null))
            {
                return;
            }

            Player.FirearmController gun = _gun;
            _gun = null;
            try
            {
                // Unity's == also catches a weapon that is gone.
                if (gun != null)
                {
                    gun.SetTriggerPressed(false);
                }
            }
            catch (Exception exception)
            {
                _triggerFailed = true;
                _log.LogError($"Casualties Unescaped: letting go of the trigger failed: {exception}");
            }
        }

        /// <summary>The game locks the cursor only while you are playing.</summary>
        internal static bool InMenu(Player player)
        {
            return player.IsInventoryOpened || Cursor.lockState != CursorLockMode.Locked;
        }

        internal static bool HandsBusy(Player player)
        {
            Player.AbstractHandsController hands = player.HandsController;
            if (hands == null || hands.IsInInteractionStrictCheck())
            {
                return true;
            }

            Player.FirearmController gun = hands.TryCast<Player.FirearmController>();
            if (gun != null)
            {
                return gun.IsInReloadOperation() || gun.IsHandsProcessing();
            }

            // Medicine, food and grenades in hand must not be interrupted.
            return hands.TryCast<Player.KnifeController>() == null && hands.TryCast<Player.EmptyHandsController>() == null;
        }
    }
}
