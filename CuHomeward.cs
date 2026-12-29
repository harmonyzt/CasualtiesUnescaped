using System;
using BepInEx.Logging;
using Comfort.Common;
using CommonAssets.Scripts.Game;
using EFT;
using EFT.Interactive;
using EFT.InventoryLogic;
using UnityEngine;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// Almost home: an extract that you can really use is close. Not in C:U. The lift in mood comes once per raid, the
    /// moodle whenever you are near.
    /// </summary>
    internal sealed class CuHomeward
    {
        // Two distances, so that walking along the edge does not flicker.
        private const float NearMetres = 40f;
        private const float FarMetres = 55f;
        private const float LeastSeconds = 6f;
        private const float CheckInterval = 1f;

        private const float MoodGain = 8f;

        private readonly ManualLogSource _log;
        private readonly CuVitals _vitals;
        private readonly System.Collections.Generic.HashSet<IntPtr> _startedAt = new System.Collections.Generic.HashSet<IntPtr>();
        private bool _primed;
        private bool _lifted;
        private bool _failed;
        private float _next;
        private float _since;

        /// <summary>Close to an extract that is open to you.</summary>
        internal bool Near { get; private set; }

        internal CuHomeward(ManualLogSource log, CuVitals vitals)
        {
            _log = log;
            _vitals = vitals;
        }

        internal void Reset()
        {
            _startedAt.Clear();
            _primed = false;
            _lifted = false;
            _next = 0f;
            _since = 0f;
            Near = false;
        }

        internal void Tick(Player player, bool enabled)
        {
            if (!enabled || _failed)
            {
                Near = false;
                return;
            }

            if (Time.time < _next)
            {
                return;
            }

            _next = Time.time + CheckInterval;
            try
            {
                Check(player);
            }
            catch (Exception exception)
            {
                _failed = true;
                Near = false;
                _log.LogError($"Casualties Unescaped: looking for extracts failed, no Almost home from now on: {exception}");
            }
        }

        private void Check(Player player)
        {
            GameWorld world = Singleton<GameWorld>.Instance;
            ExfiltrationController exits = world == null ? null : world.ExfiltrationController;
            if (exits == null)
            {
                Near = false;
                return;
            }

            ExfiltrationPoint found = null;
            float distance = float.MaxValue;
            Look(exits.ExfiltrationPoints, player, ref found, ref distance);
            Look(exits.ScavExfiltrationPoints, player, ref found, ref distance);
            Look(exits.SecretExfiltrationPoints, player, ref found, ref distance);
            _primed = true;

            bool near = found != null;
            if (near == Near || Time.time - _since < LeastSeconds)
            {
                return;
            }

            Near = near;
            _since = Time.time;
            if (!near)
            {
                return;
            }

            if (!_lifted && !_vitals.Hollow)
            {
                _lifted = true;
                _vitals.Happiness = Mathf.Clamp(_vitals.Happiness + MoodGain, -100f, 100f);
            }
        }

        private void Look<T>(Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<T> points, Player player, ref ExfiltrationPoint found, ref float distance)
            where T : ExfiltrationPoint
        {
            for (int i = 0; points != null && i < points.Length; i++)
            {
                ExfiltrationPoint point = points[i];
                if (point == null)
                {
                    continue;
                }

                float away = Vector3.Distance(player.Position, point.transform.position);
                if (!_primed && away <= FarMetres)
                {
                    // Where the raid begins is no way home until you have been somewhere else.
                    _startedAt.Add(point.Pointer);
                }

                if (away > FarMetres)
                {
                    _startedAt.Remove(point.Pointer);
                    continue;
                }

                if (away < distance && away <= (Near ? FarMetres : NearMetres) && !_startedAt.Contains(point.Pointer) && IsOpen(point, player))
                {
                    found = point;
                    distance = away;
                }
            }
        }

        /// <summary>Yours, switched on, and you have what it asks for.</summary>
        private static bool IsOpen(ExfiltrationPoint point, Player player)
        {
            switch (point.Status)
            {
                case EExfiltrationStatus.RegularMode:
                case EExfiltrationStatus.Countdown:
                case EExfiltrationStatus.AwaitsManualActivation:
                case EExfiltrationStatus.UncompleteRequirements:
                    break;
                default:
                    return false;
            }

            if (!point.InfiltrationMatch(player))
            {
                return false;
            }

            var requirements = point.Requirements;
            for (int i = 0; requirements != null && i < requirements.Length; i++)
            {
                ExfiltrationRequirement requirement = requirements[i];
                if (requirement != null && !requirement.Met(player, point) && !CanPay(requirement, point, player))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>A paid ride is only "met" after paying. Carrying the price is enough here.</summary>
        private static bool CanPay(ExfiltrationRequirement requirement, ExfiltrationPoint point, Player player)
        {
            if (requirement.Requirement != ERequirementState.TransferItem && requirement.Requirement != ERequirementState.SecretTransferItem)
            {
                return false;
            }

            int price = requirement.Requirement == ERequirementState.TransferItem
                ? point.ResolveTransferPaymentCount(player.Cast<IPlayer>(), requirement.Count)
                : requirement.Count;
            var items = new Il2CppSystem.Collections.Generic.List<Item>();
            player.Inventory.GetPlayerItemsNonAlloc(items, EPlayerItems.Equipment);
            int carried = 0;
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i] != null && items[i].StringTemplateId == requirement.Id)
                {
                    carried += items[i].StackObjectsCount;
                }
            }

            return carried > 0 && carried >= price;
        }
    }
}
