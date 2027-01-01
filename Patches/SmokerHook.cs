using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Unity.IL2CPP;
using EFT.HealthSystem;
using EFT.InventoryLogic;
using EFTEffectManager;
using HarmonyLib;
using UnityEngine;

namespace CasualtiesUnescaped.Patches
{
    /// <summary>
    /// The Smoker mod, when it is installed.
    /// </summary>
    internal static class SmokerHook
    {
        internal const string Guid = "com.mybutthasarash.smoker";

        private const float LookInterval = 0.25f;

        private static Func<HashSet<string>> _packs;
        private static Func<string, object> _cigar;
        private static bool _ready;

        private static float _realUntil;
        private static float _nextLook;
        private static bool _numbed;
        private static bool _onlyCigarette;

        /// <summary>Smoker is here, hooked, and wanted.</summary>
        internal static bool Active => _ready && CasualtiesUnescapedPlugin.Settings?.SmokerSupport.Value == true && CasualtiesUnescapedPlugin.Settings.Enabled.Value;

        internal static void Install(Harmony harmony)
        {
            try
            {
                if (!IL2CPPChainloader.Instance.Plugins.TryGetValue(Guid, out BepInEx.PluginInfo plugin))
                {
                    return;
                }

                Assembly assembly = plugin.Instance?.GetType().Assembly ?? throw new InvalidOperationException("it did not start");
                Type backend = assembly.GetType("Smoker.Client.Backend", true);
                _packs = AccessTools.PropertyGetter(backend, "PackIds").CreateDelegate<Func<HashSet<string>>>();
                _cigar = AccessTools.Method(assembly.GetType("Smoker.Client.CigarSmoke", true), "Wanted", new[] { typeof(string) }).CreateDelegate<Func<string, object>>();

                // Runs once for everything that was really lit, weapon up or down.
                MethodInfo smoked = AccessTools.Method(assembly.GetType("Smoker.Client.EnergyDrain", true), "Smoked");
                MethodInfo give = AccessTools.Method(assembly.GetType("Smoker.Client.LightEffects", true), "Give");
                if (smoked == null || give == null)
                {
                    throw new MissingMethodException("its light-up was not found");
                }

                // The one that starts everything comes last, so that half of it never runs alone.
                harmony.Patch(give, prefix: new HarmonyMethod(typeof(SmokerHook), nameof(BeforeGive)));
                harmony.Patch(AccessTools.Method(typeof(ActiveHealthController.Existence), nameof(ActiveHealthController.Existence.GetEnergyDamage)),
                    postfix: new HarmonyMethod(typeof(SmokerHook), nameof(AfterEnergyDamage)));
                harmony.Patch(smoked, postfix: new HarmonyMethod(typeof(SmokerHook), nameof(AfterSmoked)));
                _ready = true;
                CasualtiesUnescapedPlugin.LogSource?.LogInfo("Casualties Unescaped: Smoker detected, cigarettes have effects.");
            }
            catch (Exception exception)
            {
                CasualtiesUnescapedPlugin.LogSource?.LogWarning(
                    $"Casualties Unescaped: Smoker is installed but could not be hooked, cigarettes keep only its own effects: {exception}");
            }
        }

        internal static void Reset()
        {
            _realUntil = _nextLook = 0f;
            _numbed = _onlyCigarette = false;
        }

        internal static bool IsPack(Item item)
        {
            if (!Active || item == null)
            {
                return false;
            }

            try
            {
                return IsPack(item.StringTemplateId);
            }
            catch (Exception exception)
            {
                Fail(exception);
                return false;
            }
        }

        private static bool IsPack(string template)
        {
            return template != null && _packs()?.Contains(template) == true;
        }

        /// <summary>
        /// Tarkov's painkiller, but not one that came from a cigarette: Smoker gives every one minutes of it.
        /// </summary>
        /// <param name="onlyCigarette">There is one, and it is only a cigarette's.</param>
        internal static bool HasRealPainkiller(IHealthController health, out bool onlyCigarette)
        {
            if (!Active)
            {
                onlyCigarette = false;
                return EffectsManager.HasPainKiller(health);
            }

            if (Time.time >= _nextLook)
            {
                _nextLook = Time.time + LookInterval;
                _numbed = EffectsManager.HasPainKiller(health);
                _onlyCigarette = _numbed && Time.time >= _realUntil && OnlyCigarettes(health);
            }

            onlyCigarette = _onlyCigarette;
            return _numbed && !_onlyCigarette;
        }

        private static bool OnlyCigarettes(IHealthController health)
        {
            bool found = false;
            try
            {
                foreach (IHealthEffect effect in health.GetAllEffects())
                {
                    var killer = effect?.TryCast<ActiveHealthController.PainKiller>();
                    if (killer == null || !killer.Existing)
                    {
                        continue;
                    }

                    if (!IsPack(killer.ItemTemplateId))
                    {
                        return false;
                    }

                    found = true;
                }
            }
            catch (Exception exception)
            {
                Fail(exception);
                return false;
            }

            return found;
        }

        /// <summary>
        /// A real painkiller taken on top of a cigarette may only make the cigarette's last longer, and keep its name.
        /// </summary>
        internal static void OnUsed(ActiveHealthController.MedEffect use, Item item)
        {
            if (!Active || use._wasInterrupted || IsPack(item))
            {
                return;
            }

            var effects = use._healthEffects?.DamageEffects;
            if (effects != null && effects.TryGetValue(EDamageEffectType.Pain, out var pain) && pain != null)
            {
                _realUntil = Mathf.Max(_realUntil, Time.time + pain.Delay + pain.Duration);
                _nextLook = 0f;
            }
        }

        private static void AfterSmoked(Item pack, ActiveHealthController health)
        {
            try
            {
                CuVitalsSystem vitals = CasualtiesUnescapedPlugin.Vitals;
                if (Active && pack != null && vitals != null && vitals.IsLocal(health))
                {
                    _nextLook = 0f;
                    vitals.OnSmoked(_cigar(pack.StringTemplateId) != null);
                }
            }
            catch (Exception exception)
            {
                Fail(exception);
            }
        }

        /// <summary>With the weapon down Smoker hands out the energy itself. A cigarette holds hunger back, it does not feed you.</summary>
        private static void BeforeGive(ActiveHealthController.MedEffect med)
        {
            try
            {
                if (med != null && med._energyPoints > 0f && IsPack(med.MedItem))
                {
                    med._energyPoints = 0f;
                }
            }
            catch (Exception exception)
            {
                Fail(exception);
            }
        }

        private static void AfterEnergyDamage(ActiveHealthController.Existence __instance, ref float __result)
        {
            if (!Active)
            {
                return;
            }

            try
            {
                CuVitalsSystem vitals = CasualtiesUnescapedPlugin.Vitals;
                float factor = vitals == null ? 1f : vitals.Vitals.Smoking.HungerFactor;
                if (factor < 1f && vitals.IsLocal(__instance.HealthController))
                {
                    __result *= factor;
                }
            }
            catch (Exception exception)
            {
                Fail(exception);
            }
        }

        private static void Fail(Exception exception)
        {
            _ready = false;
            CasualtiesUnescapedPlugin.LogSource?.LogError($"Casualties Unescaped: following Smoker failed, turned off: {exception}");
        }
    }
}
