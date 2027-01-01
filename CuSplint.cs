using System;
using System.Collections.Generic;
using System.Numerics;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// The rules of strapping a splint to a broken limb: pull each strap through its buckle and let go at the right tension.
    /// This mod's own.
    /// </summary>
    internal sealed class CuSplint
    {
        internal enum Event
        {
            None,
            Grabbed,
            Threaded,
            Fastened,
            Slipped,
            Pinched,
            Finished
        }

        internal const int Straps = 3;
        private const float Spacing = 68f;

        /// <summary>The middle of the limb. Below it is room to pull.</summary>
        internal const float LimbHeight = 27f;

        private const float GrabRadius = 14f;
        private const float BuckleRadius = 13f;

        /// <summary>Pulling this far below the buckle crushes the limb.</summary>
        internal const float FullPull = 82f;

        // Shares of the full pull.
        internal const float GoodFrom = 0.45f;
        internal const float GoodUntil = 0.75f;
        private const float LeastPull = 0.2f;

        /// <summary>A strap pulled this far to the side comes out again.</summary>
        private const float MostSideways = 42f;

        private readonly float _halfWidth;
        private bool _released = true;

        internal bool LeftHand { get; }

        internal CuHand Hand { get; }

        /// <summary>How well each strap sits, 0 to 1.</summary>
        internal List<float> Quality { get; } = new List<float>();

        internal bool Holding { get; private set; }

        /// <summary>The strap in the hand is through its buckle.</summary>
        internal bool Threaded { get; private set; }

        internal int Current => Quality.Count;

        internal bool Finished => Current >= Straps;

        /// <summary>0 to 1, one is where it crushes the limb.</summary>
        internal float Tension => Threaded ? Math.Clamp((Buckle(Current).Y - Hand.Place.Y) / FullPull, 0f, 1f) : 0f;

        internal bool Good => Tension >= GoodFrom && Tension <= GoodUntil;

        /// <summary>0 to 1 over the straps that sit. 1 before the first.</summary>
        internal float Average
        {
            get
            {
                float sum = 0f;
                foreach (float quality in Quality)
                {
                    sum += quality;
                }

                return Quality.Count == 0 ? 1f : sum / Quality.Count;
            }
        }

        /// <summary>
        /// Multiplies how long the limb takes to mend, from 0.8 to 1.2. Straps that were left alone are plain work.
        /// </summary>
        internal float TimeFactor => 1f + (0.2f - 0.4f * Average) * Current / Straps;

        /// <param name="halfWidth">Of the limb. An arm is thinner than a leg.</param>
        /// <param name="leftHand">Each hand starts at the far side, so that it does not cover the next strap.</param>
        internal CuSplint(float halfWidth, bool leftHand, int seed)
        {
            _halfWidth = halfWidth;
            LeftHand = leftHand;
            Hand = new CuHand(new Vector2(leftHand ? -40f : 40f, -70f), new Random(seed));
        }

        internal float StrapX(int strap)
        {
            return (strap - (Straps - 1) * 0.5f) * (LeftHand ? Spacing : -Spacing);
        }

        /// <summary>The loose end, above the limb.</summary>
        internal Vector2 LooseEnd(int strap)
        {
            return new Vector2(StrapX(strap), LimbHeight + _halfWidth + 11f);
        }

        internal Vector2 Buckle(int strap)
        {
            return new Vector2(StrapX(strap), LimbHeight - _halfWidth + 4f);
        }

        /// <param name="move">What the mouse did since the last call.</param>
        /// <param name="pain">0 to 100, what is felt.</param>
        /// <param name="shake">The setting. 1 is normal.</param>
        /// <param name="awake">0 to 1. A clouded mind has a slow hand.</param>
        internal Event Tick(Vector2 move, bool pressed, float pain, float shake, float awake, float deltaTime)
        {
            Event happened = Event.None;
            if (!pressed)
            {
                _released = true;
                if (Holding)
                {
                    happened = LetGo();
                }
            }
            else if (_released && !Finished)
            {
                _released = false;
                if (Vector2.Distance(Hand.Place, LooseEnd(Current)) <= GrabRadius)
                {
                    Holding = true;
                    happened = Event.Grabbed;
                }
            }

            for (int steps = Hand.Follow(move, deltaTime); steps > 0; steps--)
            {
                Hand.Step(pain, shake, awake);
                Event step = Pull();
                happened = step == Event.None ? happened : step;
            }

            return happened;
        }

        private Event Pull()
        {
            if (!Holding)
            {
                return Event.None;
            }

            Vector2 buckle = Buckle(Current);
            if (!Threaded)
            {
                Threaded = Vector2.Distance(Hand.Place, buckle) <= BuckleRadius;
                return Threaded ? Event.Threaded : Event.None;
            }

            if (Math.Abs(Hand.Place.X - buckle.X) > MostSideways)
            {
                return Drop(Event.Slipped);
            }

            return Tension >= 1f ? Drop(Event.Pinched) : Event.None;
        }

        private Event LetGo()
        {
            float tension = Tension;
            if (tension < LeastPull)
            {
                return Drop(Event.Slipped);
            }

            float quality = tension < GoodFrom ? (tension - LeastPull) / (GoodFrom - LeastPull) : tension > GoodUntil ? (1f - tension) / (1f - GoodUntil) : 1f;
            Quality.Add(Math.Clamp(quality, 0f, 1f));
            return Drop(Finished ? Event.Finished : Event.Fastened);
        }

        private Event Drop(Event why)
        {
            Holding = Threaded = false;
            return why;
        }
    }
}
