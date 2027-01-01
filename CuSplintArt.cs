using System;
using System.Numerics;

namespace CasualtiesUnescaped
{
    /// <summary>Tarkov's splints, as its item pictures show them.</summary>
    internal enum CuSplintKind
    {
        /// <summary>Immobilizing splint: an olive canvas sleeve with dark webbing.</summary>
        Canvas,

        /// <summary>Aluminum splint: a strip of orange foam, blue on the inside.</summary>
        Foam
    }

    /// <summary>The broken limb and the splint of <see cref="CuSplint"/>.</summary>
    internal sealed class CuSplintArt : CuPixelArt
    {
        /// <summary>Where the fingers meet in the pictures of the hand, from the bottom left.</summary>
        internal static readonly Vector2 Fingers = new Vector2(36f, 360f);

        private const uint Strap = 0xFF5C5452;
        private const uint StrapLight = 0xFF6F6664;
        private const uint StrapShade = 0xFF2B2625;
        private const uint BuckleFace = 0xFF4A4544;
        private const uint BuckleLight = 0xFFA09A98;
        private const uint BuckleDark = 0xFF161313;

        // Light, plain, shaded.
        private static readonly uint[] Canvas = { 0xFF58848A, 0xFF476E75, 0xFF345258 };
        private static readonly uint[] Foam = { 0xFF7098DC, 0xFF5078C8, 0xFF34508E };
        private static readonly uint[] Lining = { 0xFF9C5650, 0xFF7E403C, 0xFF542826 };

        private const uint Binding = 0xFF5A6C70;
        private const uint BindingEdge = 0xFF2C383A;
        private const uint Stitch = 0xFF93A4A8;
        private const uint Good = 0xFF6CC46C;
        private const uint Tight = 0xFF3C3CDC;

        private const int StrapHalf = 7;

        /// <summary>The strap goes on under the buckle, so that no gap shows where it bends.</summary>
        private static readonly Vector2 Under = new Vector2(0f, -6f);

        private const float SleeveEnd = 106f;
        private const float SleeveOpen = 17f;
        private const int BindingWidth = 7;
        private const float FoamHalf = 21f;
        private const float FoamEnd = 114f;
        private const float FoamFold = 24f;
        private const float Kink = 17f;

        private readonly float _wide;
        private readonly CuSplintKind _kind;
        private float _bend = Kink;

