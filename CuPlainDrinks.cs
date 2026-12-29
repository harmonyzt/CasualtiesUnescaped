using System;
using System.Collections.Generic;
using BepInEx.Logging;
using EFT.HealthSystem;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// Some drinks also give energy slowly, through a buff. Takes those lines out while the setting is on. They are
    /// changed in place, because running buffs look their lines up by number.
    /// </summary>
    internal sealed class CuPlainDrinks
    {
        private static readonly string[] BuffSets = { "Buffs_drink_juice_army", "Buffs_drink_tarcola" };

        private sealed class Line
        {
            internal EffectsSettings.StimulatorSettings.StimulatorBuffSettings Settings;
            internal float Value;
            internal float Chance;
        }

        private readonly ManualLogSource _log;
        private readonly List<Line> _lines = new List<Line>();
        private bool _done;

        internal CuPlainDrinks(ManualLogSource log)
        {
            _log = log;
        }

        internal void Tick(bool wanted)
        {
            if (wanted == _done)
            {
                return;
            }

            if (!wanted)
            {
                Restore();
                return;
            }

            _done = true;
            try
            {
                var sets = ActiveHealthController.Effect.EffectsSettings?.Stimulator?.Buffs;
                foreach (string name in BuffSets)
                {
                    if (sets == null || !sets.TryGetValue(name, out var lines) || lines == null)
                    {
                        continue;
                    }

                    for (int i = 0; i < lines.Length; i++)
                    {
                        var line = lines[i];
                        if (line == null || line.BuffType != EStimulatorBuffType.EnergyRate || line.Value <= 0f)
                        {
                            continue;
                        }

                        _lines.Add(new Line
                        {
                            Settings = line,
                            Value = line.Value,
                            Chance = line.Chance
                        });
                        line.Value = 0f;
                        line.Chance = 0f;
                    }
                }
            }
            catch (Exception exception)
            {
                _log.LogWarning($"Casualties Unescaped: could not take the slow energy out of drinks: {exception.Message}");
            }
        }

        /// <summary>Safe to call at any time.</summary>
        internal void Restore()
        {
            foreach (Line line in _lines)
            {
                line.Settings.Value = line.Value;
                line.Settings.Chance = line.Chance;
            }

            _lines.Clear();
            _done = false;
        }
    }
}
