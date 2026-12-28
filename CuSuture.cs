using System;
using System.Collections.Generic;
using System.Numerics;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// The rules of sewing a wound shut: a row of stitches to trace with a shaking hand. This mod's own, C:U has none.
    /// Knows nothing about Unity. All places are in picture pixels from the middle of the wound, up is positive.
    /// </summary>
    internal sealed class CuSuture
    {
        internal enum Event
        {
            None,
            Grabbed,
            Stitched,
            Torn,
            Finished
        }

        // The stitches.
        private const float SecondsPerStitch = 3.5f;
        private const int FewestStitches = 3;
        private const int MostStitches = 6;
        private const float HalfLength = 92f;
        private const float HalfWidth = 21f;

        private const float GrabRadius = 12f;
        private const float ArriveRadius = 5f;

        /// <summary>Straying this far on average is still perfect work.</summary>
        private const float CleanStray = 2f;

        /// <summary>And this far is a mess.</summary>
        private const float SloppyStray = 7.5f;

        /// <summary>Further off the line than this and the thread tears out.</summary>
        private const float TearStray = 17f;

        private readonly Random _random;
        private readonly List<Vector2> _trace = new List<Vector2>();
        private float _done;
        private float _stray;
        private int _segmentStart;
        private bool _released = true;

        /// <summary>Where the needle goes through the skin, one side after the other.</summary>
        internal Vector2[] Holes { get; }

        internal bool LeftHand { get; }

        /// <summary>How well each finished stretch went, 0 to 1.</summary>
        internal List<float> Quality { get; } = new List<float>();

        /// <summary>Holes where the thread tore out.</summary>
        internal List<Vector2> Tears { get; } = new List<Vector2>();

        /// <summary>The thread that is already in.</summary>
        internal IReadOnlyList<Vector2> Trace => _trace;

        internal CuHand Hand { get; }

        internal bool Sewing { get; private set; }

        internal int Stretches => Holes.Length - 1;

        internal int Current => Quality.Count;

        internal bool Finished => Current >= Stretches;

        /// <summary>Where to press to go on.</summary>
        internal Vector2 NeedlePlace => _trace[_trace.Count - 1];

        /// <summary>0 to 1.</summary>
        internal float Share => (float)Current / Stretches;

        /// <summary>0 to 1 over what is sewn so far. 1 before the first stitch.</summary>
        internal float Average
        {
            get
            {
                if (Quality.Count == 0)
                {
                    return 1f;
                }

                float sum = 0f;
                foreach (float quality in Quality)
                {
                    sum += quality;
                }

                return sum / Quality.Count;
            }
        }

        /// <summary>
        /// 0: nothing went wrong. 1: butchery. Half decent work leaves nothing behind, torn stitches always do.
        /// Stretches that were never sewn are the kit's own plain work.
        /// </summary>
        internal float Mess => Math.Clamp((0.5f - Average) * 1.6f * Share + Math.Max(0, Tears.Count - 1) * 0.15f, 0f, 1f);

        /// <summary>Multiplies what the rest of the operation hurts. 1 is an operation without sewing.</summary>
        internal float PainFactor => 1f + (1.35f - 0.8f * Average - 1f) * Share;

        /// <summary>
        /// Multiplies how much the whole operation wears you down, settled when it ends. Clean work is worth more here than
        /// for pain: it is what lets you sew several limbs in a row.
        /// </summary>
        internal float ShockFactor => 1f + (1.2f - 0.75f * Average - 1f) * Share;

        /// <param name="seconds">How long the kit takes.</param>
        /// <param name="leftHand">The right hand works towards the left and the left hand towards the right, so that neither
        /// covers the next stitch.</param>
        internal CuSuture(float seconds, bool leftHand, int seed)
        {
            LeftHand = leftHand;
            _random = new Random(seed);
            int stitches = Math.Clamp((int)MathF.Round(seconds / SecondsPerStitch), FewestStitches, MostStitches);
            Holes = new Vector2[stitches * 2];
            for (int i = 0; i < Holes.Length; i++)
            {
                float x = -HalfLength + 2f * HalfLength * i / (Holes.Length - 1);
                x = leftHand ? x : -x;
                float side = i % 2 == 0 ? 1f : -1f;
                Holes[i] = new Vector2(x + Range(-2f, 2f), WoundLine(x) + side * (HalfWidth + Range(-2f, 3f)));
            }

            _trace.Add(Holes[0]);
            Hand = new CuHand(new Vector2(leftHand ? -30f : 30f, -90f), _random);
        }

        /// <summary>The middle of the cut.</summary>
        internal static float WoundLine(float x)
        {
            return 7f * MathF.Sin(x * 0.026f + 0.5f) + 2f * MathF.Sin(x * 0.09f);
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
                Sewing = false;
            }
            else if (_released && !Sewing && !Finished)
            {
                _released = false;
                if (Vector2.Distance(Hand.Place, NeedlePlace) <= GrabRadius)
                {
                    Sewing = true;
                    happened = Event.Grabbed;
                }
            }

            for (int steps = Hand.Follow(move, deltaTime); steps > 0; steps--)
            {
                Hand.Step(pain, shake, awake);
                Event step = Sew();
                happened = step == Event.None ? happened : step;
                if (step == Event.Finished)
                {
                    break;
                }
            }

            return happened;
        }

        private Event Sew()
        {
            if (!Sewing)
            {
                return Event.None;
            }

            Vector2 hand = Hand.Place;
            Vector2 from = Holes[Current];
            Vector2 to = Holes[Current + 1];
            Vector2 along = to - from;
            float length = along.Length();
            along /= length;

            float place = Math.Clamp(Vector2.Dot(hand - from, along), 0f, length);
            float stray = Vector2.Distance(hand, from + along * place);
            if (stray > TearStray)
            {
                return Tear();
            }

            if (place > _done)
            {
                _stray += stray * (place - _done);
                _done = place;
            }

            if (Vector2.Distance(hand, NeedlePlace) > 1.5f)
            {
                _trace.Add(hand);
            }

            if (Vector2.Distance(hand, to) > ArriveRadius)
            {
                return Event.None;
            }

            float average = _stray / MathF.Max(1f, _done);
            Quality.Add(1f - Math.Clamp((average - CleanStray) / (SloppyStray - CleanStray), 0f, 1f));
            _trace.Add(to);
            _segmentStart = _trace.Count - 1;
            _done = _stray = 0f;
            if (!Finished)
            {
                return Event.Stitched;
            }

            Sewing = false;
            return Event.Finished;
        }

        /// <summary>This stretch starts again, and the hole it tore stays.</summary>
        private Event Tear()
        {
            Tears.Add(Holes[Current]);
            _trace.RemoveRange(_segmentStart + 1, _trace.Count - _segmentStart - 1);
            _done = _stray = 0f;
            Sewing = false;
            return Event.Torn;
        }

        private float Range(float from, float to)
        {
            return from + (to - from) * (float)_random.NextDouble();
        }
    }
}
