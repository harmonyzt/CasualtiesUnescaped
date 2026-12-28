using System.Collections.Generic;
using UnityEngine;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// The first few people the player kills up close weigh on them a little later.
    /// Fed by the game's own death code, so nothing is searched for during a raid.
    /// </summary>
    internal sealed class CuCloseKills
    {
        /// <summary>After this many in one raid the player is numb to it.</summary>
        private const int MostKills = 3;

        /// <summary>Seconds left until each kill sinks in, oldest first.</summary>
        private readonly List<float> _waiting = new List<float>(MostKills);

        private int _counted;

        internal void Reset()
        {
            _waiting.Clear();
            _counted = 0;
        }

        /// <summary>Kills from further away than the range do not use up one of the three.</summary>
        internal void OnKill(Vector3 killer, Vector3 victim, float range, float delay)
        {
            if (_counted >= MostKills || range <= 0f || (victim - killer).sqrMagnitude > range * range)
            {
                return;
            }

            _counted++;
            _waiting.Add(delay);
        }

        /// <summary>Returns how many kills sink in right now.</summary>
        internal int Tick(float deltaTime)
        {
            int due = 0;
            for (int i = _waiting.Count - 1; i >= 0; i--)
            {
                _waiting[i] -= deltaTime;
                if (_waiting[i] <= 0f)
                {
                    _waiting.RemoveAt(i);
                    due++;
                }
            }

            return due;
        }
    }
}
