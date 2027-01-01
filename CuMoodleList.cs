using System;
using System.Collections.Generic;
using CasualtiesUnescaped.Effects;
using EFT;
using EFT.HealthSystem;
using EFT.UI;
using UnityEngine;

namespace CasualtiesUnescaped
{
    /// <summary>One square in the row.</summary>
    internal sealed class CuMoodleEntry
    {
        /// <summary>The effect's type name. A new tier is a new moodle, as in C:U.</summary>
        internal string Key;

        internal string Name;
        internal string Text;

        /// <summary>For this mod's own moodles; the game's bring a sprite.</summary>
        internal string IconFile;

        internal Sprite Icon;

        /// <summary>The picture brings its own coloured square, as Tarkov's do.</summary>
        /// <summary>A second picture that lies over the border, or null.</summary>
        internal string OverFile;

        /// <summary>The same for the square border.</summary>
        internal string OverSquareFile;

        internal int Mood;
        internal int Count = 1;
        internal bool Critical;

        /// <summary>The key that helps against it, or null.</summary>
        internal string Hint;
    }

    /// <summary>
    /// What belongs in the row: this mod's moodles in C:U's order, and between its main and its side moodles
    /// everything Tarkov itself would show, less what one of ours already says.
    /// </summary>
    internal sealed class CuMoodleList
    {
        private const float GameInterval = 0.5f;

        private readonly struct Slot
        {
            internal readonly Type[] Group;

            /// <summary>From this tier on C:U flashes it. 0 is never.</summary>
            internal readonly int CriticalFrom;

            internal Slot(Type[] group, int criticalFrom = 0)
            {
                Group = group;
                CriticalFrom = criticalFrom;
            }
        }

        private static readonly Slot[] Main =
        {
            new Slot(CuGroups.Focused, 1), new Slot(CuGroups.Tachycardia), new Slot(CuGroups.Bradycardia), new Slot(CuGroups.LastStand), new Slot(CuGroups.BrainDamage, 4), new Slot(CuGroups.BrainBleed, 2),
            new Slot(CuGroups.CardiacArrest, 1), new Slot(CuGroups.Arrhythmia, 2), new Slot(CuGroups.Hypotension, 4), new Slot(CuGroups.Breathing, 3),
            new Slot(CuGroups.LungFailure, 1), new Slot(CuGroups.Hemothorax), new Slot(CuGroups.Embolism, 1), new Slot(CuGroups.Hypoxemia), new Slot(CuGroups.Pain, 4),
            new Slot(CuGroups.Shock), new Slot(CuGroups.Opioid, 4), new Slot(CuGroups.Withdrawal, 4), new Slot(CuGroups.Drunkenness, 4), new Slot(CuGroups.Hangover), new Slot(CuGroups.Nicotine, 3),
            new Slot(CuGroups.Stimulated), new Slot(CuGroups.Clotting, 2), new Slot(CuGroups.AdrenalineCrash), new Slot(CuGroups.Obdolbos), new Slot(CuGroups.Hollow),
            new Slot(CuGroups.Sj12), new Slot(CuGroups.Sj6), new Slot(CuGroups.Concussion, 1), new Slot(CuGroups.Consciousness), new Slot(CuGroups.Asleep),
            new Slot(CuGroups.DrugOverdose, 1), new Slot(CuGroups.InternalBleeding, 3), new Slot(CuGroups.Bleeding, 3),
            new Slot(CuGroups.Exertion, 4), new Slot(CuGroups.Spine), new Slot(CuGroups.Ribs), new Slot(CuGroups.Fracture), new Slot(CuGroups.Splinted), new Slot(CuGroups.ArmorTrauma),
            new Slot(CuGroups.Infection), new Slot(CuGroups.Sepsis, 3), new Slot(CuGroups.Fatigue, 4), new Slot(CuGroups.Hunger, 4), new Slot(CuGroups.Overfed),
            new Slot(CuGroups.Thirst, 4), new Slot(CuGroups.Overhydrated, 3), new Slot(CuGroups.Vomiting), new Slot(CuGroups.Sickness, 4), new Slot(CuGroups.Heat, 4),
            new Slot(CuGroups.Cold, 4), new Slot(CuGroups.Depression), new Slot(CuGroups.Happiness), new Slot(CuGroups.AlmostHome), new Slot(CuGroups.ComfortFood),
            new Slot(CuGroups.EyeDebris), new Slot(CuGroups.Hearing), new Slot(CuGroups.Wetness)
        };

        private static readonly Slot[] Side =
        {
            new Slot(CuGroups.Underweight), new Slot(CuGroups.Overweight), new Slot(CuGroups.Trauma), new Slot(CuGroups.Energized), new Slot(CuGroups.BadSleep),
            new Slot(CuGroups.NeuronSickness), new Slot(CuGroups.Amputation), new Slot(CuGroups.Blind), new Slot(CuGroups.Adrenaline)
        };

