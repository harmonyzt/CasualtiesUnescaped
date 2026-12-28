using System;
using System.Collections.Generic;
using System.Numerics;

namespace CasualtiesUnescaped
{
    /// <summary>The wound of <see cref="CuSuture"/>.</summary>
    internal sealed class CuSutureArt : CuPixelArt
    {
        /// <summary>Where the needle's tip is in the pictures of the hand, from the bottom left.</summary>
        internal static readonly Vector2 Tip = new Vector2(5f, 412f);

        private const uint Thread = 0xFFF0CE96;
        private const uint ThreadShade = 0xFF8A6A3C;
        private const float WoundHalfLength = 104f;
        private const float WoundHalfOpen = 13f;

        /// <param name="wide">Half the height of the body part. An arm is thinner than a leg.</param>
        internal CuSutureArt(float wide)
        {
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    int edge = Math.Min(Math.Min(x, y), Math.Min(Size - 1 - x, Size - 1 - y));
                    float px = x - Middle;
                    float skin = Math.Abs(y - Middle) - Outline(px, y > Middle, wide);
                    Back[y * Size + x] = edge < 4 ? Panel(x, y)
                        : skin > 1f ? Paper : skin > 0f ? White : Skin;
                }
            }

            // A few short strokes, so that it reads as skin.
            for (int i = 0; i < 26; i++)
            {
                float x = -138f + Hash(i, 1) * 270f;
                float y = (Hash(i, 2) * 2f - 1f) * (wide - 12f);
                if (Math.Abs(y - CuSuture.WoundLine(x)) > 40f)
                {
                    Line(Back, new Vector2(x, y), new Vector2(x + 3f + Hash(i, 3) * 5f, y + Hash(i, 4) * 3f), 0xFF2E2C30);
                }
            }
        }

        private static float Outline(float x, bool top, float wide)
        {
            return wide + (top ? 4f * MathF.Sin(x * 0.017f + 1f) : 5f * MathF.Sin(x * 0.014f - 0.6f)) - x * 0.03f;
        }

        /// <param name="hand">Picture of the hand, <see cref="HandWidth"/> by <see cref="HandHeight"/>.</param>
        /// <param name="pain">0 to 100. The hand turns red, as in C:U.</param>
        internal void Paint(CuSuture suture, uint[] hand, float pain, float time)
        {
            Clear();
            PaintTears(suture, time);
            PaintWound(suture, time);
            PaintGuide(suture, time);
            PaintThread(suture);
            PaintHand(suture.Hand, hand, Tip, suture.LeftHand, pain);
        }

        private void PaintWound(CuSuture suture, float time)
        {
            // It closes behind the needle.
            float ahead = suture.LeftHand ? 1f : -1f;
            float sewn = suture.Finished ? 1000f : suture.Current == 0 ? -1000f : suture.Holes[suture.Current].X * ahead;
            for (int x = (int)-WoundHalfLength; x <= WoundHalfLength; x++)
            {
                float along = x / WoundHalfLength;
                float open = WoundHalfOpen * MathF.Sqrt(MathF.Max(0f, 1f - along * along)) * (0.85f + 0.25f * Hash(x / 5, 7));
                open *= 0.12f + 0.88f * Math.Clamp((x * ahead - sewn) / 26f, 0f, 1f);
                float middle = CuSuture.WoundLine(x);
                int low = (int)MathF.Round(middle - open);
                int high = (int)MathF.Round(middle + open);
                for (int y = low; y <= high; y++)
                {
                    float deep = 1f - Math.Abs(y - middle) / MathF.Max(1f, open);
                    bool wet = Hash(x / 3 + (int)(time * 1.5f), y / 2) > 0.93f;
                    Put(Pixels, x, y, open < 2.5f ? Flesh : wet ? WetFlesh : deep > 0.55f ? DeepFlesh : Flesh);
                }

                Put(Pixels, x, low - 1, White);
                Put(Pixels, x, high + 1, White);
            }
        }

        /// <summary>Torn holes run with blood.</summary>
        private void PaintTears(CuSuture suture, float time)
        {
            for (int i = 0; i < suture.Tears.Count; i++)
            {
                Vector2 hole = suture.Tears[i];
                float x = hole.X + (Hash(i, 11) - 0.5f) * 7f;
                Disc(new Vector2(x, hole.Y), 3.4f, Blood);
                int length = 18 + (int)(Hash(i, 12) * 26f);
                for (int y = 0; y < length; y++)
                {
                    int drift = (int)(MathF.Sin(y * 0.23f + i) * 1.4f);
                    Put(Pixels, (int)x + drift, (int)hole.Y - y, Blood);
                    Put(Pixels, (int)x + drift + 1, (int)hole.Y - y, Blood);
                }

                Disc(new Vector2(x + 0.5f, hole.Y - length), 2.2f + 0.4f * MathF.Sin(time * 2f + i), Blood);
            }
        }

        private void PaintGuide(CuSuture suture, float time)
        {
            for (int i = suture.Current; i < suture.Stretches; i++)
            {
                Vector2 from = suture.Holes[i];
                Vector2 to = suture.Holes[i + 1];
                float length = Vector2.Distance(from, to);
                bool now = i == suture.Current;
                for (float s = now ? 6f : 4f; s < length - 3f; s += now ? 5f : 7f)
                {
                    Vector2 place = Vector2.Lerp(from, to, s / length);
                    Put(Pixels, (int)MathF.Round(place.X), (int)MathF.Round(place.Y), now ? White : Grey);
                    if (now)
                    {
                        Put(Pixels, (int)MathF.Round(place.X) + 1, (int)MathF.Round(place.Y), White);
                    }
                }
            }

            for (int i = suture.Current; i < suture.Holes.Length; i++)
            {
                bool next = i == suture.Current + 1;
                Disc(suture.Holes[i], next ? 3f : 2f, next ? White : Dim);
            }

            if (!suture.Sewing && !suture.Finished)
            {
                Ring(suture.NeedlePlace, 8f + 2f * MathF.Sin(time * 6f), White);
            }
        }

        private void PaintThread(CuSuture suture)
        {
            IReadOnlyList<Vector2> trace = suture.Trace;
            for (int shade = 1; shade >= 0; shade--)
            {
                var down = new Vector2(0f, -shade);
                for (int i = 1; i < trace.Count; i++)
                {
                    Line(Pixels, trace[i - 1] + down, trace[i] + down, shade == 1 ? ThreadShade : Thread);
                }
            }

            for (int i = 0; i <= suture.Current && i < suture.Holes.Length; i++)
            {
                // Bad stitches bleed a little.
                bool bad = i > 0 && suture.Quality[i - 1] < 0.4f;
                Disc(suture.Holes[i], bad ? 3f : 1.6f, bad ? Blood : ThreadShade);
            }

            if (suture.Sewing)
            {
                Line(Pixels, suture.NeedlePlace, suture.Hand.Place, Thread);
            }
        }
    }
}
