using EFT;
using UnityEngine;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// Propital and eTG-change on a damaged brain act like C:U's Braingrow (Liquids.cs). The first dose heals
    /// the brain and makes you sick for twenty minutes. A second one in that time knocks you out and costs you
    /// both eyes; in C:U it wipes your mind instead, and the eyes are what its neural booster takes.
    /// </summary>
    internal sealed class CuRegrowth
    {
        internal enum Dose
        {
            /// <summary>Healthy brain: only Tarkov's own effects.</summary>
            Nothing,
            First,
            Second
        }

        private const string Propital = "5c0e530286f7747fa1419862";
        private const string EtgChange = "5c0e534186f7747fa1419867";

        // C:U's numbers for one dose of 20 ml.
        private const float SickSeconds = 1200f;
        private const float HealSeconds = 100f;
        private const float HealPerSecond = 0.1f;
        private const float DoseNausea = 20f;
        private const float EyesTrauma = 70f;
        private const float EyesPain = 100f;

        /// <summary>C:U takes 35 for one eye. Glass in it is worse than a clean cut.</summary>
        private const float OneEyeTrauma = 45f;
        private const float OneEyeMood = 15f;
        private const float OneEyeAdrenaline = 20f;

        /// <summary>C:U has no limit. Above this, pain by itself would keep you out for longer.</summary>
        private const float EyesPainLimit = 72f;

        private float _heal;

        /// <summary>Seconds the sickness still lasts.</summary>
        internal float SickLeft { get; private set; }

        internal bool Sick => SickLeft > 0f;

        /// <summary>For the rest of the raid. What gives eyes back in C:U has no twin in Tarkov.</summary>
        internal bool EyesGone { get; private set; }

        /// <summary>The one that is gone while the other still sees: -1 the left, 1 the right, 0 none.</summary>
        internal int LostEye { get; private set; }

        internal static bool IsRegrowth(string template)
        {
            return template == Propital || template == EtgChange;
        }

        internal void Reset()
        {
            SickLeft = 0f;
            _heal = 0f;
            EyesGone = false;
            LostEye = 0;
        }

        /// <summary>Glass took an eye. With only one left that is the end of your sight.</summary>
        internal void TakeEye(CuVitals v)
        {
            if (EyesGone)
            {
                return;
            }

            if (LostEye != 0)
            {
                EyesGone = true;
                LostEye = 0;
            }
            else
            {
                LostEye = UnityEngine.Random.value < 0.5f ? -1 : 1;
            }

            v.Trauma = Mathf.Min(100f, v.Trauma + (EyesGone ? EyesTrauma : OneEyeTrauma));
            v.Happiness = Mathf.Max(-100f, v.Happiness - OneEyeMood);
            v.HurtPart(EBodyPart.Head, EyesPain, EyesPainLimit);
            v.AddAdrenaline(OneEyeAdrenaline);
        }

        internal Dose Take(CuVitals v)
        {
            if (!Sick && v.Blood.Brain >= 100f)
            {
                return Dose.Nothing;
            }

            bool second = Sick;
            SickLeft = SickSeconds;
            _heal += HealSeconds;
            v.Nausea = Mathf.Min(100f, v.Nausea + DoseNausea);
            if (!second)
            {
                return Dose.First;
            }

            if (!EyesGone)
            {
                EyesGone = true;
                LostEye = 0;
                v.Trauma = Mathf.Min(100f, v.Trauma + EyesTrauma);
                v.HurtPart(EBodyPart.Head, EyesPain, EyesPainLimit);
            }

            return Dose.Second;
        }

        internal void Tick(CuVitals v, float dt)
        {
            SickLeft = Mathf.Max(0f, SickLeft - dt);
            if (_heal > 0f)
            {
                float step = Mathf.Min(_heal, dt);
                _heal -= step;
                v.Blood.SetBrain(v.Blood.Brain + HealPerSecond * step);
            }
        }
    }
}