        /// <summary>Tarkov's effects that one of our moodles replaces while it is shown.</summary>
        private static readonly Dictionary<string, Type[]> Replaced = new Dictionary<string, Type[]>
        {
            ["Bleeding"] = CuGroups.Bleeding,
            ["LightBleeding"] = CuGroups.Bleeding,
            ["HeavyBleeding"] = CuGroups.Bleeding,
            ["Fracture"] = CuGroups.Fracture,
            ["Pain"] = CuGroups.Pain,
            ["Dehydration"] = CuGroups.Thirst,
            ["Exhaustion"] = CuGroups.Hunger,
            ["DestroyedPart"] = CuGroups.Amputation
        };

        private static readonly HashSet<string> OwnNames = BuildOwnNames();

        private readonly List<CuMoodleEntry> _entries = new List<CuMoodleEntry>();
        private readonly List<CuMoodleEntry> _game = new List<CuMoodleEntry>();
        private float _nextGame;
        private bool _gameFailed;

        internal List<CuMoodleEntry> Entries => _entries;

        internal void Reset()
        {
            _entries.Clear();
            _game.Clear();
            _nextGame = 0f;
        }

        internal void Refresh(CuVitalsSystem vitals)
        {
            if (Time.unscaledTime >= _nextGame)
            {
                _nextGame = Time.unscaledTime + GameInterval;
                ReadGame(vitals.LocalPlayer);
            }

            _entries.Clear();
            AddOwn(vitals, Main);
            foreach (CuMoodleEntry entry in _game)
            {
                bool said = Replaced.TryGetValue(entry.Key, out Type[] group)
                            && vitals.ActiveTier(group) != 0;
                if (!said)
                {
                    _entries.Add(entry);
                }
            }

            AddOwn(vitals, Side);
        }

        private void AddOwn(CuVitalsSystem vitals, Slot[] slots)
        {
            foreach (Slot slot in slots)
            {
                int tier = vitals.ActiveTier(slot.Group);
                if (tier == 0)
                {
                    continue;
                }

                Type type = slot.Group[tier - 1];
                if (CuUnchipped.Hides(type.Name))
                {
                    continue;
                }

                CuEffectInfo info = CuEffectCatalog.InfoFor(type);
                if (info == null)
                {
                    continue;
                }

                string hint = slot.Group == CuGroups.Fatigue ? vitals.SleepHint : null;
                _entries.Add(new CuMoodleEntry
                {
                    Hint = hint,
                    Key = type.Name,
                    Name = info.DisplayName,
                    Text = info.Description + Extra(slot.Group, vitals),
                    IconFile = info.IconFile,
                    OverFile = type == typeof(CuCatastrophicBleeding) ? CuEffectCatalog.BleedingOver : null,
                    OverSquareFile = type == typeof(CuCatastrophicBleeding) ? CuEffectCatalog.BleedingOverSquare : null,
                    Count = 1,
                    Mood = CuMoods.For(type.Name),
                    Critical = slot.CriticalFrom > 0 && tier >= slot.CriticalFrom && IsCritical(slot.Group, vitals.Vitals)
                });
            }
        }

        /// <summary>The seconds left, where they matter.</summary>
        private static string Extra(Type[] group, CuVitalsSystem system)
        {
            CuVitals vitals = system.Vitals;
            if (group == CuGroups.ArmorTrauma)
            {
                return (system.ArmorTrauma.HeadWorse ? " Mostly the head." : " Mostly the body.") + (system.ArmorTrauma.Winded ? " The wind is knocked out of you." : "");
            }

            if (group == CuGroups.Ribs || group == CuGroups.Spine)
            {
                float left = group == CuGroups.Ribs ? vitals.Bones.RibsLeft : vitals.Bones.SpineLeft;
                return $" ({TimeSpan.FromSeconds(left):mm\\:ss})";
            }

            if (group == CuGroups.Splinted)
            {
                return $" ({TimeSpan.FromSeconds(vitals.Splints.SecondsLeft(CasualtiesUnescapedPlugin.Settings.SplintMinutes.Value)):mm\\:ss})";
            }

            if (group == CuGroups.BrainBleed && vitals.Skull.Clotted && !CuUnchipped.On)
            {
                return " It has clotted and is easing off.";
            }

            if (group == CuGroups.Blind && !vitals.Regrowth.EyesGone)
            {
                return vitals.Regrowth.LostEye < 0 ? " It was the left one." : " It was the right one.";
            }

            if (group == CuGroups.NeuronSickness)
            {
                return $" ({TimeSpan.FromSeconds(vitals.Regrowth.SickLeft):hh\\:mm\\:ss})";
            }

            if (group == CuGroups.Hangover)
            {
                return $" ({TimeSpan.FromSeconds(vitals.Alcohol.Hangover):mm\\:ss})";
            }

            if (group == CuGroups.Infection && vitals.Antibiotic > 0f)
            {
                return $" Antibiotics are working on it. ({TimeSpan.FromSeconds(vitals.Antibiotic):mm\\:ss})";
            }

            return group == CuGroups.Infection && vitals.Disinfected > 0f ? $" Balm is working on it. ({TimeSpan.FromSeconds(vitals.Disinfected):mm\\:ss})" : "";
        }

