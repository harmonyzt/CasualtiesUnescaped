using System;
using System.Collections.Generic;
using EFT.HealthSystem;
using EFT.InventoryLogic;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes;

namespace CasualtiesUnescaped.Patches
{
    /// <summary>
    /// Counts what the local player eats and drinks.
    /// </summary>
    internal static class FoodHook
    {
        private sealed class Meal
        {
            internal float Time;
            internal float Energy;
            internal float Hydration;
            internal float Share;

            // What the game really put into its bars.
            internal float AppliedEnergy;
            internal float AppliedHydration;
        }

        private static readonly Dictionary<IntPtr, Meal> Meals = new Dictionary<IntPtr, Meal>();
        private static bool _ending;
        private static bool _takenBack;

        /// <summary>False when the hooks are missing or failed. The vitals then watch the game's own bars.</summary>
        internal static bool Working { get; private set; }

        internal static void Start(bool installed)
        {
            Meals.Clear();
            Working = installed;
        }

        internal static void ForgetMeals()
        {
            Meals.Clear();
        }

        /// <summary>
        /// The effect's points are the whole use, and it lasts exactly StateTime, so the time spent
        /// is the share consumed. It ends at exactly 1, however long the frames are.
        /// </summary>
        internal static void Progress(ActiveHealthController.MedEffect effect)
        {
            if (!Working)
            {
                return;
            }

            try
            {
                CuVitalsSystem vitals = CasualtiesUnescapedPlugin.Vitals;
                if (vitals == null || !vitals.IsLocal(effect.HealthController))
                {
                    return;
                }

                float energyPoints = effect._energyPoints;
                float hydrationPoints = effect._hydrationPoints;
                energyPoints = Blocked(effect, true) ? 0f : energyPoints;
                hydrationPoints = Blocked(effect, false) ? 0f : hydrationPoints;
                float duration = effect.StateTime;
                if ((energyPoints == 0f && hydrationPoints == 0f) || !(duration > 0f) || float.IsInfinity(duration))
                {
                    return;
                }

                float time = effect.StateCurrentTime;
                float share = Math.Min(1f, time / duration);
                if (!Meals.TryGetValue(effect.Pointer, out Meal meal) || time < meal.Time)
                {
                    meal = new Meal();
                    Meals[effect.Pointer] = meal;
                }

                float energy = energyPoints * share - meal.Energy;
                float hydration = hydrationPoints * share - meal.Hydration;
                meal.Time = time;
                meal.Share = share;
                meal.Energy += energy;
                meal.Hydration += hydration;
                vitals.OnNourished(energy);
            }
            catch (Exception exception)
            {
                Fail(exception);
            }
        }

        /// <summary>Drinks are only drinks and food is only food: the good half of the other one is left out, never the cost.</summary>
        private static bool Blocked(ActiveHealthController.MedEffect effect, bool energy)
        {
            if (energy && effect._energyPoints > 0f && SmokerHook.IsPack(effect.MedItem))
            {
                return true;
            }

            if (!CasualtiesUnescapedPlugin.Settings.PlainFoodAndDrink.Value)
            {
                return false;
            }

            Item item = effect.MedItem;
            return energy
                ? effect._energyPoints > 0f && item?.TryCast<Drink>() != null
                : effect._hydrationPoints > 0f && item?.TryCast<Food>() != null;
        }

        /// <summary>What a change of the local player's bars should be. Giving back a cancelled item is left out too.</summary>
        internal static float Allowed(ActiveHealthController health, float value, IHealthEffect effect, bool energy)
        {
            try
            {
                if (value == 0f || !(effect is Il2CppObjectBase native) || CasualtiesUnescapedPlugin.Vitals?.IsLocal(health) != true
                    || !CasualtiesUnescapedPlugin.Settings.Enabled.Value)
                {
                    return value;
                }

                var use = native.TryCast<ActiveHealthController.MedEffect>();
                return use != null && Blocked(use, energy) ? 0f : value;
            }
            catch (Exception exception)
            {
                if (!_allowedFailed)
                {
                    _allowedFailed = true;
                    CasualtiesUnescapedPlugin.LogSource?.LogError(
                        $"Casualties Unescaped: telling food from drink failed, Tarkov's own numbers stay: {exception}");
                }

                return value;
            }
        }

        private static bool _allowedFailed;

        internal static void BeginEnd()
        {
            _ending = true;
            _takenBack = false;
        }

        /// <summary>Returns the share that was consumed, or below zero when it was not followed.</summary>
        internal static float End(ActiveHealthController.MedEffect effect)
        {
            _ending = false;
            if (!Working)
            {
                return -1f;
            }

            try
            {
                if (!Meals.Remove(effect.Pointer, out Meal meal))
                {
                    return -1f;
                }

                CuVitalsSystem vitals = CasualtiesUnescapedPlugin.Vitals;
                if (vitals == null)
                {
                    return -1f;
                }

                if (_takenBack)
                {
                    vitals.OnNourished(-meal.Energy);
                    meal.Share = 0f;
                }
                else
                {
                    vitals.OnOvereaten(meal.Energy - meal.AppliedEnergy, meal.Hydration - meal.AppliedHydration);
                }

                return meal.Share;
            }
            catch (Exception exception)
            {
                Fail(exception);
                return -1f;
            }
        }

