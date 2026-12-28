using System;
using System.Numerics;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// The heavy hand of the minigames: it follows the mouse late, and pain shakes it. Moves like the one in C:U.
    /// Knows nothing about Unity. Places are in picture pixels from the middle of the window, up is positive.
    /// </summary>
    internal sealed class CuHand
    {
        /// <summary>The hand cannot leave the window.</summary>
        internal const float HalfSize = 142f;

        internal const float StepsPerSecond = 60f;
        private const int MostSteps = 12;

        // C:U's numbers, for a window a bit over a quarter of the size.
        private const float Pull = 0.25f;
        private const float MostPull = 21f;
        private const float Grip = 5.5f;
        private const float Drag = 1.5f;
        private const float Reach = 120f;

        /// <summary>Pixels to each side for each point of pain. A little less than the share C:U shakes of its window.</summary>
        private const float ShakePerPain = 0.085f;

        private readonly Random _random;
        private readonly float[] _phase = new float[6];
        private Vector2 _target;
        private Vector2 _velocity;
        private float _rest;
        private float _time;

        internal Vector2 Place { get; private set; }

        /// <summary>For tilting the hand.</summary>
        internal float SideSpeed => _velocity.X;

        internal CuHand(Vector2 place, Random random)
        {
            _random = random;
            Place = _target = place;
            for (int i = 0; i < _phase.Length; i++)
            {
                _phase[i] = (float)_random.NextDouble() * 100f;
            }
        }

        /// <summary>Moves what the hand follows, and returns how many steps to make now.</summary>
        internal int Follow(Vector2 move, float deltaTime)
        {
            _target = Clamp(_target + move);
            _rest = Math.Min(_rest + deltaTime * StepsPerSecond, MostSteps);
            int steps = (int)_rest;
            _rest -= steps;
            return steps;
        }

        /// <param name="pain">0 to 100, what is felt.</param>
        /// <param name="shake">The setting. 1 is normal.</param>
        /// <param name="awake">0 to 1. A clouded mind has a slow hand.</param>
        internal void Step(float pain, float shake, float awake)
        {
            const float Step = 1f / StepsPerSecond;
            awake = Math.Clamp(awake, 0.2f, 1f);
            _time += Step;
            var tremble = new Vector2(
                0.6f * Wave(5.1f, 0) + 0.4f * Wave(8.3f, 1) + 0.18f * Wave(19f, 2),
                0.6f * Wave(4.6f, 3) + 0.4f * Wave(9.1f, 4) + 0.18f * Wave(21f, 5)) * (pain * ShakePerPain * shake);

            Vector2 pull = (Clamp(_target + tremble) - Place) * (Pull * awake);
            float length = pull.Length();
            if (length > MostPull)
            {
                pull *= MostPull / length;
            }

            _velocity = Vector2.Lerp(_velocity, pull, Grip * awake * Step);
            _velocity *= 1f - Drag * Step;
            Place = Clamp(Place + _velocity * (Reach * Step));
        }

        /// <summary>A hit: the hand jumps.</summary>
        internal void Jolt(float strength)
        {
            float angle = (float)_random.NextDouble() * MathF.PI * 2f;
            _velocity += new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * strength;
        }

        private float Wave(float speed, int phase)
        {
            return MathF.Sin(_time * speed + _phase[phase]);
        }

        private static Vector2 Clamp(Vector2 place)
        {
            return Vector2.Clamp(place, new Vector2(-HalfSize), new Vector2(HalfSize));
        }
    }
}
