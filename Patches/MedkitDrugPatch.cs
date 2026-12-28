using System;
using System.Collections.Generic;
using EFT;
using HarmonyLib;
using UnityEngine;

namespace CasualtiesUnescaped.Patches
{
    /// <summary>
    /// Some medkits show you injecting something or swallowing pills, picked at random with plain bandaging.
    /// </summary>
    [HarmonyPatch(typeof(BaseSoundPlayer), nameof(BaseSoundPlayer.SoundEventHandler))]
    internal static class MedkitDrugPatch
    {
        // The AFAK is left out on purpose: its animation sends "Inject" too, but it only shows a bandage.
        private static readonly HashSet<string> Kits = new HashSet<string>
        {
            "5755356824597772cb798962", // AI-2
            "590c678286f77426c9660122", // IFAK
            "5e99711486f7744bfc4af328", // Sanitar's first aid kit, which looks like the IFAK
            "590c661e86f7741e566b646a", // Car first aid kit
            "590c657e86f77412b013051d", // Grizzly
            "544fb45d4bdc2dee738b4568" // Salewa
        };

        /// <summary>The same moment reported twice is one injection.</summary>
        private const float SameSeconds = 0.25f;

        private static float _last = -1f;
        private static bool _logged;
        private static bool _failed;

        private static void Postfix(BaseSoundPlayer __instance, string __0)
        {
            if (_failed)
            {
                return;
            }

            // "Syrenge" is how the car kit spells it.
            bool pill = __0 == "BlisterUse";
            if (!pill && __0 != "Inject" && __0 != "SyringeUse" && __0 != "SyrengeUse")
            {
                return;
            }

            try
            {
                CuVitalsSystem vitals = CasualtiesUnescapedPlugin.Vitals;
                if (vitals == null || !vitals.IsTracking || __instance == null)
                {
                    return;
                }

                Player.MedsController hands = vitals.LocalPlayer.HandsController?.TryCast<Player.MedsController>();
                GameObject held = hands == null ? null : hands.ControllerGameObject;
                if (held == null || !__instance.transform.IsChildOf(held.transform))
                {
                    return;
                }

                string kit = hands.Item?.StringTemplateId;
                if (kit == null || !Kits.Contains(kit) || Mathf.Abs(Time.time - _last) < SameSeconds)
                {
                    return;
                }

                _last = Time.time;
                vitals.OnMedkitDrug(pill);
                if (!_logged)
                {
                    _logged = true;
                    CasualtiesUnescapedPlugin.LogSource?.LogInfo(
                        $"Casualties Unescaped: first {(pill ? "pill" : "injection")} from a medkit counted ({kit}).");
                }
            }
            catch (Exception exception)
            {
                _failed = true;
                CasualtiesUnescapedPlugin.LogSource?.LogError(
                    $"Casualties Unescaped: following medkit animations failed, they contain no painkillers now: {exception}");
            }
        }
    }
}
