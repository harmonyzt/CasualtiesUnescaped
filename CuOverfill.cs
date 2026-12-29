using System;
using System.Collections.Generic;
using EFT.UI.Health;
using Il2CppInterop.Runtime.InteropTypes;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// Shows what you ate and drank past full next to Tarkov's energy and hydration, as in "100/100 +15".
    /// The number is a label of its own: the game's texts are never changed, so other mods can read and
    /// write them, and hiding the label puts everything back.
    /// </summary>
    internal sealed class CuOverfill
    {
        private const string LabelName = "CU_Overfill";
        private const float RefreshInterval = 0.25f;
        private const float SizeOfNumber = 0.85f;
        private static readonly Color ExtraColor = new Color(1f, 0.76f, 0.28f);

        private sealed class Row
        {
            internal TextMeshProUGUI Energy;
            internal TextMeshProUGUI Hydration;
            internal float NextRefresh;
        }

        private readonly Dictionary<IntPtr, Row> _rows = new Dictionary<IntPtr, Row>();
        private readonly List<Rect> _taken = new List<Rect>();

        internal void Tick(HealthParametersPanel panel)
        {
            float energy = 0f;
            float hydration = 0f;
            CuVitalsSystem system = CasualtiesUnescapedPlugin.Vitals;
            if (system != null && system.IsTracking)
            {
                // Other people's health, and your own outside a raid, use the same panel.
                var shown = panel._health as Il2CppObjectBase;
                if (shown != null && shown.Pointer == system.LocalPlayer.ActiveHealthController.Pointer)
                {
                    energy = system.Vitals.ExtraEnergy;
                    hydration = system.Vitals.ExtraHydration;
                }
            }

            string energyText = Format(energy);
            string hydrationText = Format(hydration);
            if (!_rows.TryGetValue(panel.Pointer, out Row row))
            {
                if (energyText == null && hydrationText == null)
                {
                    return;
                }

                row = new Row();
                _rows[panel.Pointer] = row;
            }

            // Hiding is immediate. The rest follows the game's own slow refresh.
            if (energyText != null || hydrationText != null)
            {
                if (Time.unscaledTime < row.NextRefresh)
                {
                    return;
                }

                row.NextRefresh = Time.unscaledTime + RefreshInterval;
            }

            Show(panel, panel._energy, ref row.Energy, energyText);
            Show(panel, panel._hydration, ref row.Hydration, hydrationText);
            if (energyText == null && hydrationText == null)
            {
                _rows.Remove(panel.Pointer);
                Destroy(row);
            }
        }

        internal void Dispose()
        {
            foreach (Row row in _rows.Values)
            {
                Destroy(row);
            }

            _rows.Clear();
        }

        private static void Destroy(Row row)
        {
            if (row.Energy != null)
            {
                UnityEngine.Object.Destroy(row.Energy.gameObject);
            }

            if (row.Hydration != null)
            {
                UnityEngine.Object.Destroy(row.Hydration.gameObject);
            }
        }

        private static string Format(float extra)
        {
            return extra > 0.01f ? "+" + Mathf.Max(1, Mathf.RoundToInt(extra)) : null;
        }

        private void Show(HealthParametersPanel panel, HealthParameterPanel parameter, ref TextMeshProUGUI label, string text)
        {
            TMP_Text number = parameter == null ? null : LastText(parameter);
            if (text == null || number == null)
            {
                if (label != null)
                {
                    label.gameObject.SetActive(false);
                }

                return;
            }

            if (label == null)
            {
                label = Create(number.transform);
            }

            // The panel's font size can depend on the screen, and its text on what the game shows right now.
            label.gameObject.SetActive(true);
            label.font = number.font;
            label.fontSharedMaterial = number.fontSharedMaterial;
            label.fontSize = number.fontSize * SizeOfNumber;
            label.text = text;
            Place(panel, number, label);
        }

        /// <summary>The "/100" where the panel shows it, otherwise the value itself.</summary>
        private static TMP_Text LastText(HealthParameterPanel parameter)
        {
            return IsShown(parameter._maxValue) ? parameter._maxValue : IsShown(parameter._currentValue) ? parameter._currentValue : null;
        }

        private static bool IsShown(TMP_Text text)
        {
            return text != null && text.isActiveAndEnabled && !string.IsNullOrEmpty(text.text);
        }

        private static TextMeshProUGUI Create(Transform parent)
        {
            var holder = new GameObject(LabelName);
            RectTransform rect = holder.AddComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            holder.AddComponent<LayoutElement>().ignoreLayout = true;
            TextMeshProUGUI label = holder.AddComponent<TextMeshProUGUI>();
            label.color = ExtraColor;
            label.alignment = TextAlignmentOptions.Center;
            label.enableWordWrapping = false;
            label.overflowMode = TextOverflowModes.Overflow;
            label.raycastTarget = false;
            return label;
        }

        /// <summary>
        /// Right behind the number if nothing is there, otherwise above or below its end. The gear and the
        /// health screen space the same parts differently, and the rate arrows come and go.
        /// </summary>
        private void Place(HealthParametersPanel panel, TMP_Text number, TextMeshProUGUI label)
        {
            Transform space = panel.transform;
            Transform owner = number.transform;
            number.ForceMeshUpdate();
            Bounds bounds = number.textBounds;
            Vector2 size = label.GetPreferredValues(label.text);
            float gap = label.fontSize * 0.25f;

            CollectTaken(panel, space);
            var middle = new Vector2(bounds.max.x + gap + size.x * 0.5f, bounds.center.y);
            float end = bounds.max.x - size.x * 0.5f;
            float step = (bounds.size.y + size.y) * 0.5f;
            Vector2 chosen = middle;
            foreach (Vector2 candidate in new[] { middle, new Vector2(end, bounds.center.y + step), new Vector2(end, bounds.center.y - step) })
            {
                if (IsFree(ToSpace(owner, space, new Rect(candidate - size * 0.5f, size))))
                {
                    chosen = candidate;
                    break;
                }
            }

            RectTransform rect = label.rectTransform;
            rect.sizeDelta = size;
            rect.localPosition = new Vector3(chosen.x, chosen.y, 0f);
        }

        private void CollectTaken(HealthParametersPanel panel, Transform space)
        {
            _taken.Clear();
            foreach (HealthParameterPanel other in new[]
                     {
                         panel._overallHealth, panel._energy, panel._hydration, panel._temperature, panel._weight, panel._bloodPressure, panel._poisoning, panel._radiation
                     })
            {
                if (other == null || !other.isActiveAndEnabled)
                {
                    continue;
                }

                AddText(other._currentValue, space);
                AddText(other._maxValue, space);
                AddImage(other._icon, space);
                BuffableHealthParameterPanel buffable = other.TryCast<BuffableHealthParameterPanel>();
                if (buffable != null)
                {
                    AddText(buffable._buffValue, space);
                    AddImage(buffable._upBuffArrow, space);
                    AddImage(buffable._downBuffArrow, space);
                }
            }
        }

        private void AddText(TMP_Text text, Transform space)
        {
            if (IsShown(text))
            {
                Bounds bounds = text.textBounds;
                _taken.Add(ToSpace(text.transform, space, new Rect(bounds.min, bounds.size)));
            }
        }

        private void AddImage(Image image, Transform space)
        {
            if (image != null && image.isActiveAndEnabled)
            {
                _taken.Add(ToSpace(image.transform, space, image.rectTransform.rect));
            }
        }

        private bool IsFree(Rect wanted)
        {
            foreach (Rect rect in _taken)
            {
                // Letters never fill their box, so a touching edge is fine.
                float width = Mathf.Min(wanted.xMax, rect.xMax) - Mathf.Max(wanted.xMin, rect.xMin);
                float height = Mathf.Min(wanted.yMax, rect.yMax) - Mathf.Max(wanted.yMin, rect.yMin);
                if (width > 1f && height > wanted.height * 0.2f)
                {
                    return false;
                }
            }

            return true;
        }

        private static Rect ToSpace(Transform from, Transform to, Rect rect)
        {
            Vector2 min = to.InverseTransformPoint(from.TransformPoint(new Vector3(rect.xMin, rect.yMin, 0f)));
            Vector2 max = to.InverseTransformPoint(from.TransformPoint(new Vector3(rect.xMax, rect.yMax, 0f)));
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }
    }
}
