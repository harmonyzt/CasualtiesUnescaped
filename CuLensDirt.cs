using UnityEngine;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// How dirty the lens is
    /// </summary>
    internal sealed class CuLensDirt
    {
        /// <summary>A blast throws dirt this many times further than its fragments and pressure reach.</summary>
        private const float ReachFactor = 2.5f;

        private const float LeastReach = 8f;
        private const float MostReach = 30f;

        /// <summary>Cosine of half the angle that counts as in view: 55 degrees to each side.</summary>
        private const float ViewCosine = 0.57f;

        private const float RisePerSecond = 6f;

        /// <summary>The second half of the time is spent fading.</summary>
        private const float FadeShare = 0.5f;

        private float _peak;
        private float _left;
        private float _seconds;
        private float _shown;

        /// <summary>0 to 1.</summary>
        internal float Amount => _shown;

        internal void Reset()
        {
            _peak = _left = _seconds = _shown = 0f;
        }

        /// <param name="blastRange">How far the explosive itself hurts, in metres.</param>
        /// <param name="seconds">How long the closest blast stays on the lens.</param>
        internal void Blast(Vector3 position, float blastRange, float seconds)
        {
            Camera camera = CuScreenFx.RaidCamera();
            if (camera == null || seconds <= 0f)
            {
                return;
            }

            Vector3 eye = camera.transform.position;
            Vector3 to = position + Vector3.up * 0.3f - eye;
            float distance = to.magnitude;
            float reach = Mathf.Clamp(blastRange * ReachFactor, LeastReach, MostReach);
            if (distance > reach || Vector3.Dot(camera.transform.forward, to / Mathf.Max(distance, 0.01f)) < ViewCosine)
            {
                return;
            }

            if (BehindWall(eye, position))
            {
                return;
            }

            float amount = Mathf.Lerp(1f, 0.25f, distance / reach);
            float stay = seconds * Mathf.Lerp(0.5f, 1f, amount);
            _peak = Mathf.Max(amount, Current());
            _seconds = Mathf.Max(stay, _left);
            _left = _seconds;
        }

        /// <summary>Two tries, so that a kerb or a sill right in front of the blast does not count as a wall.</summary>
        internal static bool BehindWall(Vector3 eye, Vector3 position)
        {
            LayerMask walls = LayersMaskController.HighPolyWithTerrainMask;
            return Physics.Linecast(eye, position + Vector3.up * 0.3f, walls) && Physics.Linecast(eye, position + Vector3.up * 1.2f, walls);
        }

        internal void Tick(float deltaTime)
        {
            _left = Mathf.Max(0f, _left - deltaTime);
            float wanted = Current();
            _shown = wanted > _shown ? Mathf.MoveTowards(_shown, wanted, RisePerSecond * deltaTime) : wanted;
        }

        private float Current()
        {
            return _seconds > 0f ? _peak * Mathf.Clamp01(_left / (_seconds * FadeShare)) : 0f;
        }
    }
}
