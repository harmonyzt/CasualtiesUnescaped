using System;
using EFT;
using EFT.InventoryLogic;
using UnityEngine;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// How much a noise hurts your ears. Bigger rounds are worse, a suppressor and a headset help a lot,
    /// and as in C:U ears that already ring take five times less from each further shot.
    /// </summary>
    internal static class CuHearing
    {
        /// <summary>Muzzle energy in joules that counts as 1. Around a 5.56 rifle round.</summary>
        private const float NormalEnergy = 1700f;

        private const float SuppressedShare = 0.12f;
        private const float NumbAbove = 20f;
        private const float NumbShare = 0.2f;

        internal static float Shot(float perShot, float falloff, bool indoor, float indoorMultiplier, bool headset, float headsetProtection, bool suppressed, Ammo ammo,
            float hearingDamage)
        {
            float damage = perShot * falloff * falloff * Energy(ammo);
            damage *= indoor ? indoorMultiplier : 1f;
            damage *= headset ? 1f - headsetProtection : 1f;
            damage *= suppressed ? SuppressedShare : 1f;
            damage *= hearingDamage > NumbAbove ? NumbShare : 1f;
            return damage;
        }

        internal static bool HasHeadset(Player player)
        {
            InventoryEquipment equipment = player.Equipment;
            return equipment != null && equipment.GetSlot(EquipmentSlot.Earpiece)?.ContainedItem != null;
        }

        private static float Energy(Ammo ammo)
        {
            try
            {
                if (ammo == null)
                {
                    return 1f;
                }

                float speed = ammo.GetBulletSpeed;
                // The mass is that of one pellet; a shotgun fires all of them at once.
                float energy = 0.5f * ammo.BulletMassGram * 0.001f * speed * speed * Mathf.Max(1, ammo.ProjectileCount);
                return energy > 0f ? Mathf.Clamp(Mathf.Sqrt(energy / NormalEnergy), 0.5f, 2f) : 1f;
            }
            catch (Exception)
            {
                return 1f;
            }
        }
    }
}
