using System;
using EFT.UI.Matchmaker;
using HarmonyLib;

namespace CasualtiesUnescaped.Patches
{
    /// <summary>The screen where you choose between PMC and SCAV opens.</summary>
    [HarmonyPatch(typeof(MatchMakerSideSelectionScreen), nameof(MatchMakerSideSelectionScreen.Show), new[] { typeof(MatchMakerSideSelectionScreen.RaidSideSelectionScreenController) })]
    internal static class SideScreenPatch
    {
        private static void Postfix(MatchMakerSideSelectionScreen __instance)
        {
            try
            {
                CuUnchippedSwitch.Show(__instance);
            }
            catch (Exception exception)
            {
                CasualtiesUnescapedPlugin.LogSource?.LogError($"Casualties Unescaped: the unchipped switch could not be shown: {exception}");
            }
        }
    }
}
