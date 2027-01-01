using System;
using System.Collections.Generic;

namespace CasualtiesUnescaped.Effects
{
    /// <summary>
    /// How bad or good an effect is, as an index into C:U's backgrounds:
    /// 0 to 3 bad (mild to worst), 4 to 7 good (mild to best), 8 special.
    /// </summary>
    internal static class CuMoods
    {
        private static readonly Dictionary<string, int> Own = new Dictionary<string, int>();

        /// <summary>
        /// The game's own effects and other mods', matched on a part of the type name. The first
        /// match wins, so longer names come before the shorter ones they contain.
        /// </summary>
        private static readonly (string Part, int Mood)[] Others =
        {
            ("painkiller", 5), ("musclepain", 1), ("pain", 1), ("heavybleeding", 2), ("lightbleeding", 1), ("bleeding", 1), ("wound", 0), ("fracture", 2), ("destroyed", 3),
            ("overencumbered", 2), ("encumbered", 0), ("dehydration", 2), ("exhaustion", 2), ("fatigue", 1), ("intoxication", 2), ("toxin", 2), ("poison", 2),
            ("radexposure", 2), ("infection", 2), ("contusion", 1), ("concussion", 1), ("stun", 1), ("flash", 1), ("tremor", 0), ("tunnelvision", 0), ("teargasstrong", 2),
            ("teargas", 1), ("misfire", 1), ("hearing", 1), ("panic", 1), ("frostbite", 2), ("temperature", 1), ("regeneration", 5), ("berserk", 5), ("immunity", 5),
            ("debuff", 1), ("stimulator", 5), ("buff", 5)
        };

        static CuMoods()
        {
            foreach (Type[] group in CuGroups.All)
            {
                for (int i = 0; i < group.Length; i++)
                {
                    Own[group[i].Name] = Math.Min(i, 3);
                }
            }

            Good(CuGroups.Happiness);
            Good(CuGroups.Overfed);

            // C:U starts these chains one step up.
            Shift(CuGroups.Sepsis, 1);
            Shift(CuGroups.Arrhythmia, 1);
            Own[nameof(CuCardiacArrest)] = 3;
            Own[nameof(CuFocused)] = 0;
            Own[nameof(CuStimulated)] = 6;
            Own[nameof(CuEnergized)] = 5;
            Own[nameof(CuDrugOverdose)] = 3;
            Own[nameof(CuShock)] = 3;
            Own[nameof(CuAdrenalineCrash)] = 2;
            Own[nameof(CuObdolbosGood)] = 6;
            Own[nameof(CuObdolbosBad)] = 2;
            Own[nameof(CuHollow)] = 0;
            Own[nameof(CuSj12Chills)] = 1;
            Own[nameof(CuSj12Overheating)] = 1;
            Own[nameof(CuThickBlood)] = 1;
            Own[nameof(CuStroke)] = 3;
            Own[nameof(CuPulmonaryEmbolism)] = 3;
            Own[nameof(CuSj6Craving)] = 0;
            Own[nameof(CuSj6Withdrawal)] = 2;
            Own[nameof(CuRespiratoryArrest)] = 3;
            Own[nameof(CuVomiting)] = 2;
            Own[nameof(CuNeuronSickness)] = 0;
            Own[nameof(CuBlind)] = 3;
            Own[nameof(CuHalfBlind)] = 2;
            Own[nameof(CuBrokenRibs)] = 2;
            Own[nameof(CuBrokenSpine)] = 3;
            Own[nameof(CuSplittingHeadache)] = 2;
            Own[nameof(CuBrainBleed)] = 3;

            // Its picture has a background of its own.
            Own[nameof(CuArterialBleeding)] = -1;
            Own[nameof(CuLastStand)] = 8;
            Own[nameof(CuConfused)] = 0;
            Own[nameof(CuVeryConfused)] = 1;
            Own[nameof(CuFainting)] = 2;
            Own[nameof(CuIncapacitated)] = 3;
            Own[nameof(CuUnconscious)] = 3;
            Own[nameof(CuAsleep)] = 4;
            Own[nameof(CuBadSleep)] = 1;
            Own[nameof(CuOverhydrated)] = 1;
            Own[nameof(CuWaterIntoxication)] = 3;
            Own[nameof(CuAmputated)] = 3;
            Own[nameof(CuFracturedBone)] = 3;
            Own[nameof(CuSplinted)] = 1;
            Own[nameof(CuFoamSplinted)] = 1;
            Own[nameof(CuConcussed)] = 3;
            Own[nameof(CuHemothorax)] = 1;
            Own[nameof(CuLungFailure)] = 3;
            Own[nameof(CuAlmostHome)] = 5;
            Own[nameof(CuComfortFood)] = 4;
            Own[nameof(CuHangover)] = 1;
            Own[nameof(CuNicotineBuzz)] = 4;
            Own[nameof(CuLightheaded)] = 1;
            Own[nameof(CuNicotinePoisoning)] = 3;
        }

        /// <summary>Returns -1 when nothing is known about the effect.</summary>
        internal static int For(string typeName)
        {
            if (string.IsNullOrEmpty(typeName))
            {
                return -1;
            }

            if (Own.TryGetValue(typeName, out int mood) || (typeName[0] == 'I' && Own.TryGetValue(typeName.Substring(1), out mood)))
            {
                return mood;
            }

            foreach ((string part, int value) in Others)
            {
                if (typeName.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return value;
                }
            }

            return -1;
        }

        private static void Good(Type[] group)
        {
            for (int i = 0; i < group.Length; i++)
            {
                Own[group[i].Name] = 4 + i;
            }
        }

        private static void Shift(Type[] group, int by)
        {
            for (int i = 0; i < group.Length; i++)
            {
                Own[group[i].Name] = Math.Min(i + by, 3);
            }
        }
    }
}
