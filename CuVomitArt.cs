using System;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// Draws the vomit textures
    /// </summary>
    internal static class CuVomitArt
    {
        /// <summary>Average radius of the main blob</summary>
        internal const float MainRadius = 0.55f;

        private struct Blob
        {
            internal float X, Y, Radius, R, G, B;
        }

        /// <returns>RGBA, size * size * 4 bytes.</returns>
        internal static byte[] Puddle(int size, int seed, bool blood)
        {
            var random = new Random(seed);
            float Next(float from, float to) => from + (to - from) * (float)random.NextDouble();

            var waves = new float[7];
            var phases = new float[7];
            for (int i = 0; i < waves.Length; i++)
            {
                waves[i] = Next(0.4f, 1f) * 0.17f / (1f + i * 0.45f);
                phases[i] = Next(0f, MathF.PI * 2f);
            }

            var drops = new Blob[22];
            for (int i = 0; i < drops.Length; i++)
            {
                float radius = i < 5 ? Next(0.05f, 0.085f) : Next(0.014f, 0.045f);
                float away = Next(0.60f, 0.95f - radius);
                float angle = Next(0f, MathF.PI * 2f);
                drops[i] = new Blob
                {
                    X = MathF.Cos(angle) * away,
                    Y = MathF.Sin(angle) * away,
                    Radius = radius
                };
            }

            // Bits of food, or darker clots in blood.
            var bits = new Blob[blood ? 16 : 46];
            for (int i = 0; i < bits.Length; i++)
            {
                float away = MathF.Sqrt(Next(0f, 1f)) * 0.52f;
                float angle = Next(0f, MathF.PI * 2f);
                bool pale = Next(0f, 1f) < 0.55f;
                bits[i] = new Blob
                {
                    X = MathF.Cos(angle) * away,
                    Y = MathF.Sin(angle) * away,
                    Radius = blood ? Next(0.02f, 0.06f) : Next(0.012f, 0.036f),
                    R = blood ? 0.12f : pale ? 0.55f : 0.33f,
                    G = blood ? 0.004f : pale ? 0.45f : 0.24f,
                    B = blood ? 0.006f : pale ? 0.24f : 0.10f
                };
            }

            var pixels = new byte[size * size * 4];
            for (int py = 0; py < size; py++)
            {
                for (int px = 0; px < size; px++)
                {
                    float flatX = (px + 0.5f) / size * 2f - 1f;
                    float flatY = (py + 0.5f) / size * 2f - 1f;

                    // Bends everything a little, or the drops would be perfect circles
                    float x = flatX + (Noise(flatX * 9f, flatY * 9f, seed + 3) - 0.5f) * 0.07f + (Noise(flatX * 26f, flatY * 26f, seed + 4) - 0.5f) * 0.03f;
                    float y = flatY + (Noise(flatX * 9f, flatY * 9f, seed + 5) - 0.5f) * 0.07f + (Noise(flatX * 26f, flatY * 26f, seed + 6) - 0.5f) * 0.03f;
                    float distance = MathF.Sqrt(x * x + y * y);
                    float angle = MathF.Atan2(y, x);
                    float edge = MainRadius;
                    for (int i = 0; i < waves.Length; i++)
                    {
                        edge += MainRadius * waves[i] * MathF.Sin(angle * (i + 2) + phases[i]);
                    }

                    float height = Height(distance, edge);
                    foreach (Blob drop in drops)
                    {
                        height = MathF.Max(height, Height(Distance(x - drop.X, y - drop.Y), drop.Radius));
                    }

                    // Nothing may touch the border: the texture is not repeated there.
                    height *= Math.Clamp((1f - MathF.Max(MathF.Abs(flatX), MathF.Abs(flatY))) * 25f, 0f, 1f);

                    float cloud = Noise(x * 5f, y * 5f, seed) * 0.6f + Noise(x * 14f, y * 14f, seed + 7) * 0.4f;
                    Base(blood, cloud, out float r, out float g, out float b);
                    foreach (Blob bit in bits)
                    {
                        float away = Distance(x - bit.X, y - bit.Y);
                        if (away < bit.Radius)
                        {
                            float share = Math.Clamp((bit.Radius - away) / bit.Radius * 3f, 0f, 1f) * (blood ? 0.6f : 0.9f);
                            r += (bit.R - r) * share;
                            g += (bit.G - g) * share;
                            b += (bit.B - b) * share;
                        }
                    }

                    // A thin film is lighter for blood, and dirtier for food
                    float rim = 1f - Math.Clamp((height - 0.5f) * 6f, 0f, 1f);
                    float tone = blood ? 1f + rim * 0.25f : 1f - rim * 0.3f;
                    Write(pixels, (py * size + px) * 4, r * tone, g * tone, b * tone, height);
                }
            }

            return pixels;
        }

        /// <summary>Two by two single drops for the stream, each in another shade.</summary>
        internal static byte[] Drops(int size, int seed, bool blood)
        {
            var random = new Random(seed);
            var pixels = new byte[size * size * 4];
            int half = size / 2;
            for (int cell = 0; cell < 4; cell++)
            {
                float phase = (float)random.NextDouble() * 6.28f;
                float shade = 0.15f + cell * 0.23f;
                bool bit = !blood && cell == 3;
                for (int py = 0; py < half; py++)
                {
                    for (int px = 0; px < half; px++)
                    {
                        float x = (px + 0.5f) / half * 2f - 1f;
                        float y = (py + 0.5f) / half * 2f - 1f;
                        float angle = MathF.Atan2(y, x);
                        float edge = 0.72f + 0.09f * MathF.Sin(angle * 2f + phase) + 0.06f * MathF.Sin(angle * 5f + phase * 2f);
                        float height = Height(MathF.Sqrt(x * x + y * y), edge);
                        Base(blood, shade, out float r, out float g, out float b);
                        if (bit)
                        {
                            r = 0.52f;
                            g = 0.42f;
                            b = 0.22f;
                        }

                        int row = py + (cell / 2) * half;
                        int column = px + (cell % 2) * half;
                        Write(pixels, (row * size + column) * 4, r, g, b, height);
                    }
                }
            }

            return pixels;
        }

        private static void Base(bool blood, float cloud, out float r, out float g, out float b)
        {
            // From the darker to the lighter shade.
            r = blood ? 0.17f + 0.17f * cloud : 0.29f + 0.20f * cloud;
            g = blood ? 0.006f + 0.016f * cloud : 0.30f + 0.16f * cloud;
            b = blood ? 0.008f + 0.014f * cloud : 0.07f + 0.08f * cloud;
        }

        private static float Height(float distance, float radius)
        {
            return Math.Clamp(0.5f + 0.5f * (radius - distance) / radius, 0f, 1f);
        }

        private static float Distance(float x, float y)
        {
            return MathF.Sqrt(x * x + y * y);
        }

        private static float Noise(float x, float y, int seed)
        {
            int cellX = (int)MathF.Floor(x);
            int cellY = (int)MathF.Floor(y);
            float fx = x - cellX;
            float fy = y - cellY;
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);
            float low = Hash(cellX, cellY, seed) * (1f - fx) + Hash(cellX + 1, cellY, seed) * fx;
            float high = Hash(cellX, cellY + 1, seed) * (1f - fx) + Hash(cellX + 1, cellY + 1, seed) * fx;
            return low * (1f - fy) + high * fy;
        }

        private static float Hash(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1274126177);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xFFFF) / 65535f;
            }
        }

        private static void Write(byte[] pixels, int at, float r, float g, float b, float height)
        {
            pixels[at] = (byte)(Math.Clamp(r, 0f, 1f) * 255f);
            pixels[at + 1] = (byte)(Math.Clamp(g, 0f, 1f) * 255f);
            pixels[at + 2] = (byte)(Math.Clamp(b, 0f, 1f) * 255f);
            pixels[at + 3] = (byte)(height * 255f);
        }
    }
}
