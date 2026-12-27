using System;
using System.Collections.Generic;
using BepInEx.Logging;
using CasualtiesUnescaped.Coop;
using EFT;
using EFT.Interactive;
using EFT.InventoryLogic;
using EFTEffectManager;
using UnityEngine;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// Cuts from broken glass. Windows: the game itself tells when your body touches a piece that is still stuck in
    /// the frame. Shards: lying down on them, crawling over them or falling onto them. C:U's own ground glass only
    /// cuts bare feet, and everyone here wears boots, so plain walking is safe.
    /// </summary>
    internal sealed class CuGlass
    {
        private const string Sound = "glassshard.ogg";
        private const string CrunchSound = "glass.ogg";
        private const float CutVolume = 0.9f;
        private const float CrunchVolume = 0.5f;

        // Pain on top of what the bleed itself adds. The limit is just below what knocks you out by itself.
        private const float LightPain = 38f;
        private const float HeavyPain = 55f;
        private const float HeadPain = 10f;
        private const float PainLimit = 72f;

        // Chances for bare skin, before the setting, speed and gear.
        private const float WindowChance = 0.45f;
        private const float LieDownChance = 0.30f;
        private const float CrawlChance = 0.12f;
        private const float FallChance = 0.50f;
        private const float CollapseChance = 0.50f;

        private const float HeavyShare = 0.12f;
        private const float HeavyShareHead = 0.20f;

        /// <summary>For each cut to the head, before the setting and whatever covers the eyes.</summary>
        private const float EyeChance = 0.2f;
        private const string EyeSound = "cuteye.ogg";

        /// <summary>One pass through a window touches many pieces: only the first in this time is rolled.</summary>
        private const float SameContactSeconds = 2f;

        private const float AnyWoundPause = 10f;
        private const float SameWindowPause = 90f;
        private const float CrawlStep = 1.5f;
        private const float FallHeight = 1.5f;

        // Metres from the middle of the head within which a piece can reach it.
        private const float HeadReachUp = 0.28f;
        private const float HeadReachSide = 0.6f;

        private const float ArmourLeaves = 0.12f;
        private const float ClothLeaves = 0.7f;

        private readonly CuConfig _config;
        private readonly ManualLogSource _log;
        private readonly CuVitals _vitals;
        private readonly CuEyeDebris _eyes;
        private readonly Dictionary<IntPtr, float> _windows = new Dictionary<IntPtr, float>();

        private float _contactUntil;
        private float _nextWound;
        private bool _wasProne;
        private bool _wasDown;
        private bool _airborne;
        private float _highest;
        private float _crawled;
        private Vector3 _last;
        private bool _hasLast;

        internal CuGlass(CuConfig config, ManualLogSource log, CuVitals vitals, CuEyeDebris eyes)
        {
            _config = config;
            _log = log;
            _vitals = vitals;
            _eyes = eyes;
        }

        internal void Reset()
        {
            _windows.Clear();
            _contactUntil = _nextWound = 0f;
            _wasProne = _wasDown = _airborne = _hasLast = false;
            _crawled = 0f;
        }

        private bool Active => _config.GlassEnabled.Value && _config.GlassChance.Value > 0f;

        /// <summary>The body touched a piece that is stuck in a frame.</summary>
        internal void OnWindow(Player player, WindowBreaker window, Vector3 piece)
        {
            float now = Time.time;
            if (!Active || now < _contactUntil)
            {
                return;
            }

            _contactUntil = now + SameContactSeconds;

            // On top of the game's own sound for the piece that breaks off, whether it cuts you or not.
            CuCoop.PlayBodySound(CrunchSound, CrunchVolume);
            IntPtr key = window == null ? PlaceKey(piece) : window.Pointer;
            if (now < _nextWound || (_windows.TryGetValue(key, out float until) && now < until))
            {
                return;
            }

            EBodyPart part = PartAt(player, piece);
            float speed = player.Velocity.magnitude;
            float pace = Mathf.Lerp(0.5f, 1.4f, Mathf.InverseLerp(0.5f, 4.5f, speed));
            if (Roll(player, part, WindowChance * pace))
            {
                _windows[key] = now + SameWindowPause;
            }
        }

        /// <summary>Stands in for a window that cannot be told from its piece: two metres around it.</summary>
        private static IntPtr PlaceKey(Vector3 piece)
        {
            return (IntPtr)HashCode.Combine(Mathf.RoundToInt(piece.x * 0.5f), Mathf.RoundToInt(piece.y * 0.5f), Mathf.RoundToInt(piece.z * 0.5f));
        }

        /// <summary>Call every frame while alive in a raid.</summary>
        /// <param name="down">The body lies limp on the ground.</param>
        internal void Tick(Player player, bool down)
        {
            MovementContext movement = player.MovementContext;
            if (movement == null)
            {
                return;
            }

            Vector3 position = player.Position;
            float moved = _hasLast ? Vector3.Distance(position, _last) : 0f;
            _last = position;
            _hasLast = true;

            bool prone = player.IsInPronePose;
            bool lay = prone && !_wasProne && !down;
            bool collapsed = down && !_wasDown;
            _wasProne = prone;
            _wasDown = down;

            float fall = 0f;
            if (down)
            {
                _airborne = false;
            }
            else if (!movement.IsGrounded)
            {
                _highest = _airborne ? Mathf.Max(_highest, position.y) : position.y;
                _airborne = true;
            }
            else if (_airborne)
            {
                _airborne = false;
                fall = _highest - position.y;
            }

            // Teleports are not crawling.
            _crawled = prone && !down && moved < 1f ? _crawled + moved : 0f;
            bool crawled = _crawled >= CrawlStep;
            if (crawled)
            {
                _crawled = 0f;
            }

            if (!(lay || collapsed || crawled || fall >= FallHeight) || !Active || Time.time < _nextWound
                || player.CurrentSurface != BaseBallistic.ESurfaceSound.Glass)
            {
                return;
            }

            if (collapsed)
            {
                Roll(player, Pick(0.2f, 0.4f, 0.15f, 0.15f), CollapseChance);
            }
            else if (fall >= FallHeight)
            {
                Roll(player, Pick(0.05f, 0.35f, 0.05f, 0.05f), FallChance);
            }
            else
            {
                Roll(player, Pick(0.1f, 0.5f, 0.12f, 0.12f), lay ? LieDownChance : CrawlChance);
            }
        }

        /// <summary>The rest of the shares goes to the legs.</summary>
        private static EBodyPart Pick(float head, float arms, float chest, float stomach)
        {
            float value = UnityEngine.Random.value;
            bool left = UnityEngine.Random.value < 0.5f;
            if ((value -= head) < 0f)
            {
                return EBodyPart.Head;
            }

            if ((value -= arms) < 0f)
            {
                return left ? EBodyPart.LeftArm : EBodyPart.RightArm;
            }

            if ((value -= chest) < 0f)
            {
                return EBodyPart.Chest;
            }

            return value - stomach < 0f ? EBodyPart.Stomach : left ? EBodyPart.LeftLeg : EBodyPart.RightLeg;
        }

        /// <summary>What of you is at the height of the piece. The head only when it is really next to it.</summary>
        private static EBodyPart PartAt(Player player, Vector3 piece)
        {
            Vector3 feet = player.Position;
            Vector3 head = player.PlayerBones.Head.position;
            Vector3 toHead = piece - head;
            if (Mathf.Abs(toHead.y) <= HeadReachUp && new Vector2(toHead.x, toHead.z).magnitude <= HeadReachSide)
            {
                return EBodyPart.Head;
            }

            bool right = Vector3.Dot(player.Transform.right, piece - feet) > 0f;
            float height = (piece.y - feet.y) / Mathf.Max(0.3f, head.y - feet.y);
            if (height < 0.5f)
            {
                return right ? EBodyPart.RightLeg : EBodyPart.LeftLeg;
            }

            // Arms go first through a window.
            if (UnityEngine.Random.value < 0.6f)
            {
                return right ? EBodyPart.RightArm : EBodyPart.LeftArm;
            }

            return height < 0.65f ? EBodyPart.Stomach : EBodyPart.Chest;
        }

        private bool Roll(Player player, EBodyPart part, float chance)
        {
            float gear = GearLeaves(player, part);
            chance = Mathf.Clamp01(chance * _config.GlassChance.Value * gear);
            if (UnityEngine.Random.value >= chance)
            {
                return false;
            }

            bool heavy = UnityEngine.Random.value < (part == EBodyPart.Head ? HeavyShareHead : HeavyShare);
            if (!(player.ActiveHealthController.DamageCoeff > 0f)
                || !EffectsManager.ApplyBleed(player.ActiveHealthController, part, heavy))
            {
                return false;
            }

            _nextWound = Time.time + AnyWoundPause;
            _vitals.HurtPart(part, (heavy ? HeavyPain : LightPain) + (part == EBodyPart.Head ? HeadPain : 0f), PainLimit);
            CuCoop.PlayBodySound(Sound, CutVolume);
            if (part == EBodyPart.Head && !_vitals.Regrowth.EyesGone
                && UnityEngine.Random.value < EyeChance * _config.EyeLossChance.Value * _eyes.GearLeaves(player))
            {
                LoseEye(player, heavy);
            }

            return true;
        }

        private void LoseEye(Player player, bool heavy)
        {
            if (!heavy)
            {
                CuBarbs.Worsen(player.ActiveHealthController, EBodyPart.Head);
            }

            _vitals.Regrowth.TakeEye(_vitals);
            CuCoop.PlayBodySound(EyeSound, 0.8f);
            CuBodyActs.SayPain();
            CuBodyActs.Shake(0.8f, 2f);
        }

        /// <summary>Share of the chance that your gear leaves on this part. 1 is bare.</summary>
        internal float GearLeaves(Player player, EBodyPart part)
        {
            try
            {
                float leaves = 1f;
                InventoryEquipment equipment = player.Equipment;
                if (part == EBodyPart.Head)
                {
                    leaves *= CuVitals.Worn(equipment, EquipmentSlot.Headwear) ? ClothLeaves : 1f;
                    leaves *= CuVitals.Worn(equipment, EquipmentSlot.FaceCover) ? ClothLeaves : 1f;
                    leaves *= CuVitals.Worn(equipment, EquipmentSlot.Eyewear) ? 0.85f : 1f;
                }
                else if (part == EBodyPart.Chest || part == EBodyPart.Stomach)
                {
                    leaves *= CuVitals.Worn(equipment, EquipmentSlot.TacticalVest) ? ClothLeaves : 1f;
                }

                EBodyPartColliderType[] places = Places(part);
                EBodyPartColliderType place = places[UnityEngine.Random.Range(0, places.Length)];
                var armours = new Il2CppSystem.Collections.Generic.List<ArmorComponent>();
                player.Inventory.GetPutOnArmorsNonAlloc(armours);
                for (int i = 0; i < armours.Count; i++)
                {
                    ArmorComponent armour = armours[i];
                    if (armour != null && armour.Repairable.Durability > 0f && armour.ShotMatches(place, default))
                    {
                        return leaves * ArmourLeaves;
                    }
                }

                return leaves;
            }
            catch (Exception exception)
            {
                if (!_gearFailed)
                {
                    _gearFailed = true;
                    _log.LogError($"Casualties Unescaped: reading armour against glass and wire failed: {exception}");
                }

                return 0.5f;
            }
        }

        private bool _gearFailed;

        private static EBodyPartColliderType[] Places(EBodyPart part)
        {
            switch (part)
            {
                case EBodyPart.Head:
                    return new[] { EBodyPartColliderType.HeadCommon, EBodyPartColliderType.ParietalHead, EBodyPartColliderType.Eyes, EBodyPartColliderType.Jaw };
                case EBodyPart.Chest:
                    return new[] { EBodyPartColliderType.RibcageUp };
                case EBodyPart.Stomach:
                    return new[] { EBodyPartColliderType.Pelvis };
                case EBodyPart.LeftArm:
                    return new[] { EBodyPartColliderType.LeftUpperArm, EBodyPartColliderType.LeftForearm };
                case EBodyPart.RightArm:
                    return new[] { EBodyPartColliderType.RightUpperArm, EBodyPartColliderType.RightForearm };
                case EBodyPart.LeftLeg:
                    return new[] { EBodyPartColliderType.LeftThigh, EBodyPartColliderType.LeftCalf };
                default:
                    return new[] { EBodyPartColliderType.RightThigh, EBodyPartColliderType.RightCalf };
            }
        }
    }
}
