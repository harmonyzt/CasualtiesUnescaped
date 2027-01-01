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

        // For letting a cigarette fall: the one in the lips with a weapon up, and the one in the hands.
        private static FieldInfo _armed;
        private static Action<object> _dropArmed;
        private static FieldInfo _inHands;
        private static Func<object, bool> _putOut;
        private static Action<object> _letFall;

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
                FindDrop(assembly);
                CasualtiesUnescapedPlugin.LogSource?.LogInfo("Casualties Unescaped: Smoker detected, cigarettes have effects.");
            }
            catch (Exception exception)
            {
                CasualtiesUnescapedPlugin.LogSource?.LogWarning(
                    $"Casualties Unescaped: Smoker is installed but could not be hooked, cigarettes keep only its own effects: {exception}");
            }
        }

        /// <summary>Apart from the rest: without it you only keep the cigarette while unconscious.</summary>
        private static void FindDrop(Assembly assembly)
        {
            try
            {
                Type armed = assembly.GetType("Smoker.Client.ArmedSmoke", true);
                MethodInfo drop = AccessTools.Method(armed, "DropToEat", new[] { typeof(string) }) ?? throw new MissingMethodException("DropToEat");
                FieldInfo current = AccessTools.Field(armed, "Current") ?? throw new MissingFieldException("Current");
                _dropArmed = smoke => drop.Invoke(smoke, new object[] { "Casualties Unescaped: going down" });
                _armed = current;

                Type hands = assembly.GetType("Smoker.Client.SmokeEvents", true);
                MethodInfo cancel = AccessTools.Method(hands, "CancelByPlayer", Type.EmptyTypes) ?? throw new MissingMethodException("CancelByPlayer");
                FieldInfo live = AccessTools.Field(hands, "Live") ?? throw new MissingFieldException("Live");
                _putOut = smoke => (bool)cancel.Invoke(smoke, null);
                _inHands = live;

                // Without these it is thrown away as if you had put it out yourself.
                MethodInfo fall = AccessTools.Method(hands, "LetFall", new[] { typeof(bool?) });
                FieldInfo step = AccessTools.Field(hands, "_cancel");
                FieldInfo released = AccessTools.Field(hands, "_released");
                FieldInfo fell = AccessTools.Field(hands, "_fell");
                FieldInfo cigarette = AccessTools.Field(hands, "Cigarette");
                if (fall == null || step == null || released == null || fell == null || cigarette == null)
                {
                    return;
                }

                _letFall = smoke =>
                {
                    // No step: it was still in the pack, and went back into it.
                    if (Convert.ToInt32(step.GetValue(smoke)) == 0 || (bool)released.GetValue(smoke) || cigarette.GetValue(smoke) is not Transform held || held == null)
                    {
                        return;
                    }

                    fall.Invoke(smoke, new object[] { null });
                    fell.SetValue(smoke, true);
                    held.gameObject.SetActive(false);
                };
            }
            catch (Exception exception)
            {
                CasualtiesUnescapedPlugin.LogSource?.LogWarning($"Casualties Unescaped: cigarettes may not be dropped when you go down: {exception}");
            }
        }

        /// <summary>Call every frame while unconscious, falling or dying: what you smoke falls out of your mouth or hand.</summary>
        internal static void DropCigarette()
        {
            if (!Active)
            {
                return;
            }

            try
            {
                if (_armed?.GetValue(null) is UnityEngine.Object armed && armed != null)
                {
                    _dropArmed(armed);
                }

                if (_inHands?.GetValue(null) is UnityEngine.Object hands && hands != null && _putOut(hands))
                {
                    _letFall?.Invoke(hands);
                }
            }
            catch (Exception exception)
            {
                _armed = _inHands = null;
                CasualtiesUnescapedPlugin.LogSource?.LogError($"Casualties Unescaped: dropping the cigarette failed, turned off: {exception}");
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
