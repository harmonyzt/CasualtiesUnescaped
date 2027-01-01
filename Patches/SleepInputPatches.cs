using System;
using System.Collections.Generic;
using EFT;
using EFT.InputSystem;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace CasualtiesUnescaped.Patches
{
    /// <summary>
    /// Shared by the patches below. Every failure means normal input
    /// </summary>
    internal static class SleepInput
    {
        private static readonly HashSet<ECommand> Allowed = BuildAllowed();
        private static bool _logged;

        internal static bool Blocked(GamePlayerOwner owner)
        {
            try
            {
                CuVitalsSystem system = CasualtiesUnescapedPlugin.Vitals;
                return system != null && system.BlocksInput && owner != null && system.IsLocal(owner.Player);
            }
            catch (Exception exception)
            {
                LogOnce(exception);
                return false;
            }
        }

        /// <summary>True while vomiting builds up: the view is dragged down.</summary>
        internal static bool ViewDragged(GamePlayerOwner owner)
        {
            try
            {
                CuVitalsSystem system = CasualtiesUnescapedPlugin.Vitals;
                return system != null && system.DragsView && owner != null && system.IsLocal(owner.Player);
            }
            catch (Exception exception)
            {
                LogOnce(exception);
                return false;
            }
        }

        /// <summary>The brain damage fits, or null when this is not the local player.</summary>
        internal static CuBrainFits Fits(GamePlayerOwner owner)
        {
            try
            {
                CuVitalsSystem system = CasualtiesUnescapedPlugin.Vitals;
                return system != null && owner != null && system.IsTracking && system.IsLocal(owner.Player) ? system.Fits : null;
            }
            catch (Exception exception)
            {
                LogOnce(exception);
                return null;
            }
        }

        /// <summary>A broken spine carries you, barely, but it does not run, jump or climb.</summary>
        internal static bool TooBroken(GamePlayerOwner owner, ECommand command)
        {
            if (command != ECommand.Jump && command != ECommand.ToggleSprinting && command != ECommand.PressSprinting && command != ECommand.Vaulting)
            {
                return false;
            }

            try
            {
                CuVitalsSystem system = CasualtiesUnescapedPlugin.Vitals;
                return system != null && system.SpineBroken && owner != null && system.IsLocal(owner.Player);
            }
            catch (Exception exception)
            {
                LogOnce(exception);
                return false;
            }
        }

        /// <summary>True while the mouse belongs to a minigame.</summary>
        internal static bool HandsBusy(GamePlayerOwner owner)
        {
            try
            {
                CuVitalsSystem system = CasualtiesUnescapedPlugin.Vitals;
                return system != null && (system.Surgery.Open || system.Splinting.Open) && owner != null && system.IsLocal(owner.Player);
            }
            catch (Exception exception)
            {
                LogOnce(exception);
                return false;
            }
        }

        /// <summary>The mouse buttons belong to the minigame. In Tarkov they could end the treatment.</summary>
        internal static bool TakenByHands(GamePlayerOwner owner, ECommand command)
        {
            try
            {
                CuVitalsSystem system = CasualtiesUnescapedPlugin.Vitals;
                return system != null && (system.Surgery.Blocks(command) || system.Splinting.Blocks(command)) && owner != null && system.IsLocal(owner.Player);
            }
            catch (Exception exception)
            {
                LogOnce(exception);
                return false;
            }
        }

        /// <summary>A low mood holds this key back. Ask last, because asking is what makes you refuse.</summary>
        internal static bool Unwilling(GamePlayerOwner owner, ECommand command)
        {
            try
            {
                CuVitalsSystem system = CasualtiesUnescapedPlugin.Vitals;
                return system != null && owner != null && system.IsTracking && system.IsLocal(owner.Player) && system.Unwilling.HoldsBack(owner.Player, command);
            }
            catch (Exception exception)
            {
                LogOnce(exception);
                return false;
            }
        }

        internal static bool IsAllowed(ECommand command)
        {
            return Allowed.Contains(command);
        }

        internal static void LogOnce(Exception exception)
        {
            if (_logged)
            {
                return;
            }

            _logged = true;
            CasualtiesUnescapedPlugin.LogSource?.LogError($"Casualties Unescaped: sleep input check failed: {exception}");
        }

        /// <summary>
        /// Escape, plus every "key released" command. Without those, a trigger or sprint key held while
        /// passing out would still count as held afterwards.
        /// </summary>
        private static HashSet<ECommand> BuildAllowed()
        {
            var allowed = new HashSet<ECommand>
            {
                ECommand.Escape
            };
            foreach (ECommand command in Enum.GetValues(typeof(ECommand)))
            {
                string name = command.ToString();
                if (name.StartsWith("End", StringComparison.Ordinal) || name.StartsWith("Stop", StringComparison.Ordinal) || name.EndsWith("End", StringComparison.Ordinal))
                {
                    allowed.Add(command);
                }
            }

            return allowed;
        }
    }

    /// <summary>The raid's own EftGamePlayerOwner only forwards to this method.</summary>
    [HarmonyPatch(typeof(GamePlayerOwner), nameof(GamePlayerOwner.TranslateCommand))]
    internal static class SleepCommandPatch
    {
        private static bool Prefix(GamePlayerOwner __instance, ECommand __0, ref InputNode.ETranslateResult __result)
        {
            bool frozen = (__0 == ECommand.Jump || __0 == ECommand.ToggleSprinting) && SleepInput.Fits(__instance)?.Frozen == true;
            bool sick = CuVomitView.Blocks(__0) && SleepInput.ViewDragged(__instance);
            bool weak = __0 == ECommand.ToggleAlternativeShooting && SleepInput.Fits(__instance)?.ArmsWeak == true;
            if (!frozen && !sick && !weak && !SleepInput.TakenByHands(__instance, __0) && !SleepInput.TooBroken(__instance, __0)
                && (!SleepInput.Blocked(__instance) || SleepInput.IsAllowed(__0)) && !SleepInput.Unwilling(__instance, __0))
            {
                return true;
            }

            __result = InputNode.ETranslateResult.BlockAll;
            return false;
        }
    }

    [HarmonyPatch(typeof(GamePlayerOwner), nameof(GamePlayerOwner.TranslateAxes))]
    internal static class SleepAxesPatch
    {
        /// <summary>Zeroes the axes instead of skipping the call, so the player also stops moving.</summary>
        private static void Prefix(GamePlayerOwner __instance, ref Il2CppStructArray<float> __0)
        {
            if (!SleepInput.Blocked(__instance))
            {
                ApplyFit(SleepInput.Fits(__instance), __0);
                HoldLegs(__instance, __0);
                if (SleepInput.HandsBusy(__instance))
                {
                    SlowLook(__0, 0f);
                }
                else if (SleepInput.ViewDragged(__instance))
                {
                    SlowLook(__0, CuVomitView.MouseShare);
                }

                return;
            }

            try
            {
                if (__0 == null)
                {
                    return;
                }

                for (int i = 0; i < __0.Length; i++)
                {
                    __0[i] = 0f;
                }
            }
            catch (Exception exception)
            {
                SleepInput.LogOnce(exception);
            }
        }

        /// <summary>
        /// The game's EAxis order: 2 and 3 turn the player, 4 and 5 are the free look. An inverted mouse only
        /// flips the sign further on. The game fills the array anew for every frame.
        /// </summary>
        private static void SlowLook(Il2CppStructArray<float> axes, float share)
        {
            try
            {
                for (int i = (int)EAxis.TurnX; axes != null && i <= (int)EAxis.LookY && i < axes.Length; i++)
                {
                    axes[i] *= share;
                }
            }
            catch (Exception exception)
            {
                SleepInput.LogOnce(exception);
            }
        }

        /// <summary>A low mood: the first step takes a moment.</summary>
        private static void HoldLegs(GamePlayerOwner owner, Il2CppStructArray<float> axes)
        {
            try
            {
                CuVitalsSystem system = CasualtiesUnescapedPlugin.Vitals;
                if (axes == null || axes.Length < 2 || system == null || owner == null || !system.IsTracking || !system.IsLocal(owner.Player))
                {
                    return;
                }

                bool wanted = axes[0] != 0f || axes[1] != 0f;
                if (system.Unwilling.HoldsLegs(wanted))
                {
                    axes[0] = 0f;
                    axes[1] = 0f;
                }
            }
            catch (Exception exception)
            {
                SleepInput.LogOnce(exception);
            }
        }

        /// <summary>
        /// Axes 0 and 1 are walking. C:U reverses both of them and leaves aiming alone. The game fills the
        /// array anew for every frame, so nothing has to be put back.
        /// </summary>
        private static void ApplyFit(CuBrainFits fits, Il2CppStructArray<float> axes)
        {
            try
            {
                if (fits == null || axes == null || axes.Length < 2 || (!fits.Frozen && !fits.Mirrored))
                {
                    return;
                }

                float factor = fits.Frozen ? 0f : -1f;
                axes[0] *= factor;
                axes[1] *= factor;
            }
            catch (Exception exception)
            {
                SleepInput.LogOnce(exception);
            }
        }
    }

    /// <summary>
    /// Dying while limp: the body is handed back before the game's own death code runs, so that code
    /// gets a normal player. LocalPlayer.OnDead works before it calls the base method, so both are patched.
    /// </summary>
    [HarmonyPatch(typeof(LocalPlayer), nameof(LocalPlayer.OnDead))]
    internal static class SleepLocalDeathPatch
    {
        private static void Prefix(LocalPlayer __instance)
        {
            SleepDeathPatch.Release(__instance);
        }
    }

    [HarmonyPatch(typeof(Player), nameof(Player.OnDead))]
    internal static class SleepDeathPatch
    {
        private static bool _killFailed;

        private static void Prefix(Player __instance)
        {
            Release(__instance);
            NoteKill(__instance);
        }

        private static void NoteKill(Player victim)
        {
            if (_killFailed)
            {
                return;
            }

            try
            {
                CasualtiesUnescapedPlugin.Vitals?.OnSomeoneDying(victim);
            }
            catch (Exception exception)
            {
                _killFailed = true;
                CasualtiesUnescapedPlugin.LogSource?.LogError($"Casualties Unescaped: reading a kill failed: {exception}");
            }
        }

        internal static void Release(Player player)
        {
            try
            {
                CasualtiesUnescapedPlugin.Vitals?.OnPlayerDying(player);
            }
            catch (Exception exception)
            {
                CasualtiesUnescapedPlugin.LogSource?.LogError($"Casualties Unescaped: could not release the limp body before death: {exception}");
            }
        }
    }
}
