using System;
using EFT;
using EFT.InventoryLogic;
using EFT.RocketLauncher.Explosion;
using HarmonyLib;
using UnityEngine;

namespace CasualtiesUnescaped.Patches
{
    /// <summary>
    /// Reports every firearm discharge to the vitals layer
    /// </summary>
    [HarmonyPatch(typeof(Player.FirearmController), "Shot", new[] { typeof(Weapon), typeof(Ammo), typeof(int), typeof(bool) })]
    internal static class GunshotPatch
    {
        private static void Postfix(Player.FirearmController __instance, Ammo __1)
        {
            try
            {
                Player shooter = __instance == null ? null : __instance._player;
                if (shooter != null)
                {
                    CasualtiesUnescapedPlugin.Vitals?.OnGunshot(shooter, __1, __instance.IsSilenced);
                }
            }
            catch (Exception exception)
            {
                CasualtiesUnescapedPlugin.LogSource?.LogError($"Casualties Unescaped: gunshot handling failed: {exception}");
            }
        }
    }

    /// <summary>
    /// Reports explosions so the hearing, trauma and sanity effects react to blasts near
    /// the player. Dummy items (smoke, flares) do not blast and are ignored.
    /// Rockets never come through here, see <see cref="RocketExplosionPatch"/>.
    /// </summary>
    [HarmonyPatch(typeof(ExplosionSharedMethods), "Explosion")]
    internal static class ExplosionPatch
    {
        private static void Postfix(IExplosiveItem grenadeItem, Vector3 explosionPosition)
        {
            try
            {
                if (grenadeItem != null && !grenadeItem.IsDummy)
                {
                    BlastReporter.Report(explosionPosition, false, grenadeItem.MaxExplosionDistance);
                }
            }
            catch (Exception exception)
            {
                CasualtiesUnescapedPlugin.LogSource?.LogError($"Casualties Unescaped: explosion handling failed: {exception}");
            }
        }
    }

    /// <summary>
    /// Reports rocket blasts
    /// </summary>
    [HarmonyPatch(typeof(RocketSoundPlayer), "PlayExplosionSound", new[] { typeof(Vector3) })]
    internal static class RocketExplosionPatch
    {
        /// <summary>The sound does not say how far the rocket hurts. As far as the biggest grenades.</summary>
        private const float RocketRange = 10f;

        private static void Prefix(Vector3 position)
        {
            try
            {
                BlastReporter.Report(position, true, RocketRange);
            }
            catch (Exception exception)
            {
                CasualtiesUnescapedPlugin.LogSource?.LogError($"Casualties Unescaped: rocket explosion handling failed: {exception}");
            }
        }
    }

    /// <summary>
    /// Passes blasts to the vitals layer
    /// </summary>
    internal static class BlastReporter
    {
        private const float SameBlastSeconds = 0.25f;
        private const float SameBlastMetres = 2f;

        private static bool _hasLast;
        private static bool _lastWasRocket;
        private static float _lastTime;
        private static Vector3 _lastPosition;

        internal static void Report(Vector3 position, bool rocket, float range)
        {
            float now = Time.unscaledTime;
            if (_hasLast && _lastWasRocket != rocket && now - _lastTime <= SameBlastSeconds && Vector3.Distance(position, _lastPosition) <= SameBlastMetres)
            {
                return;
            }

            _hasLast = true;
            _lastWasRocket = rocket;
            _lastTime = now;
            _lastPosition = position;
            CasualtiesUnescapedPlugin.Vitals?.OnExplosion(position, range);
        }
    }
}
