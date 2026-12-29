using System;
using EFT.HealthSystem;
using HarmonyLib;
using UnityEngine;

namespace CasualtiesUnescaped.Patches
{
    /// <summary>
    /// Slows (or speeds up) Tarkov's own use of energy and hydration for the local player
    /// </summary>
    [HarmonyPatch(typeof(ActiveHealthController.Existence), nameof(ActiveHealthController.Existence.RegularUpdate))]
    internal static class DrainPatch
    {
        private const float RateInterval = 1f;

        private static float _nextRate;
        private static bool _failed;

        private static void Prefix(ActiveHealthController.Existence __instance, ref float __0)
        {
            if (_failed)
            {
                return;
            }

            try
            {
                CuVitalsSystem vitals = CasualtiesUnescapedPlugin.Vitals;
                CuConfig config = CasualtiesUnescapedPlugin.Settings;
                if (vitals == null || config == null || !config.Enabled.Value || !vitals.IsLocal(__instance.HealthController))
                {
                    return;
                }

                float factor = config.NativeDrain.Value;
                __0 *= factor;

                // The health screen shows this rate. The game only sets it at the start and when the stomach breaks.
                if (Time.unscaledTime < _nextRate)
                {
                    return;
                }

                _nextRate = Time.unscaledTime + RateInterval;
                __instance.SetHealthRatesPerSecond(0f, -__instance.GetEnergyDamage() * factor, -__instance.GetHydrationDamage() * factor, 0f);
            }
            catch (Exception exception)
            {
                _failed = true;
                CasualtiesUnescapedPlugin.LogSource?.LogError($"Casualties Unescaped: changing Tarkov's food and water drain failed, turned off: {exception}");
            }
        }
    }
}
