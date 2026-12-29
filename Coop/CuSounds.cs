using System;

namespace CasualtiesUnescaped.Coop
{
    /// <summary>
    /// The sounds a body makes, which others can hear
    /// </summary>
    internal static class CuSounds
    {
        internal static readonly string[] Shared =
        {
            "vomit1.ogg", "vomit2.ogg", "bodyFall1.ogg", "bodyFall2.ogg", "bodyFall3.ogg", "bodyFall4.ogg", "bodyFall5.ogg", "BoneBreak1.ogg", "BoneBreak2.ogg",
            "BoneBreak3.ogg", "dislocation.ogg", "glass.ogg", "glassshard.ogg", "stretch.ogg"
        };

        internal static int IndexOf(string file)
        {
            return Array.IndexOf(Shared, file);
        }

        /// <summary>Comes from the mouth, not from the body.</summary>
        internal static bool FromMouth(int index)
        {
            return index < 4 || index == Shared.Length - 1;
        }
    }
}
