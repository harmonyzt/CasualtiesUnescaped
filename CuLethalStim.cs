using System;
using BepInEx.Logging;
using EFT.HealthSystem;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// One in three Obdolbos kills on the spot in Tarkov: a health rate of -600. The hollow roll takes its place, so that
    /// line does nothing during a raid. It is changed in place, because running stims look their lines up by number.
    /// </summary>
    internal sealed class CuLethalStim
    {
        private const string BuffSet = "Buffs_Obdolbos";

        /// <summary>A health rate this bad is meant to kill. The next worst in the game is far from it.</summary>
        private const float Lethal = -100f;

        private readonly ManualLogSource _log;
        private EffectsSettings.StimulatorSettings.StimulatorBuffSettings _line;
        private float _value;
        private float _chance;
        private bool _failed;

        internal CuLethalStim(ManualLogSource log)
        {
            _log = log;
        }

        internal void Disarm()
        {
            if (_line != null || _failed)
            {
                return;
            }

            try
            {
                var sets = ActiveHealthController.Effect.EffectsSettings?.Stimulator?.Buffs;
                if (sets == null || !sets.TryGetValue(BuffSet, out var lines) || lines == null)
                {
                    throw new InvalidOperationException("no buff set " + BuffSet);
                }

                for (int i = 0; i < lines.Length; i++)
                {
                    var line = lines[i];
                    if (line != null && line.BuffType == EStimulatorBuffType.HealthRate && line.Value <= Lethal)
                    {
                        _value = line.Value;
                        _chance = line.Chance;
                        line.Value = 0f;
                        line.Chance = 0f;
                        _line = line;
                        _log.LogInfo($"Casualties Unescaped: Obdolbos no longer kills outright (was {_value:0} at {_chance:P0}).");
                        return;
                    }
                }

                // Another mod may have taken it out already.
                _failed = true;
                _log.LogInfo("Casualties Unescaped: Obdolbos has no lethal outcome here, nothing to replace.");
            }
            catch (Exception exception)
            {
                _failed = true;
                _log.LogWarning($"Casualties Unescaped: could not take the instant death out of Obdolbos: {exception.Message}");
            }
        }

        /// <summary>Safe to call at any time.</summary>
        internal void Restore()
        {
            _failed = false;
            if (_line == null)
            {
                return;
            }

            _line.Value = _value;
            _line.Chance = _chance;
            _line = null;
        }
    }
}
