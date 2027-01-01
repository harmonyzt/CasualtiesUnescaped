using System;
using System.Collections.Generic;
using CasualtiesUnescaped.Coop;
using EFT;
using UnityEngine;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// Counts the bots that are after a player right now, for the FOCUSED moodle.
    /// <para>
    /// The game's own enemy lists are no use for that: a group of bots hardly ever takes a player off them again. Its
    /// "last seen" times are not either: one bot's report counts for the whole group, and bots that are merely told
    /// about a player get them marked as visible for a moment. So a bot only counts while the player is its current
    /// target and after it has had them in sight itself for a few looks.
    /// </para>
    /// Once it is over, FOCUSED stays away for a long while. Everyone keeps that time for themselves.
    /// Bots exist only where the raid is run, so with Fika the host counts for everyone.
    /// </summary>
    internal static class CuHunters
    {
        private const float Interval = 1f;
        private const float FreshSeconds = 20f;
        private const float HoldSeconds = 5f;

        // One look a second. Being told about a player gives one, at most two.
        private const int LooksNeeded = 3;

        // The host repeats itself, so that a lost or late message never leaves anyone focused, or not, for long.
        private const float RepeatSeconds = 5f;
        private const float RemoteSeconds = 12f;

        private static readonly Dictionary<string, int> Counts = new Dictionary<string, int>();
        private static readonly Dictionary<int, float> Told = new Dictionary<int, float>();
        private static readonly Dictionary<string, Sight> Sights = new Dictionary<string, Sight>();

        private static float _next;
        private static float _until;
        private static float _readyAt;
        private static bool _was;
        private static bool _failed;

        /// <summary>Enough bots are after the local player.</summary>
        internal static bool Focused => Time.unscaledTime < _until;

        internal static void Reset()
        {
            _until = 0f;
            _readyAt = 0f;
            _was = false;
            Told.Clear();
            Sights.Clear();
        }

        /// <summary>From the host, about the local player.</summary>
        internal static void SetFromHost(bool focused)
        {
            if (focused)
            {
                Hold(RemoteSeconds);
            }
            else
            {
                _until = 0f;
            }
        }

        private static void Hold(float seconds)
        {
            if (Time.unscaledTime >= _readyAt)
            {
                _until = Time.unscaledTime + seconds;
            }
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
                Look(vitals?.LocalPlayer, Mathf.RoundToInt(config.FocusedEnemies.Value));
                Follow(config.FocusedCooldown.Value);
            }
            catch (Exception exception)
            {
                _failed = true;
                Reset();
                CasualtiesUnescapedPlugin.LogSource?.LogError($"Casualties Unescaped: counting the bots after you failed, no FOCUSED from now on: {exception}");
            }
        }

        /// <summary>Notices when it begins and ends. The wait starts at the end.</summary>
        private static void Follow(float cooldownMinutes)
        {
            if (Focused == _was)
            {
                return;
            }

            _was = Focused;
            if (!_was)
            {
                _readyAt = Time.unscaledTime + cooldownMinutes * 60f;
            }

            CasualtiesUnescapedPlugin.LogSource?.LogInfo(_was
                ? "Casualties Unescaped: enough bots are after you, focused."
                : $"Casualties Unescaped: no longer focused, not again for {cooldownMinutes:0.#} minutes.");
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
                Hold(HoldSeconds);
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
                if (id == null || !HasSeen(player.ProfileId, id, target.IsVisible))
                {
                    continue;
                }

                Counts.TryGetValue(id, out int count);
                Counts[id] = count + 1;
            }
        }

        /// <summary>This bot has really seen its target, and not too long ago.</summary>
        private static bool HasSeen(string bot, string target, bool visible)
        {
            float now = Time.unscaledTime;
            if (!Sights.TryGetValue(bot, out Sight sight) || sight.Target != target || now - sight.Last >= FreshSeconds)
            {
                if (!visible)
                {
                    return false;
                }

                sight = new Sight { Target = target };
            }

            if (visible)
            {
                sight.Looks++;
                sight.Last = now;
                Sights[bot] = sight;
            }

            return sight.Looks >= LooksNeeded;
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

                bool focused = CountFor(player) >= needed;
                bool told = Told.TryGetValue(id, out float when);
                if (focused ? told && Time.unscaledTime - when < RepeatSeconds : !told || Time.unscaledTime - when < HoldSeconds)
                {
                    continue;
                }

                if (focused)
                {
                    Told[id] = Time.unscaledTime;
                }
                else
                {
                    Told.Remove(id);
                }

                CuCoop.Share(new CuMessage
                {
                    Kind = CuMessageKind.Focus,
                    Player = id,
                    Flag = focused
                });
            }
        }

        private struct Sight
        {
            internal string Target;
            internal int Looks;
            internal float Last;
        }
    }
}