        /// <summary>C:U warns about hunger, thirst and sickness only at the very end of their last tier.</summary>
        private static bool IsCritical(Type[] group, CuVitals vitals)
        {
            if (group == CuGroups.Hunger)
            {
                return vitals.Hunger <= 0f;
            }

            if (group == CuGroups.Thirst)
            {
                return vitals.Thirst <= 0f;
            }

            return group != CuGroups.Sickness || vitals.Sickness > 95f;
        }

        /// <summary>
        /// The same steps as the game's own CharacterHealthPanel.UpdateActiveEffects. Its finished list cannot
        /// be used: the panel is closed while the inventory is open.
        /// </summary>
        private void ReadGame(Player player)
        {
            if (_gameFailed || player == null)
            {
                return;
            }

            try
            {
                _game.Clear();
                var icons = EFTHardSettings.Instance.StaticIcons.EffectIcons.EffectIcons;
                var list = new Il2CppSystem.Collections.Generic.List<EffectDescription>();
                foreach (IHealthEffect effect in player.HealthController.GetAllEffects())
                {
                    if (effect == null || !(effect.Active || (effect.Critical && effect.Residual)) || IsOwn(effect.Type?.Name))
                    {
                        continue;
                    }

                    var variations = effect.DisplayableVariations;
                    for (int i = 0; variations != null && i < variations.Length; i++)
                    {
                        if (variations[i] != null)
                        {
                            list.Add(variations[i]);
                        }
                    }
                }

                EffectDescriptionFilter.DoFilter(list, null);
                for (int i = 0; i < list.Count; i++)
                {
                    EffectDescription description = list[i];
                    if (description.Type != null && icons.ContainsKey(description.Type))
                    {
                        AddGame(description, icons[description.Type]);
                    }
                }
            }
            catch (Exception exception)
            {
                _gameFailed = true;
                _game.Clear();
                CasualtiesUnescapedPlugin.LogSource?.LogError($"Casualties Unescaped: reading Tarkov's own effects failed: {exception}");
            }
        }

        /// <summary>True when Tarkov's effects cannot be read. Its own icons must then stay visible.</summary>
        internal bool Broken => _gameFailed;

        private void AddGame(EffectDescription description, Sprite icon)
        {
            string typeName = description.Type.Name;
            string key = PlainName(typeName);
            bool stim = description.BuffType == EffectDescription.EBuffType.Stimulant;
            var lines = new List<string>();
            var buffs = description.Buffs;
            for (int i = 0; buffs != null && i < buffs.Count; i++)
            {
                string line = description.ExactTime ? buffs[i].TimeLeftDisplay : buffs[i].TimeLeftApproximatelyDisplay;
                if (!string.IsNullOrEmpty(line))
                {
                    lines.Add(line);
                }
            }

            if (stim && lines.Count == 0)
            {
                // A stim always reports a good and a bad half, even when one is empty.
                return;
            }

            CuMoodleEntry same = _game.Find(entry => entry.Key == key);
            if (same != null)
            {
                same.Count += stim ? 0 : 1;
                if (stim)
                {
                    same.Text += "\n" + string.Join("\n", lines);
                }

                return;
            }

            string name;
            if (stim)
            {
                name = key.IndexOf("Debuff", StringComparison.OrdinalIgnoreCase) >= 0 ? "Side effects" : "Stimulants";
            }
            else if (lines.Count > 0)
            {
                name = lines[0];
                lines.RemoveAt(0);
            }
            else
            {
                name = key;
            }

            _game.Add(new CuMoodleEntry
            {
                Key = key,
                Name = name,
                Text = string.Join("\n", lines),
                Icon = icon,
                Mood = CuMoods.For(typeName)
            });
        }

        private static bool IsOwn(string typeName)
        {
            return typeName != null && OwnNames.Contains(PlainName(typeName));
        }

        /// <summary>The game describes effects by their interface: "IFracture" is the type "Fracture".</summary>
        private static string PlainName(string typeName)
        {
            return typeName.Length > 1 && typeName[0] == 'I' && char.IsUpper(typeName[1]) ? typeName.Substring(1) : typeName;
        }

        private static HashSet<string> BuildOwnNames()
        {
            var names = new HashSet<string>();
            foreach (Type[] group in CuGroups.All)
            {
                foreach (Type type in group)
                {
                    names.Add(type.Name);
                }
            }

            return names;
        }
    }
}
