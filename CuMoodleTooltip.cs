using System;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CasualtiesUnescaped
{
    /// <summary>Name and description of the moodle under the cursor. A damaged brain garbles it, as in C:U.</summary>
    internal sealed class CuMoodleTooltip
    {
        private const float MaxWidth = 380f;
        private const float Unlimited = 10000f;
        private const float Padding = 12f;
        private const float Border = 2f;
        private const float ScreenMargin = 30f;
        private const string Noise = "#%&?!/=+*$@~^";

        /// <summary>One per C:U background: black to bright red, four greens, blue.</summary>
        private static readonly Color[] MoodColors =
        {
            new Color(0.78f, 0.74f, 0.72f), new Color(0.93f, 0.55f, 0.48f), new Color(1f, 0.38f, 0.32f), new Color(1f, 0.2f, 0.16f), new Color(0.6f, 0.85f, 0.6f),
            new Color(0.5f, 0.95f, 0.5f), new Color(0.4f, 1f, 0.45f), new Color(0.35f, 1f, 0.8f), new Color(0.45f, 0.7f, 1f)
        };

        private readonly RectTransform _root;
        private readonly RectTransform _inner;
        private readonly Image _border;
        private readonly TextMeshProUGUI _text;
        private string _source;
        private int _garble = -1;
        private float _scale;

        internal CuMoodleTooltip(Transform parent)
        {
            _border = NewImage("Tooltip", parent);
            _root = _border.rectTransform;
            _root.pivot = new Vector2(0.5f, 0f);
            Image inside = NewImage("Inside", _root);
            inside.color = new Color(0.04f, 0.04f, 0.045f, 0.96f);
            _inner = inside.rectTransform;

            var holder = new GameObject("Text");
            RectTransform rect = holder.AddComponent<RectTransform>();
            rect.SetParent(_root, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(Padding, Padding);
            rect.offsetMax = new Vector2(-Padding, -Padding);
            _text = holder.AddComponent<TextMeshProUGUI>();
            _text.fontSize = 18f;
            _text.alignment = TextAlignmentOptions.TopLeft;
            _text.color = new Color(0.86f, 0.87f, 0.89f);
            _text.raycastTarget = false;

            // The game's default is one endless line.
            _text.textWrappingMode = TextWrappingModes.Normal;
            _text.overflowMode = TextOverflowModes.Overflow;

            // It garbles itself.
            CuTextScramble.KeepClear(_text);
            _root.gameObject.SetActive(false);
        }

        internal void Hide()
        {
            if (_root != null && _root.gameObject.activeSelf)
            {
                _root.gameObject.SetActive(false);
            }
        }

        /// <param name="above">The point its lower edge sits on, from the bottom centre of the screen.</param>
        /// <param name="garble">How unreadable it is, from <see cref="CuTextScramble.LevelOf"/>.</param>
        internal void Show(CuMoodleEntry entry, Vector2 above, Vector2 screen, int garble)
        {
            if (!_root.gameObject.activeSelf)
            {
                _scale = 0.1f;
                _root.gameObject.SetActive(true);
            }

            string source = Compose(entry);
            if (source != _source || garble != _garble)
            {
                _source = source;
                _garble = garble;
                string text = garble > 0 ? Garble(source, garble * 0.05f) : source;
                // The width first, then the height the text really takes at that width.
                float width = Mathf.Min(MaxWidth, Mathf.Ceil(_text.GetPreferredValues(text, MaxWidth, Unlimited).x) + 2f);
                float height = Mathf.Ceil(_text.GetPreferredValues(text, width, Unlimited).y);
                _root.sizeDelta = new Vector2(width + Padding * 2f, height + Padding * 2f);
                _text.text = text;
            }

            Color color = ColorOf(entry);
            _border.color = new Color(color.r * 0.7f, color.g * 0.7f, color.b * 0.7f, 1f);

            float side = Mathf.Max(0f, screen.x * 0.5f - ScreenMargin - _root.sizeDelta.x * 0.5f);
            float top = Mathf.Max(0f, screen.y - ScreenMargin - _root.sizeDelta.y);
            _root.anchoredPosition = new Vector2(Mathf.Clamp(above.x, -side, side), Mathf.Min(above.y, top));
            _scale = Mathf.Lerp(_scale, 1f, Time.unscaledDeltaTime * 24f);
            _root.localScale = new Vector3(_scale, _scale, 1f);
            _inner.anchorMin = Vector2.zero;
            _inner.anchorMax = Vector2.one;
            _inner.offsetMin = new Vector2(Border, Border);
            _inner.offsetMax = new Vector2(-Border, -Border);
        }

        private static Color ColorOf(CuMoodleEntry entry)
        {
            if (entry.Critical)
            {
                return Color.red;
            }

            return entry.Mood >= 0 && entry.Mood < MoodColors.Length ? MoodColors[entry.Mood] : Color.white;
        }

        private static string Compose(CuMoodleEntry entry)
        {
            Color color = ColorOf(entry);
            string hex = $"{(int)(color.r * 255f):X2}{(int)(color.g * 255f):X2}{(int)(color.b * 255f):X2}";
            string count = entry.Count > 1 ? $" x{entry.Count}" : string.Empty;
            string text = $"<b><color=#{hex}>{entry.Name}{count}</color></b>";
            return string.IsNullOrEmpty(entry.Text) ? text : text + "\n<size=80%>" + entry.Text + "</size>";
        }

        /// <summary>The same letters stay garbled from one frame to the next, and tags are left alone.</summary>
        private static string Garble(string text, float share)
        {
            var result = new StringBuilder(text);
            bool tag = false;
            for (int i = 0; i < text.Length; i++)
            {
                char letter = text[i];
                if (letter == '<')
                {
                    tag = true;
                }

                if (!tag && !char.IsWhiteSpace(letter) && Random(i) < share)
                {
                    result[i] = Noise[(int)(Random(i + 128) * Noise.Length) % Noise.Length];
                }

                if (letter == '>')
                {
                    tag = false;
                }
            }

            return result.ToString();
        }

        private static float Random(int seed)
        {
            double value = Math.Sin(seed * 12.9898 + 78.233) * 43758.5453;
            return (float)(value - Math.Floor(value));
        }

        private static Image NewImage(string name, Transform parent)
        {
            var holder = new GameObject(name);
            RectTransform rect = holder.AddComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0f);
            Image image = holder.AddComponent<Image>();
            image.raycastTarget = false;
            return image;
        }
    }
}
