using System;

namespace CasualtiesUnescaped
{
    internal enum CuEffort
    {
        Inventory,
        Reload,
        Heal,
        Walk
    }

    /// <summary>
    /// How unwilling a low mood makes you. C:U rolls a refusal when you use an item; here it covers more, so each roll
    /// is rarer, and the second try always works. Knows nothing about the game, see <see cref="CuUnwilling"/>.
    /// </summary>
    internal sealed class CuReluctance
    {
        // Depressed, then Miserable.
        private static readonly float[] DelayMin = { 0.25f, 0.4f };
        private static readonly float[] DelayMax = { 0.6f, 0.9f };
        private static readonly float[] RefusalChance = { 0.12f, 0.25f };

        // Walking happens far more often than the rest.
        private const float WalkShare = 0.5f;

        private const float RetrySeconds = 8f;
        private const float QuietSeconds = 15f;
        private const float RestedSeconds = 1f;
        private const float WalkRefusalSeconds = 1.5f;

        private readonly Func<float> _random;
        private readonly float[] _refusedAt = new float[Enum.GetValues(typeof(CuEffort)).Length];
        private float _lastRefusal;
        private bool _walking;
        private float _stoppedAt;
        private float _walkFrom;

        /// <param name="random">0 to 1.</param>
        internal CuReluctance(Func<float> random)
        {
            _random = random;
            Reset();
        }

        internal void Reset()
        {
            Array.Fill(_refusedAt, float.NegativeInfinity);
            _lastRefusal = float.NegativeInfinity;
            _stoppedAt = float.NegativeInfinity;
            _walkFrom = float.NegativeInfinity;
            _walking = false;
        }

        /// <param name="level">0 when the mood is fine, 1 for Depressed, 2 for Miserable.</param>
        /// <param name="delay">Seconds to wait before doing it.</param>
        /// <returns>False for a refusal.</returns>
        internal bool Agrees(CuEffort effort, int level, float now, float delayShare, float refusalShare, out float delay)
        {
            delay = 0f;
            if (level <= 0)
            {
                return true;
            }

            int row = Math.Min(level, DelayMin.Length) - 1;
            float share = effort == CuEffort.Walk ? WalkShare : 1f;

            // Told yourself to do it anyway: right away.
            if (now - _refusedAt[(int)effort] <= RetrySeconds)
            {
                _refusedAt[(int)effort] = float.NegativeInfinity;
                return true;
            }

            if (now - _lastRefusal > QuietSeconds && _random() < RefusalChance[row] * share * refusalShare)
            {
                _refusedAt[(int)effort] = now;
                _lastRefusal = now;
                return false;
            }

            delay = (DelayMin[row] + (DelayMax[row] - DelayMin[row]) * _random()) * share * delayShare;
            return true;
        }

        /// <summary>
        /// Call every frame, in any mood, so that a mood that drops while you walk does not trip you up.
        /// Only the first step after standing still for a moment is hard.
        /// </summary>
        /// <param name="refused">True in the one frame of a refusal.</param>
        /// <returns>False while the legs should stay where they are.</returns>
        internal bool Walks(bool wanted, int level, float now, float delayShare, float refusalShare, out bool refused)
        {
            refused = false;
            if (!wanted)
            {
                if (_walking)
                {
                    _walking = false;
                    _stoppedAt = now;
                }

                return true;
            }

            if (!_walking)
            {
                _walking = true;
                _walkFrom = now;
                if (now - _stoppedAt >= RestedSeconds)
                {
                    refused = !Agrees(CuEffort.Walk, level, now, delayShare, refusalShare, out float delay);
                    _walkFrom = now + (refused ? WalkRefusalSeconds : delay);
                }
            }

            return level <= 0 || now >= _walkFrom;
        }
    }
}
