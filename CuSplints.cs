using System;
using EFT.HealthSystem;
using EFTEffectManager;
using UnityEngine;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// Splinted arms and legs. Tarkov's splint takes its fracture away at once; from then on the break is ours and mends
    /// slowly. Breaking the same limb again tears the splint off.
    /// </summary>
    internal sealed class CuSplints
    {
        /// <summary>The fracture may go a little after the splint is used up.</summary>
        private const float FastenSeconds = 3f;

        private readonly EBodyPart[] _limbs = CuArteries.Limbs;
        private readonly float[] _left = new float[CuArteries.Limbs.Length];
        private readonly float[] _pace = new float[CuArteries.Limbs.Length];
        private readonly bool[] _wasBroken = new bool[CuArteries.Limbs.Length];
        private readonly CuSplintKind[] _kind = new CuSplintKind[CuArteries.Limbs.Length];
        private EBodyPart _wanted;
        private CuSplintKind _wantedKind;
        private float _fastenUntil;

        internal bool Any { get; private set; }

        internal void Reset()
        {
            Array.Clear(_left, 0, _left.Length);
            Array.Clear(_wasBroken, 0, _wasBroken.Length);
            Array.Fill(_pace, 1f);
            _fastenUntil = 0f;
            Any = false;
        }

        internal bool On(EBodyPart part)
        {
            int index = Array.IndexOf(_limbs, part);
            return index >= 0 && _left[index] > 0f;
        }

        internal bool InCanvas(EBodyPart part)
        {
            return On(part) && _kind[Array.IndexOf(_limbs, part)] == CuSplintKind.Canvas;
        }

        internal bool InFoam(EBodyPart part)
        {
            return On(part) && _kind[Array.IndexOf(_limbs, part)] == CuSplintKind.Foam;
        }

        /// <summary>Seconds until the last one has mended.</summary>
        internal float SecondsLeft(float minutes)
        {
            float most = 0f;
            for (int i = 0; i < _left.Length; i++)
            {
                most = Mathf.Max(most, _left[i] * _pace[i]);
            }

            return most * minutes * 60f;
        }

        /// <summary>Someone starts to put a splint on. Returns the limb it is for.</summary>
        internal EBodyPart Prepare(IHealthController health, EBodyPart part)
        {
            EBodyPart found = part;
            for (int i = _limbs.Length - 1; i >= 0; i--)
            {
                _wasBroken[i] = EffectsManager.IsFractured(health, _limbs[i]);
                if (_left[i] <= 0f)
                {
                    _pace[i] = 1f;
                }

                if (_wasBroken[i] && Array.IndexOf(_limbs, part) < 0)
                {
                    found = _limbs[i];
                }
            }

            _fastenUntil = 0f;
            return found;
        }

        /// <summary>The splint is on.</summary>
        internal void Fasten(EBodyPart part, CuSplintKind kind)
        {
            _wanted = part;
            _wantedKind = kind;
            _fastenUntil = Time.time + FastenSeconds;
        }

        /// <param name="factor">Multiplies how long the limb takes to mend. 1 without the minigame.</param>
        internal void SetPace(EBodyPart part, float factor)
        {
            int index = Array.IndexOf(_limbs, part);
            if (index >= 0)
            {
                _pace[index] = factor;
            }
        }

        /// <summary>Surgery or a last stand: the bone is whole.</summary>
        internal void Mend(EBodyPart part)
        {
            int index = Array.IndexOf(_limbs, part);
            if (index >= 0)
            {
                _left[index] = 0f;
            }
        }

        /// <param name="minutes">How long a splinted limb takes. 0: splints work at once, as in the plain game.</param>
        internal void Tick(IHealthController health, float minutes, float deltaTime)
        {
            bool fastening = Time.time < _fastenUntil;
            int fasten = -1;
            Any = false;
            for (int i = 0; i < _limbs.Length; i++)
            {
                bool broken = EffectsManager.IsFractured(health, _limbs[i]);
                if (broken || minutes <= 0f)
                {
                    _left[i] = 0f;
                }
                else if (fastening && _wasBroken[i] && (fasten < 0 || _limbs[i] == _wanted))
                {
                    fasten = i;
                }

                _left[i] = Mathf.Max(0f, _left[i] - (minutes > 0f ? deltaTime / (minutes * 60f * _pace[i]) : 1f));
                Any |= _left[i] > 0f;
            }

            if (fasten >= 0)
            {
                _fastenUntil = 0f;
                _wasBroken[fasten] = false;
                if (minutes > 0f)
                {
                    _left[fasten] = 1f;
                    _kind[fasten] = _wantedKind;
                    Any = true;
                }
            }
        }
    }
}
