using System;
using System.Linq;
using System.Reflection;
using Comfort.Common;
using EFT;
using EFT.Interactive;
using HarmonyLib;
using UnityEngine;

namespace CasualtiesUnescaped.Patches
{
    [HarmonyPatch]
    internal static class GlassStayPatch
    {
        private static bool _failed;

        private static MethodBase TargetMethod()
        {
            return typeof(BrokenWindowPieceCollider).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                .First(method => method.Name.EndsWith("OnTriggerStayCustom", StringComparison.Ordinal));
        }

        private static void Prefix(BrokenWindowPieceCollider __instance, Collider __1, ref bool __state)
        {
            __state = false;
            if (_failed || CasualtiesUnescapedPlugin.Vitals?.IsTracking != true)
            {
                return;
            }

            try
            {
                __state = IsStuck(__instance, __1);
            }
            catch (Exception exception)
            {
                Fail(exception);
            }
        }

        /// <param name="__instance">The piece.</param>
        /// <param name="__0">Whose body it was looking at.</param>
        /// <param name="__1">The box of the piece.</param>
        /// <param name="__state">It was still stuck before.</param>
        private static void Postfix(BrokenWindowPieceCollider __instance, Collider __0, Collider __1, bool __state)
        {
            if (!__state || _failed)
            {
                return;
            }

            try
            {
                CuVitalsSystem vitals = CasualtiesUnescapedPlugin.Vitals;
                if (IsStuck(__instance, __1) || __0 == null || vitals == null || !LocalBody.Owns(vitals, __0))
                {
                    return;
                }

                // Bounds are empty once the box is off.
                BoxCollider box = __instance.Collider;
                Vector3 place = box != null ? box.transform.TransformPoint(box.center) : __instance.transform.position;
                vitals.OnWindowGlass(__instance.GetComponentInParent<WindowBreaker>(), place);
            }
            catch (Exception exception)
            {
                Fail(exception);
            }
        }

        /// <summary>Both are the same box as far as the game's code shows; either one going off counts.</summary>
        private static bool IsStuck(BrokenWindowPieceCollider piece, Collider trigger)
        {
            BoxCollider box = piece.Collider;
            return (box == null || box.enabled) && (trigger == null || trigger.enabled) && (box != null || trigger != null);
        }

        private static void Fail(Exception exception)
        {
            _failed = true;
            CasualtiesUnescapedPlugin.LogSource?.LogError($"Casualties Unescaped: broken window handling failed: {exception}");
        }
    }

    internal static class LocalBody
    {
        internal static bool Owns(CuVitalsSystem vitals, Collider body)
        {
            if (!vitals.IsTracking)
            {
                return false;
            }

            GameWorld world = Singleton<GameWorld>.Instance;
            return (world != null && vitals.IsLocal(world.GetPlayerByCollider(body))) || body.transform.IsChildOf(vitals.LocalPlayer.Transform.Original);
        }
    }
}
