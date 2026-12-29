using System;
using EFT.UI.Health;
using HarmonyLib;

namespace CasualtiesUnescaped.Patches
{
    /// <summary>
    /// The energy and hydration numbers of the gear and health screens
    /// </summary>
    [HarmonyPatch(typeof(HealthParametersPanel), nameof(HealthParametersPanel.Update))]
    internal static class OverfillPatch
    {
        private static bool _failed;
        private static bool _readoutFailed;

        private static void Postfix(HealthParametersPanel __instance)
        {
            TickReadout(__instance);
            if (_failed)
            {
                return;
            }

            try
            {
                CasualtiesUnescapedPlugin.Overfill?.Tick(__instance);
            }
            catch (Exception exception)
            {
                _failed = true;
                CasualtiesUnescapedPlugin.Overfill?.Dispose();
                CasualtiesUnescapedPlugin.LogSource?.LogError($"Casualties Unescaped: showing what you overate failed, turned off: {exception}");
            }
        }

        private static void TickReadout(HealthParametersPanel panel)
        {
            if (_readoutFailed)
            {
                return;
            }

            try
            {
                CasualtiesUnescapedPlugin.HealthReadout?.Tick(panel, CasualtiesUnescapedPlugin.Vitals, CasualtiesUnescapedPlugin.Settings.HealthScreenValues.Value);
            }
            catch (Exception exception)
            {
                _readoutFailed = true;
                CasualtiesUnescapedPlugin.LogSource?.LogError($"Casualties Unescaped: temperature and blood pressure on the health screen failed, turned off: {exception}");
            }
        }
    }
}
