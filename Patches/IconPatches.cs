using System;
using EFT.HealthSystem;
using EFT.UI;
using HarmonyLib;

namespace CasualtiesUnescaped.Patches
{
    [HarmonyPatch(typeof(EffectIcon), nameof(EffectIcon.Show), new[] { typeof(EffectDescription), typeof(SimpleTooltip), typeof(bool) })]
    internal static class IconBackgroundPatch
    {
        private static void Postfix(EffectIcon __instance, EffectDescription variation)
        {
            try
            {
                // The game switches an icon on again each time it fills one, so this needs no undoing.
                if (__instance != null && CuUnchipped.Hides(variation?.Type?.Name))
                {
                    __instance.gameObject.SetActive(false);
                    return;
                }

                // Only the HUD uses stacked icons; the inventory shares this method
                if (__instance?.TryCast<StackedEffectIcon>() == null)
                {
                    if (__instance != null)
                    {
                        CasualtiesUnescapedPlugin.Vitals?.Hollow.Icons.OnShown(__instance);
                    }

                    return;
                }

                CasualtiesUnescapedPlugin.IconBackgrounds?.Apply(__instance, variation?.Type?.Name);
            }
            catch (Exception exception)
            {
                CasualtiesUnescapedPlugin.LogSource?.LogError($"Casualties Unescaped: icon background failed: {exception}");
            }
        }
    }
}