        /// <param name="wide">Half the height of the limb.</param>
        internal CuSplintArt(float wide, CuSplintKind kind)
        {
            _kind = kind;
            _wide = wide;
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    Back[y * Size + x] = Panel(x, y);
                }
            }
        }

        /// <param name="hand">Picture of the hand, <see cref="CuPixelArt.HandWidth"/> by <see cref="CuPixelArt.HandHeight"/>.</param>
        /// <param name="pain">0 to 100. The hand turns red, as in C:U.</param>
        internal void Paint(CuSplint splint, uint[] hand, float pain, float time)
        {
            Clear();

            // The straps pull the limb straight.
            _bend += (Kink * (1f - (float)splint.Current / CuSplint.Straps) - _bend) * 0.12f;
            PaintLimb();
            if (_kind == CuSplintKind.Canvas)
            {
                PaintSleeve();
            }
            else
            {
                PaintFoam();
            }

            for (int i = 0; i < CuSplint.Straps; i++)
            {
                PaintStrap(splint, i, time);
            }

            if (splint.Threaded)
            {
                PaintTension(splint);
            }

            PaintHand(splint.Hand, hand, Fingers, splint.LeftHand, pain);
        }

        private void PaintLimb()
        {
            const int Edge = Middle - 5;
            for (int x = -Edge; x <= Edge; x++)
            {
                float middle = Limb(x, out int low, out int high);
                for (int y = low; y <= high; y++)
                {
                    // The bruise around the break.
                    float away = MathF.Sqrt(x * x + (y - middle) * (y - middle) * 1.3f);
                    bool bruise = Hash(x / 2, y / 2) > 0.25f + away / 46f;
                    Put(Pixels, x, y, y == low || y == high ? White : !bruise ? Skin : away < 20f ? Flesh : DeepFlesh);
                }
            }
        }

        /// <summary>The middle of the limb at this place, and its two edges.</summary>
        private float Limb(int x, out int low, out int high)
        {
            float middle = CuSplint.LimbHeight + _bend * (1f - Math.Abs(x) / (float)Middle) - _bend * 0.5f;
            high = (int)MathF.Round(middle + _wide + 3f * MathF.Sin(x * 0.02f + 1f));
            low = (int)MathF.Round(middle - _wide + 3f * MathF.Sin(x * 0.017f - 0.6f));
            return middle;
        }

        /// <summary>Wrapped around the limb. It gapes over the break until the straps close it.</summary>
        private void PaintSleeve()
        {
            int end = (int)SleeveEnd;
            for (int x = -end; x <= end; x++)
            {
                int seam = (int)MathF.Round(Limb(x, out int low, out int high)) + 4;
                int gap = (int)MathF.Round(SleeveOpen * _bend / Kink * (1f - 0.35f * x * x / (SleeveEnd * SleeveEnd)));
                low -= 3;
                high += 3;
                for (int y = low; y <= high; y++)
                {
                    bool upper = y >= seam + gap;
                    if (!upper && y > seam - gap - 1)
                    {
                        continue;
                    }

                    // From the nearest hem: the two openings of the sleeve and the edge of each flap. Closed, the upper flap lies on top.
                    int side = end - Math.Abs(x);
                    int flap = upper ? y - seam - gap : gap > 1 ? seam - gap - 1 - y : BindingWidth;
                    int hem = Math.Min(side, flap);
                    int along = side < flap ? y : x;
                    uint colour;
                    if (y == low || y == high || hem == 0 || hem == BindingWidth - 1)
                    {
                        colour = BindingEdge;
                    }
                    else if (hem < BindingWidth)
                    {
                        colour = hem == 3 && ((along % 7) + 7) % 7 < 4 ? Stitch : Binding;
                    }
                    else
                    {
                        colour = Canvas[Shade((y - low) / (float)(high - low), x, y)];
                    }

                    Put(Pixels, x, y, colour);
                }
            }
        }

        /// <summary>A flat strip along the limb. One end is folded over and shows the blue side.</summary>
        private void PaintFoam()
        {
            int end = (int)FoamEnd;
            for (int x = -end; x <= end; x++)
            {
                float round = Math.Max(0f, Math.Abs(x) - (FoamEnd - 8f));
                int half = (int)(FoamHalf - round * round * 0.1f);
                bool fold = x > FoamEnd - FoamFold;
                for (int y = -half - 5; y <= half; y++)
                {
                    uint colour;
                    if (y == half || y == -half - 5 || Math.Abs(x) == end || x == (int)(FoamEnd - FoamFold) || y == -half && !fold)
                    {
                        colour = Foam[2];
                    }
                    else if (fold)
                    {
                        // The fold stands up a little, so its bend catches the light.
                        colour = Lining[x > end - 5 ? 0 : x < end - (int)FoamFold + 4 || Hash(x, 7) > 0.8f ? 2 : 1];
                    }
                    else if (y < -half)
                    {
                        colour = Lining[y == -half - 1 ? 1 : 2];
                    }
                    else
                    {
                        colour = Foam[y > half - 6 ? 0 : y < -half + 8 && Hash(x, y) > (y + half) / 8f ? 2 : 1];
                    }

                    Put(Pixels, x, (int)CuSplint.LimbHeight + y, colour);
                }
            }
        }

        /// <summary>Light from above on a round limb, in three steps with a rough border between them.</summary>
        private static int Shade(float height, int x, int y)
        {
            float light = height + (Hash(x, y) - 0.5f) * 0.3f;
            return light > 0.72f ? 0 : light < 0.3f ? 2 : 1;
        }

        private void PaintStrap(CuSplint splint, int strap, float time)
        {
            Vector2 buckle = splint.Buckle(strap);
            Vector2 top = new Vector2(buckle.X, splint.LooseEnd(strap).Y - 9f);
            Vector2 hand = splint.Hand.Place;
            bool current = strap == splint.Current;
            if (strap < splint.Current)
            {
                // A loose one hangs, a tight one has a long tail.
                float quality = splint.Quality[strap];
                Band(top, buckle + Under, StrapHalf);
                Band(buckle, buckle + new Vector2(quality < 0.5f ? 9f : 2f, -22f), StrapHalf - 1);
            }
            else if (current && splint.Threaded)
            {
                Band(top, buckle + Under, StrapHalf);
                Band(buckle, hand, StrapHalf - 1);
            }
            else if (current && splint.Holding)
            {
                Band(top, hand, StrapHalf);
            }
            else
            {
                Vector2 loose = splint.LooseEnd(strap);
                Band(top, loose + new Vector2(0f, 4f), StrapHalf);
                if (current)
                {
                    Ring(loose, 10f + 2f * MathF.Sin(time * 6f), White);
                }
            }

            PaintBuckle(buckle, current && splint.Holding && !splint.Threaded && MathF.Sin(time * 12f) > 0f);
        }

        /// <summary>A plastic slider, as on the olive splint.</summary>
        private void PaintBuckle(Vector2 place, bool lit)
        {
            int px = (int)MathF.Round(place.X);
            int py = (int)MathF.Round(place.Y);
            for (int y = -8; y <= 8; y++)
            {
                for (int x = -12; x <= 12; x++)
                {
                    int ax = Math.Abs(x);
                    int ay = Math.Abs(y);
                    if (ax + ay > 18 || ax < 8 && ay < 4)
                    {
                        continue;
                    }

                    bool rim = ax == 12 || ay == 8 || ax + ay == 18;
                    bool inside = ax == 8 && ay <= 4 || ay == 4 && ax <= 8;
                    Put(Pixels, px + x, py + y, lit && (rim || inside) ? White : rim ? BuckleLight : inside ? BuckleDark : BuckleFace);
                }
            }
        }

        /// <summary>A scale next to the strap: let go in the green.</summary>
        private void PaintTension(CuSplint splint)
        {
            Vector2 buckle = splint.Buckle(splint.Current);

            // The arm covers the other side.
            int left = (int)buckle.X + (splint.LeftHand ? 22 : -30);
            for (int y = 0; y <= (int)CuSplint.FullPull; y++)
            {
                float share = y / CuSplint.FullPull;
                bool good = share >= CuSplint.GoodFrom && share <= CuSplint.GoodUntil;
                uint colour = good ? Good : share > CuSplint.GoodUntil ? Tight : Dim;
                bool reached = share <= splint.Tension;
                for (int x = 0; x <= 8; x++)
                {
                    bool rim = x == 0 || x == 8 || y == 0 || y == (int)CuSplint.FullPull;
                    Put(Pixels, left + x, (int)buckle.Y - y, rim ? White : reached || good && x < 3 ? colour : Paper);
                }
            }

            int mark = (int)(buckle.Y - splint.Tension * CuSplint.FullPull);
            for (int x = -4; x <= 12; x++)
            {
                Put(Pixels, left + x, mark, White);
                Put(Pixels, left + x, mark - 1, White);
            }
        }

        private void Band(Vector2 from, Vector2 to, int half)
        {
            Vector2 along = to - from;
            float length = along.Length();
            if (length < 1f)
            {
                return;
            }

            along /= length;
            var side = new Vector2(-along.Y, along.X);
            for (float s = 0f; s <= length; s += 0.5f)
            {
                for (float w = -half; w <= half; w += 0.5f)
                {
                    Vector2 place = from + along * s + side * w;
                    bool dark = Math.Abs(w) > half - 1.2f;
                    bool light = ((int)MathF.Round(s + w) % 4 + 4) % 4 == 0;
                    Put(Pixels, (int)MathF.Round(place.X), (int)MathF.Round(place.Y), dark ? StrapShade : light ? StrapLight : Strap);
                }
            }
        }
    }
}