        /// <summary>Everything that changes the game's energy or hydration passes through here.</summary>
        internal static void Changed(ActiveHealthController health, float value, IHealthEffect effect, bool energy)
        {
            try
            {
                if (value <= 0f && !_ending)
                {
                    // Tarkov's own hunger names no effect. Everything else that takes energy does.
                    if (value < 0f && effect == null)
                    {
                        CasualtiesUnescapedPlugin.Vitals?.OnDrained(health, -value, energy);
                    }

                    return;
                }

                if (effect is Il2CppObjectBase native && native.TryCast<ActiveHealthController.MedEffect>() != null)
                {
                    // Only a use cancelled right at the start calls this while it ends, to give everything back.
                    _takenBack |= _ending;
                    if (!_ending && Working && CasualtiesUnescapedPlugin.Vitals?.IsLocal(health) == true)
                    {
                        if (!Meals.TryGetValue(native.Pointer, out Meal meal))
                        {
                            meal = new Meal();
                            Meals[native.Pointer] = meal;
                        }

                        if (energy)
                        {
                            meal.AppliedEnergy += value;
                        }
                        else
                        {
                            meal.AppliedHydration += value;
                        }
                    }

                    return;
                }

                if (value > 0f)
                {
                    CasualtiesUnescapedPlugin.Vitals?.OnRestored(health, value, energy);
                }
            }
            catch (Exception exception)
            {
                CasualtiesUnescapedPlugin.LogSource?.LogError(
                    $"Casualties Unescaped: reading an energy or hydration change failed: {exception}");
            }
        }

        private static void Fail(Exception exception)
        {
            Working = false;
            Meals.Clear();
            CasualtiesUnescapedPlugin.LogSource?.LogError(
                "Casualties Unescaped: food hook failed, watching the game's own bars instead: " + exception);
        }
    }

    /// <summary>
    /// Reports used stims, painkillers and drinks. Residue runs once per use, but the state's time is
    /// already back at zero there. The game itself tells a finished use from a cancelled one by
    /// _wasInterrupted, which every cancel sets first, and only a finished stim or pill has any effect.
    /// </summary>
    internal static class ItemHook
    {
        /// <param name="effect">The use that just ended.</param>
        /// <param name="followed">Share consumed according to <see cref="FoodHook"/>, below zero if unknown.</param>
        internal static void End(ActiveHealthController.MedEffect effect, float followed)
        {
            try
            {
                CuVitalsSystem vitals = CasualtiesUnescapedPlugin.Vitals;
                Item item = effect.MedItem;
                if (vitals == null || item == null || !vitals.IsLocal(effect.HealthController))
                {
                    return;
                }

                SmokerHook.OnUsed(effect, item);
                float share = effect._wasInterrupted ? 0f : 1f;
                if (item.TryCast<FoodDrink>() != null)
                {
                    // Part of a drink counts, and one use may be planned for less than the whole item.
                    share = (share < 1f ? Math.Max(0f, followed) : 1f) * Math.Clamp(effect.Amount, 0f, 1f);
                }

                if (share > 0.01f)
                {
                    vitals.OnItemUsed(item.StringTemplateId, item.TryCast<Stimulator>() != null, share);
                    if (item.TryCast<Drink>() != null)
                    {
                        vitals.OnDrink(item.StringTemplateId, share);
                    }
                }
            }
            catch (Exception exception)
            {
                CasualtiesUnescapedPlugin.LogSource?.LogError(
                    $"Casualties Unescaped: reading a used item failed: {exception}");
            }
        }
    }

    [HarmonyPatch(typeof(ActiveHealthController.MedEffect), nameof(ActiveHealthController.MedEffect.RegularUpdate))]
    internal static class FoodProgressPatch
    {
        private static void Postfix(ActiveHealthController.MedEffect __instance)
        {
            FoodHook.Progress(__instance);
            SurgeryHook.Progress(__instance);
            SplintHook.Progress(__instance);
        }
    }

    [HarmonyPatch(typeof(ActiveHealthController.MedEffect), nameof(ActiveHealthController.MedEffect.Residue))]
    internal static class FoodEndPatch
    {
        private static void Prefix()
        {
            FoodHook.BeginEnd();
        }

        private static void Postfix(ActiveHealthController.MedEffect __instance)
        {
            SurgeryHook.End(__instance);
            SplintHook.End(__instance);
            ItemHook.End(__instance, FoodHook.End(__instance));
        }
    }

    [HarmonyPatch(typeof(ActiveHealthController), nameof(ActiveHealthController.ChangeEnergy))]
    internal static class EnergyPatch
    {
        private static void Prefix(ActiveHealthController __instance, ref float value, IHealthEffect effect)
        {
            value = FoodHook.Allowed(__instance, value, effect, true);
            FoodHook.Changed(__instance, value, effect, true);
        }
    }

    [HarmonyPatch(typeof(ActiveHealthController), nameof(ActiveHealthController.ChangeHydration))]
    internal static class HydrationPatch
    {
        private static void Prefix(ActiveHealthController __instance, ref float value, IHealthEffect effect)
        {
            value = FoodHook.Allowed(__instance, value, effect, false);
            FoodHook.Changed(__instance, value, effect, false);
        }
    }
}
