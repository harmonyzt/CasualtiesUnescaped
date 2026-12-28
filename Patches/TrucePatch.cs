using HarmonyLib;

namespace CasualtiesUnescaped.Patches
{
    /// <summary>The one place where a group of bots decides who its enemies are. See <see cref="CuTruce"/>.</summary>
    [HarmonyPatch(typeof(BotGroupHostility), nameof(BotGroupHostility.UpdateHostilityStatusForAllPlayers))]
    internal static class TrucePatch
    {
        private static bool Prefix(BotGroupHostility __instance)
        {
            return CuTruce.AllowDecision(__instance);
        }
    }
}
