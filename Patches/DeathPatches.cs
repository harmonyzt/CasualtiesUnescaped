using System;
using EFT;
using EFT.HealthSystem;
using HarmonyLib;

namespace CasualtiesUnescaped.Patches
{
    /// <summary>
    /// Stops the local player's death so that <see cref="CuDying"/> can take over
    /// </summary>
    [HarmonyPatch(typeof(ActiveHealthController), nameof(ActiveHealthController.Kill))]
    internal static class KillPatch
    {
        [HarmonyPriority(Priority.Last)]
        private static bool Prefix(ActiveHealthController __instance, EDamageType __0, bool __runOriginal)
        {
            if (!__runOriginal)
            {
                return true;
            }

            CuDying dying = CasualtiesUnescapedPlugin.Vitals?.Dying;
            if (dying == null)
            {
                return true;
            }

            try
            {
                return dying.AllowKill(__instance, __0);
            }
            catch (Exception exception)
            {
                dying.GiveUp();
                CasualtiesUnescapedPlugin.LogSource?.LogError($"Casualties Unescaped: could not take over a death, the game's own one happens: {exception}");
                
                return true;
            }
        }
    }

    /// <summary>
    /// Every way out of a raid ends here: extraction, transit, the clock running out, the final mission.
    /// Someone who is dying at that moment does not count as a survivor.
    /// </summary>
    [HarmonyPatch(typeof(LocalGame), nameof(LocalGame.Stop))]
    internal static class RaidEndPatch
    {
        [HarmonyPriority(Priority.First)]
        private static void Prefix(ref ExitStatus __1, ref string __2)
        {
            try
            {
                CuDying dying = CasualtiesUnescapedPlugin.Vitals?.Dying;
                if (dying == null || !dying.IsDying || __1 == ExitStatus.Killed || __1 == ExitStatus.Left)
                {
                    return;
                }

                __1 = ExitStatus.Killed;
                __2 = null;
                dying.OnRaidEnding();
            }
            catch (Exception exception)
            {
                CasualtiesUnescapedPlugin.LogSource?.LogError($"Casualties Unescaped: could not turn a raid end into a death: {exception}");
            }
        }
    }

    /// <summary>
    /// Bleeding takes blood instead of health
    /// </summary>
    [HarmonyPatch(typeof(ActiveHealthController.Bleeding), nameof(ActiveHealthController.Bleeding.BleedHealth))]
    internal static class BleedDamagePatch
    {
        private static bool _logged;

        private static bool Prefix(ActiveHealthController.Bleeding __instance, out float __state)
        {
            __state = -1f;
            try
            {
                CuVitalsSystem system = CasualtiesUnescapedPlugin.Vitals;
                if (system == null || !system.SimulatesBlood || !system.IsLocal(__instance.HealthController))
                {
                    return true;
                }

                float share = CasualtiesUnescapedPlugin.Settings.BleedingDamage.Value;
                if (share <= 0f)
                {
                    return false;
                }

                if (share < 1f)
                {
                    __state = __instance._curHealthDamage;
                    __instance._curHealthDamage = __state * share;
                }
            }
            catch (Exception exception)
            {
                LogOnce(exception);
            }

            return true;
        }

        private static void Postfix(ActiveHealthController.Bleeding __instance, float __state)
        {
            if (__state < 0f)
            {
                return;
            }

            try
            {
                __instance._curHealthDamage = __state;
            }
            catch (Exception exception)
            {
                LogOnce(exception);
            }
        }

        private static void LogOnce(Exception exception)
        {
            if (_logged)
            {
                return;
            }

            _logged = true;
            CasualtiesUnescapedPlugin.LogSource?.LogError($"Casualties Unescaped: scaling bleeding damage failed: {exception}");
        }
    }
}
