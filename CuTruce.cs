using System;
using System.Collections.Generic;
using CasualtiesUnescaped.Coop;
using EFT;
using UnityEngine;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// Bots leave a player alone while they are dying, during a last stand and for a few seconds after it.
    /// <para>
    /// The game decides again and again who is whose enemy, for each group of bots. While someone is to be left alone,
    /// that decision waits and they are moved to the neutral ones, the way the game does it itself. When the decision
    /// runs again it makes them an enemy again, so there is nothing to put back.
    /// </para>
    /// </summary>
    internal static class CuTruce
    {
        // Longer than dying, a last stand and the longest setting together. For a player whose game never says that it is over.
        private const float RemoteLimit = 125f;

        private static readonly Dictionary<int, float> Remote = new Dictionary<int, float>();
        private static readonly List<Player> Spared = new List<Player>();
        private static int _frame = -1;
        private static bool _failed;

        /// <summary>Host only: another player is dying or in a last stand, or bots may see them again.</summary>
        internal static void SetRemote(int id, bool spared)
        {
            if (spared)
            {
                Remote[id] = Time.unscaledTime + RemoteLimit;
            }
            else
            {
                Remote.Remove(id);
            }
        }

        internal static void ClearRemote()
        {
            Remote.Clear();
        }

        /// <summary>Called for every group of bots before it decides on its enemies. False: do not decide now.</summary>
        internal static bool AllowDecision(BotGroupHostility group)
        {
            if (_failed)
            {
                return true;
            }

            try
            {
                FindSpared();
                foreach (Player player in Spared)
                {
                    Spare(group, player);
                }

                return Spared.Count == 0;
            }
            catch (Exception exception)
            {
                _failed = true;
                CasualtiesUnescapedPlugin.LogSource?.LogError(
                    $"Casualties Unescaped: bots could not be told to ignore a dying player, they will not from now on: {exception}");
                return true;
            }
        }

        private static void FindSpared()
        {
            if (_frame == Time.frameCount)
            {
                return;
            }

            _frame = Time.frameCount;
            Spared.Clear();
            CuVitalsSystem vitals = CasualtiesUnescapedPlugin.Vitals;
            if (vitals != null && vitals.Dying.BotsIgnore)
            {
                Add(vitals.LocalPlayer);
            }

            foreach (KeyValuePair<int, float> other in Remote)
            {
                if (Time.unscaledTime < other.Value)
                {
                    Add(CuCoop.FindPlayer(other.Key));
                }
            }
        }

        /// <summary>The dead are left to the game, which has to notice them.</summary>
        private static void Add(Player player)
        {
            if (player != null && player.HealthController != null && player.HealthController.IsAlive)
            {
                Spared.Add(player);
            }
        }

        private static void Spare(BotGroupHostility group, Player player)
        {
            if (group.Enemies?.ContainsKey(player) != true && group.Warns?.ContainsKey(player) != true)
            {
                return;
            }

            var neutral = new HostilityEvaluationResult(BotHostilityStatus.Neutral, "CasualtiesUnescaped last stand");
            if (group.UpdatePlayerHostilityCollection(player, neutral))
            {
                group.OwnedGroupCalcActionNextFrame();
            }
        }
    }
}
