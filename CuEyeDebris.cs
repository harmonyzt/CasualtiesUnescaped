using System;
using BepInEx.Logging;
using EFT;
using EFT.InventoryLogic;
using UnityEngine;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// Dirt in your eyes after a close blast. C:U only knows eyes that are there or gone, so the rules are this
    /// mod's own: close, in front of you and with nothing over your eyes is worst. It blinks itself out in about two
    /// minutes, and water rinses most of it out.
    /// </summary>
    internal sealed class CuEyeDebris
    {
        /// <summary>Dust flies a little further than the fragments and pressure.</summary>
        private const float ReachFactor = 1.25f;
        private const float LeastReach = 5f;
        private const float MostReach = 14f;

        /// <summary>Less than this is blinked away at once.</summary>
        private const float Least = 8f;

        private const float FadePerSecond = 0.8f;
        private const float RinseAmount = 75f;
        private const float BehindShare = 0.1f;

        /// <summary>More of the same dirt adds less.</summary>
        private const float RepeatShare = 0.35f;

        // What gear lets through to the eyes.
        private const float SealedLeaves = 0.05f;
        private const float ShieldLeaves = 0.15f;
        private const float GogglesLeaves = 0.2f;
        private const float GlassesLeaves = 0.45f;

        private const float MostBlur = 0.9f;
        private const float BlinkFrom = 35f;
        private const float BlinkSeconds = 0.24f;

        // GP-5, GP-7, Avon M53A1, MSA Millennium.
        private static readonly string[] GasMasks =
        {
            "5b432c305acfc40019478128", "60363c0c92ec1c31037959f5", "689b880fff8b4adc420f5b56", "6a83168651cfbe231b091a0f"
        };

        internal static bool IsGasMask(string template)
        {
            return Array.IndexOf(GasMasks, template) >= 0;
        }

        private const string WeldingGoggles = "61c18d83b00456371a66814b";

        // Bottle of water, Aquamari, emergency ration, purified water, YMXC water.
        private static readonly string[] Water =
        {
            "5448fee04bdc2dbc018b4567", "5c0fa877d174af02a012e1cf", "60098b1705871270cd5352a1", "5d1b33a686f7742523398398",
            "6a3557f841667bc4bb00fea4"
        };

        private readonly ManualLogSource _log;
        private float _nextBlink;
        private float _blink;
        private bool _gearFailed;

        /// <summary>0 to 100.</summary>
        internal float Amount { get; private set; }

        /// <summary>For the shader's blur, on the scale that being unconscious takes to 1.5. Watering eyes swim a little.</summary>
        internal float Blur => Amount * 0.01f * MostBlur * (0.88f + 0.12f * Mathf.Sin(Time.time * 1.7f));

        /// <summary>0 to 1, one with the eyes squeezed shut.</summary>
        internal float Blink => _blink > 0f ? Mathf.Sin(Mathf.PI * _blink / BlinkSeconds) : 0f;

        internal CuEyeDebris(ManualLogSource log)
        {
            _log = log;
        }

        internal void Reset()
        {
            Amount = 0f;
            _blink = 0f;
            _nextBlink = 0f;
        }

        /// <param name="range">How far the explosive itself hurts, in metres.</param>
        /// <param name="strength">The setting. 0 is off.</param>
        internal void Blast(Player player, Vector3 position, float range, float strength)
        {
            Camera camera = CuScreenFx.RaidCamera();
            if (camera == null || strength <= 0f)
            {
                return;
            }

            Vector3 eye = camera.transform.position;
            Vector3 to = position + Vector3.up * 0.3f - eye;
            float distance = to.magnitude;
            float reach = Mathf.Clamp(range * ReachFactor, LeastReach, MostReach);
            if (distance >= reach || CuLensDirt.BehindWall(eye, position))
            {
                return;
            }

            float ahead = Vector3.Dot(camera.transform.forward, to / Mathf.Max(distance, 0.01f));
            float facing = Mathf.Lerp(BehindShare, 1f, Mathf.InverseLerp(-0.3f, 0.6f, ahead));
            float gear = GearLeaves(player);
            float added = 100f * Mathf.Pow(1f - distance / reach, 0.7f) * facing * gear * strength;
            if (added < Least)
            {
                return;
            }

            added = Mathf.Min(added, 100f);
            Amount = Mathf.Min(100f, Mathf.Max(Amount, added) + Mathf.Min(Amount, added) * RepeatShare);
            _nextBlink = 0f;
        }

        /// <summary>A drink was used up. Only water is good for the eyes.</summary>
        /// <param name="share">Part of the whole item. Half a bottle is enough for a full rinse.</param>
        internal void OnDrink(string template, float share)
        {
            if (Amount <= 0f || !IsWater(template))
            {
                return;
            }

            Amount = Mathf.Max(0f, Amount - RinseAmount * Mathf.Clamp01(share * 2f));
        }

        internal static bool IsWater(string template)
        {
            return Array.IndexOf(Water, template) >= 0;
        }

        internal void Tick(float deltaTime)
        {
            Amount = Mathf.Max(0f, Amount - FadePerSecond * deltaTime);
            _blink = Mathf.Max(0f, _blink - deltaTime);
            if (Amount < BlinkFrom)
            {
                return;
            }

            _nextBlink -= deltaTime;
            if (_nextBlink <= 0f)
            {
                _blink = BlinkSeconds;
                _nextBlink = Mathf.Lerp(7f, 2.5f, Amount * 0.01f) * UnityEngine.Random.Range(0.6f, 1.4f);
            }
        }

        /// <summary>Share of what flies at your face that still gets to the eyes. 1 is bare.</summary>
        internal float GearLeaves(Player player)
        {
            float leaves = 1f;
            try
            {
                InventoryEquipment equipment = player.Equipment;
                Item glasses = equipment.GetSlot(EquipmentSlot.Eyewear)?.ContainedItem;
                Item face = equipment.GetSlot(EquipmentSlot.FaceCover)?.ContainedItem;
                if (face != null && IsGasMask(face.StringTemplateId))
                {
                    return SealedLeaves;
                }

                if (glasses != null && glasses.StringTemplateId == WeldingGoggles)
                {
                    return SealedLeaves;
                }

                if (glasses != null)
                {
                    leaves = GlassesLeaves;
                }

                bool shield = false;
                var armours = new Il2CppSystem.Collections.Generic.List<ArmorComponent>();
                player.Inventory.GetPutOnArmorsNonAlloc(armours);
                for (int i = 0; i < armours.Count; i++)
                {
                    ArmorComponent armour = armours[i];
                    if (armour == null || !armour.ShotMatches(EBodyPartColliderType.Eyes, default) || IsRaised(armour.Item))
                    {
                        continue;
                    }

                    if (glasses != null && armour.Item.Id == glasses.Id)
                    {
                        leaves = GogglesLeaves;
                    }
                    else
                    {
                        shield = true;
                    }
                }

                if (shield)
                {
                    leaves *= ShieldLeaves;
                }
            }
            catch (Exception exception)
            {
                if (!_gearFailed)
                {
                    _gearFailed = true;
                    _log.LogError($"Casualties Unescaped: reading what covers the eyes failed: {exception}");
                }
            }

            return leaves;
        }

        /// <summary>A visor that is flipped up protects nothing.</summary>
        private static bool IsRaised(Item item)
        {
            TogglableComponent hinge = item.GetItemComponent<TogglableComponent>();
            return hinge != null && !hinge.On;
        }
    }
}
