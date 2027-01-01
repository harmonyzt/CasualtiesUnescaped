using System;
using System.Collections.Generic;
using CasualtiesUnescaped.Coop;
using EFT;
using UnityEngine;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// Counts the bots that are after a player right now, for the HORRIFIED moodle.
    /// <para>
    /// The game's own enemy lists are no use for that: a group of bots hardly ever takes a player off them again. A bot
    /// only counts while the player is its current target, and its group has seen or heard them a short while ago.
    /// </para>
    /// Bots exist only where the raid is run, so with Fika the host counts for everyone.
    /// </summary>
    internal static class CuHunters
    {
        private const float Interval = 1f;
        private const float FreshSeconds = 20f;
        private const float HoldSeconds = 5f;

        // The host repeats itself, so that a lost or late message never leaves anyone horrified, or calm, for long.
        private const float RepeatSeconds = 5f;
        private const float RemoteSeconds = 12f;

        private static readonly Dictionary<string, int> Counts = new Dictionary<string, int>();
        private static readonly Dictionary<int, float> Told = new Dictionary<int, float>();

        private static float _next;
        private static float _until;
        private static bool _was;
        private static bool _failed;

        /// <summary>Enough bots are after the local player.</summary>
        internal static bool Horrified => Time.unscaledTime < _until;

        internal static void Reset()
        {
            _until = 0f;
            _was = false;
            Told.Clear();
        }

        /// <summary>From the host, about the local player.</summary>
        internal static void SetFromHost(bool horrified)
        {
            _until = horrified ? Time.unscaledTime + RemoteSeconds : 0f;
        }

        internal static void Tick(CuVitalsSystem vitals, CuConfig config)
        {
            if (_failed || Time.unscaledTime < _next)
            {
                return;
            }

            _next = Time.unscaledTime + Interval;
            try
            {
                Look(vitals?.LocalPlayer, Mathf.RoundToInt(config.HorrifiedEnemies.Value));
            }
            catch (Exception exception)
            {
                _failed = true;
                Reset();
                CasualtiesUnescapedPlugin.LogSource?.LogError($"Casualties Unescaped: counting the bots after you failed, no HORRIFIED from now on: {exception}");
            }
        }

        private static void Look(Player local, int needed)
        {
            // A guest in someone else's raid hears it from the host.
            if (CuCoop.IsGuest)
            {
                return;
            }

            GameWorld world = Comfort.Common.Singleton<GameWorld>.Instance;
            if (world == null || needed <= 0)
            {
                Reset();
                return;
            }

            var players = world.AllAlivePlayersList;
            Count(players);
            int own = local == null ? 0 : CountFor(local);
            if (own >= needed)
            {
                _until = Time.unscaledTime + HoldSeconds;
            }

            if (Horrified != _was)
            {
                _was = Horrified;
                CasualtiesUnescapedPlugin.LogSource?.LogInfo($"Casualties Unescaped: {own} bots are after you, {(_was ? "horrified" : "no longer horrified")}.");
            }

            if (CuCoop.Active)
            {
                TellOthers(players, local, needed);
            }
        }

        private static void Count(Il2CppSystem.Collections.Generic.List<Player> players)
        {
            Counts.Clear();
            for (int i = 0; i < players.Count; i++)
            {
                Player player = players[i];
                if (player == null || !player.IsAI)
                {
                    continue;
                }

                EnemyInfo target = player.AIData?.BotOwner?.Memory?.GoalEnemy;
                string id = target?.Person?.ProfileId;
                if (id == null || !(target.IsVisible || Time.time - Mathf.Max(target.TimeLastSeen, target.PersonalLastSeenTime) < FreshSeconds))
                {
                    continue;
                }

                Counts.TryGetValue(id, out int count);
                Counts[id] = count + 1;
            }
        }

        private static int CountFor(Player player)
        {
            return Counts.TryGetValue(player.ProfileId, out int count) ? count : 0;
        }

        private static void TellOthers(Il2CppSystem.Collections.Generic.List<Player> players, Player local, int needed)
        {
            for (int i = 0; i < players.Count; i++)
            {
                Player player = players[i];
                if (player == null || player.IsAI || player == local)
                {
                    continue;
                }

                int id = CuCoop.IdOf(player);
                if (id < 0)
                {
                    continue;
                }

                bool horrified = CountFor(player) >= needed;
                bool told = Told.TryGetValue(id, out float when);
                if (horrified ? told && Time.unscaledTime - when < RepeatSeconds : !told || Time.unscaledTime - when < HoldSeconds)
                {
                    continue;
                }

                if (horrified)
                {
                    Told[id] = Time.unscaledTime;
                }
                else
                {
                    Told.Remove(id);
                }

                CuCoop.Share(new CuMessage
                {
                    Kind = CuMessageKind.Horror,
                    Player = id,
                    Flag = horrified
                });
            }
        }
    }
}
