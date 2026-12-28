using System;
using System.Numerics;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// One small picture that a minigame paints anew every frame
    /// </summary>
    internal abstract class CuPixelArt
    {
        /// <summary>Width and height of the picture.</summary>
        internal const int Size = 300;

        internal const int HandWidth = 200;
        internal const int HandHeight = 420;

        protected const int Middle = Size / 2;
        protected const uint Paper = 0xF50A0A0A;
        protected const uint Skin = 0xFF1B1A1C;
        protected const uint White = 0xFFEBEBEB;
        protected const uint Grey = 0xFF6E6E6E;
        protected const uint Dim = 0xFF464646;
        protected const uint Flesh = 0xFF16107E;
        protected const uint DeepFlesh = 0xFF0B0838;
        protected const uint WetFlesh = 0xFF2C22C8;
        protected const uint Blood = 0xFF120C9A;

        /// <summary>C:U's hand lets a little of what is under it through.</summary>
        private const float HandCovers = 0.82f;

        /// <summary>What never changes. Copied before each painting.</summary>
        protected readonly uint[] Back = new uint[Size * Size];

        /// <summary>The finished picture.</summary>
        internal uint[] Pixels { get; } = new uint[Size * Size];

        protected void Clear()
        {
            Array.Copy(Back, Pixels, Pixels.Length);
        }

        /// <summary>Black with a thin white frame.</summary>
        protected static uint Panel(int x, int y)
        {
            return Math.Min(Math.Min(x, y), Math.Min(Size - 1 - x, Size - 1 - y)) == 0 ? White : Paper;
        }

        /// <param name="picture">Picture of the right hand, <see cref="HandWidth"/> by <see cref="HandHeight"/>.</param>
        /// <param name="grip">The spot in it that is at the hand's place, from the bottom left.</param>
        /// <param name="pain">0 to 100. The hand turns red, as in C:U.</param>
        protected void PaintHand(CuHand hand, uint[] picture, Vector2 grip, bool left, float pain)
        {
            float angle = Math.Clamp(-hand.SideSpeed * 0.02f - hand.Place.X * 0.0012f, -0.35f, 0.35f);
            float cos = MathF.Cos(angle);
            float sin = MathF.Sin(angle);
            float keep = 1f - Math.Clamp(pain, 0f, 100f) * 0.0085f;
            for (int y = 1; y < Size - 1; y++)
            {
                for (int x = 1; x < Size - 1; x++)
                {
                    float dx = x - Middle - hand.Place.X;
                    float dy = y - Middle - hand.Place.Y;
                    float hx = cos * dx + sin * dy;
                    float hy = cos * dy - sin * dx;
                    int sx = (int)MathF.Floor(grip.X + (left ? -hx : hx) + 0.5f);
                    int sy = (int)MathF.Floor(grip.Y + hy + 0.5f);
                    if (sx < 0 || sy < 0 || sx >= HandWidth || sy >= HandHeight)
                    {
                        continue;
                    }

                    uint colour = picture[sy * HandWidth + sx];
                    if (colour >> 24 < 128)
                    {
                        continue;
                    }

                    uint under = Pixels[y * Size + x];
                    uint red = Mix(under & 255, colour & 255, 1f);
                    uint green = Mix(under >> 8 & 255, colour >> 8 & 255, keep);
                    uint blue = Mix(under >> 16 & 255, colour >> 16 & 255, keep);
                    Pixels[y * Size + x] = 0xFF000000 | blue << 16 | green << 8 | red;
                }
            }
        }

        private static uint Mix(uint under, uint over, float keep)
        {
            return (uint)(under * (1f - HandCovers) + over * keep * HandCovers);
        }

        protected void Disc(Vector2 middle, float radius, uint colour)
        {
            int reach = (int)MathF.Ceiling(radius);
            for (int y = -reach; y <= reach; y++)
            {
                for (int x = -reach; x <= reach; x++)
                {
                    if (x * x + y * y <= radius * radius)
                    {
                        Put(Pixels, (int)MathF.Round(middle.X) + x, (int)MathF.Round(middle.Y) + y, colour);
                    }
                }
            }
        }

        protected void Ring(Vector2 middle, float radius, uint colour)
        {
            int parts = Math.Max(16, (int)(radius * 7f));
            for (int i = 0; i < parts; i++)
            {
                float angle = i * MathF.PI * 2f / parts;
                Put(Pixels, (int)MathF.Round(middle.X + MathF.Cos(angle) * radius), (int)MathF.Round(middle.Y + MathF.Sin(angle) * radius), colour);
            }
        }

        protected static void Line(uint[] pixels, Vector2 from, Vector2 to, uint colour)
        {
            int steps = Math.Max(1, (int)MathF.Ceiling(Math.Max(Math.Abs(to.X - from.X), Math.Abs(to.Y - from.Y))));
            for (int i = 0; i <= steps; i++)
            {
                Vector2 place = Vector2.Lerp(from, to, (float)i / steps);
                Put(pixels, (int)MathF.Round(place.X), (int)MathF.Round(place.Y), colour);
            }
        }

        protected static void Put(uint[] pixels, int x, int y, uint colour)
        {
            x += Middle;
            y += Middle;
            if (x > 0 && y > 0 && x < Size - 1 && y < Size - 1)
            {
                pixels[y * Size + x] = colour;
            }
        }

        /// <summary>The same number every time for the same place, 0 to 1.</summary>
        protected static float Hash(int x, int y)
        {
            uint h = (uint)(x * 374761393 + y * 668265263);
            h = (h ^ h >> 13) * 1274126177;
            return ((h ^ h >> 16) & 0xFFFF) / 65535f;
        }
    }
}
