using System;
using System.Collections.Generic;
using EFT.UI.Health;
using Il2CppInterop.Runtime.InteropTypes;
using TMPro;
using UnityEngine;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// Writes this mod's body temperature and blood pressure into the fields the inventory's health screen
    /// already has for them. Tarkov shows its own body there, which knows nothing of this simulation. The gear screen's row has no such fields.
    /// </summary>
    internal sealed class CuHealthReadout
    {
        private const float RefreshInterval = 0.25f;

        /// <summary>No real value, so the game writes its own number again at its next refresh.</summary>
        private const float Forgotten = -12345f;

        // C:U's four steps from worrying to deadly, as the moodles use them.
        private static readonly Color[] Colours = { new Color(0.95f, 0.88f, 0.55f), new Color(1f, 0.68f, 0.28f), new Color(1f, 0.40f, 0.25f), new Color(0.90f, 0.12f, 0.12f) };

        private sealed class Field
        {
            internal HealthParameterPanel Panel;
            internal string OldText;
            internal Color OldColour;
            internal string Written;
        }

        private sealed class Row
        {
            internal Field Temperature;
            internal Field Pressure;
            internal float NextRefresh;
        }

        private readonly Dictionary<IntPtr, Row> _rows = new Dictionary<IntPtr, Row>();

        /// <summary>Call every frame a panel is on screen, after the game's own update.</summary>
        internal void Tick(HealthParametersPanel panel, CuVitalsSystem system, bool wanted)
        {
            if (wanted && system != null && system.IsTracking)
            {
                // Other people's health, and your own outside a raid, use the same panel.
                var shown = panel._health as Il2CppObjectBase;
                wanted = shown != null && shown.Pointer == system.LocalPlayer.ActiveHealthController.Pointer;
            }
            else
            {
                wanted = false;
            }

            bool known = _rows.TryGetValue(panel.Pointer, out Row row);
            if (!wanted)
            {
                if (known)
                {
                    _rows.Remove(panel.Pointer);
                    Restore(row);
                }

                return;
            }

            if (!known)
            {
                row = new Row
                {
                    Temperature = Take(panel._temperature),
                    Pressure = Take(panel._bloodPressure)
                };
                _rows[panel.Pointer] = row;
            }

            // The game may write its own number at any time; only the reading itself is slow.
            bool refresh = Time.unscaledTime >= row.NextRefresh;
            if (refresh)
            {
                row.NextRefresh = Time.unscaledTime + RefreshInterval;
            }

            CuVitals vitals = system.Vitals;
            Write(row.Temperature, refresh, vitals.Temperature, "0.0", "\u00B0C", system.TemperatureTier);
            if (CuUnchipped.On)
            {
                // Nobody feels a number.
                Write(row.Pressure, "?", 0);
            }
            else
            {
                Write(row.Pressure, refresh, vitals.Blood.Pressure, "0", " mmHg", system.PressureTier);
            }
        }

        internal void Dispose()
        {
            foreach (Row row in _rows.Values)
            {
                Restore(row);
            }

            _rows.Clear();
        }

        private static Field Take(HealthParameterPanel panel)
        {
            TMP_Text text = panel == null ? null : panel._currentValue;
            return text == null
                ? null
                : new Field
                {
                    Panel = panel,
                    OldText = text.text,
                    OldColour = text.color
                };
        }

        private static void Write(Field field, bool refresh, float value, string format, string unit, int tier)
        {
            if (field == null || field.Panel == null || field.Panel._currentValue == null)
            {
                return;
            }

            if (refresh || field.Written == null)
            {
                field.Written = value.ToString(format, System.Globalization.CultureInfo.InvariantCulture) + "<size=55%>" + unit + "</size>";
            }

            Write(field, field.Written, tier);
        }

        private static void Write(Field field, string written, int tier)
        {
            if (field == null || field.Panel == null || field.Panel._currentValue == null)
            {
                return;
            }

            field.Written = written;
            TMP_Text text = field.Panel._currentValue;
            if (text.text != field.Written)
            {
                text.text = field.Written;
            }

            Color colour = tier <= 0 ? field.OldColour : Colours[Mathf.Min(tier, Colours.Length) - 1];
            if (text.color != colour)
            {
                text.color = colour;
            }
        }

        private static void Restore(Row row)
        {
            foreach (Field field in new[] { row.Temperature, row.Pressure })
            {
                // Unity's == also catches a screen that is gone.
                if (field == null || field.Panel == null || field.Panel._currentValue == null)
                {
                    continue;
                }

                field.Panel._currentValue.text = field.OldText;
                field.Panel._currentValue.color = field.OldColour;
                field.Panel._cachedCurrentValue = Forgotten;
            }
        }
    }
}
