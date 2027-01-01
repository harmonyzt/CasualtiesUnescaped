using System;
using System.Collections.Generic;
using CasualtiesUnescaped.Effects;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// "unchipped" run
    /// </summary>
    internal static class CuUnchipped
    {
        private static readonly HashSet<string> Hidden = Build();

        internal static bool On => CasualtiesUnescapedPlugin.Settings?.Unchipped.Value == true;

        /// <param name="typeName">The effect's type, or the interface the game describes it by.</param>
        internal static bool Hides(string typeName)
        {
            if (!On || string.IsNullOrEmpty(typeName))
            {
                return false;
            }

            return Hidden.Contains(typeName) || (typeName[0] == 'I' && Hidden.Contains(typeName.Substring(1)));
        }

        private static HashSet<string> Build()
        {
            var names = new HashSet<string>();
            foreach (Type[] group in new[]
                     {
                         CuGroups.BrainDamage, CuGroups.Clotting, CuGroups.Embolism, CuGroups.Arrhythmia, CuGroups.Hypotension, CuGroups.Hypoxemia, CuGroups.Hemothorax,
                         CuGroups.InternalBleeding, CuGroups.Concussion, CuGroups.Ribs, CuGroups.Spine, CuGroups.Sepsis, CuGroups.NeuronSickness, CuGroups.Opioid, CuGroups.Withdrawal,
                         CuGroups.Stimulated, CuGroups.DrugOverdose, CuGroups.Energized, CuGroups.BadSleep, CuGroups.Adrenaline, CuGroups.AdrenalineCrash, CuGroups.Sj6,

                         // C:U hides only the first stage. Here the whole infection is hidden; you still feel the pain of it.
                         CuGroups.Infection
                     })
            {
                foreach (Type type in group)
                {
                    names.Add(type.Name);
                }
            }

            // The headache before it is felt.
            names.Add(nameof(CuBrainBleed));

            // The worse stages can be seen in a mirror.
            names.Add(nameof(CuSlim));
            names.Add(nameof(CuUnderweight));
            names.Add(nameof(CuChubby));
            names.Add(nameof(CuOverweight));
            return names;
        }
    }
}
