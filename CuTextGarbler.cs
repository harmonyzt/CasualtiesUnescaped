using System.Runtime.InteropServices;

namespace CasualtiesUnescaped
{
    /// <summary>One character of a parsed label. Same layout as TMP_Text.TextProcessingElement.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct CuTextElement
    {
        internal int Type;
        internal uint Unicode;
        internal int StringIndex;
        internal int Length;
    }

    /// <summary>C:U's DistortStr on TextMeshPro's parsed characters: no strings, no garbage.</summary>
    internal static class CuTextGarbler
    {
        /// <summary>A "&lt;" without its "&gt;" this close, or without a name, is a plain character, not a tag.</summary>
        private const int LongestTag = 128;

        /// <summary>
        /// Swaps a share of the letters for noise. The same letters stay swapped from one call to the next, and a
        /// bigger share only adds to them. Tags, spaces, line breaks and icon characters are left alone.
        /// </summary>
        internal static unsafe void Garble(CuTextElement* text, int count, uint seed, float share, uint[] noise)
        {
            uint limit = share >= 1f ? uint.MaxValue : (uint)(share * uint.MaxValue);
            for (int i = 0; i < count; i++)
            {
                uint letter = text[i].Unicode;
                if (letter == 0)
                {
                    return;
                }

                if (letter == '<' && i + 1 < count && StartsTag(text[i + 1].Unicode))
                {
                    int end = TagEnd(text, i, count);
                    if (end > 0)
                    {
                        i = end;
                        continue;
                    }
                }

                uint random = Hash(seed + (uint)i);
                if (random < limit && IsVisible(letter))
                {
                    text[i].Unicode = noise[Hash(random) % (uint)noise.Length];
                }
            }
        }

        private static bool StartsTag(uint letter)
        {
            return letter == '/' || letter == '#' || (letter | 32) - 'a' < 26u;
        }

        private static unsafe int TagEnd(CuTextElement* text, int start, int count)
        {
            int last = count - start > LongestTag ? start + LongestTag : count;
            for (int i = start + 1; i < last; i++)
            {
                uint letter = text[i].Unicode;
                if (letter == '>')
                {
                    return i;
                }

                if (letter == '<' || letter == 0)
                {
                    return -1;
                }
            }

            return -1;
        }

        private static bool IsVisible(uint letter)
        {
            return letter > 32 && letter != 0xA0 && letter != 0xAD && (letter < 0x2000 || letter > 0x206F) && letter != 0x3000 && letter < 0xE000;
        }

        private static uint Hash(uint value)
        {
            value = (value ^ (value >> 16)) * 0x7FEB352Du;
            value = (value ^ (value >> 15)) * 0x846CA68Bu;
            return value ^ (value >> 16);
        }
    }
}
