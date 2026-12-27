using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// One square of the moodle row with its movement: dropping in, and bobbing with a red glow while critical.
    /// All of it is C:U's Moodle.Update. EFTEffectManager's severity animation has no place here: it jumps too.
    /// </summary>
    internal sealed class CuMoodleIcon
    {
        /// <summary>Outer side of the frame, the same for every icon.</summary>
        internal const float Size = 44f;

        private const float FrameWidth = 2f;
        private static readonly Color FrameColor = new Color(0.5f, 0.5f, 0.5f);

        private const float SettleSpeed = 12f;
        private const float DropHeight = 60f;
        private const float DropScale = 2.5f;
        private const float HiddenSeconds = 0.5f;

        // This mod's icons are drawn on a canvas of 24 by 22 with room for a border around them.
        private const float OwnIconSize = 46f;

        // C:U's glow is 20 by 120 pixels on a square 22 high, centred on it. Its lower half is empty.
        private const float GlowWidth = Size * 20f / 22f;
        private const float GlowHeight = Size * 120f / 22f;

        private readonly GameObject _object;
        private readonly RectTransform _rect;
        private readonly Image _frame;
        private readonly Image _background;
        private readonly Image _glyph;
        private readonly Image _glow;
        private readonly TextMeshProUGUI _count;

        // The key cap over the top right corner. It stays inside the gap to the next icon.
        private const float CapHeight = 18f;
        private const float CapOverhang = 5f;
        private readonly Image _cap;
        private readonly Image _capInside;
        private readonly TextMeshProUGUI _key;
        private string _shownHint;

        private Vector2 _place;
        private bool _placed;
        private float _lift = DropHeight;
        private float _scale = DropScale;
        private float _hidden = HiddenSeconds;
        private float _inside = Size - FrameWidth * 2f;
        private bool _own = true;
        private int _shownCount = 1;

        internal CuMoodleEntry Entry { get; private set; }

        internal RectTransform Rect => _rect;

        /// <summary>Where it belongs in the row, without the bobbing.</summary>
        internal Vector2 Place => _place;

        internal CuMoodleIcon(Transform parent, Sprite glow)
        {
            _frame = NewImage("Moodle", parent, new Vector2(Size, Size), null);
            _object = _frame.gameObject;
            _rect = _frame.rectTransform;

            _background = NewImage("Background", _rect, new Vector2(_inside, _inside), null);

            // Nothing of the icon may lie on the frame or outside it.
            _background.gameObject.AddComponent<RectMask2D>();
            _glyph = NewImage("Icon", _background.rectTransform, new Vector2(OwnIconSize, OwnIconSize), null);
            _glyph.preserveAspect = true;

            _glow = NewImage("Glow", _rect, new Vector2(GlowWidth, GlowHeight), glow);
            _glow.enabled = false;

            var holder = new GameObject("Count");
            RectTransform rect = holder.AddComponent<RectTransform>();
            rect.SetParent(_rect, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(Size - 6f, Size - 2f);
            _count = holder.AddComponent<TextMeshProUGUI>();
            _count.fontSize = 16f;
            _count.alignment = TextAlignmentOptions.BottomRight;
            _count.color = Color.white;
            _count.raycastTarget = false;
            _count.text = string.Empty;

            _cap = NewImage("Key", _rect, new Vector2(CapHeight, CapHeight), null);
            RectTransform cap = _cap.rectTransform;
            cap.anchorMin = cap.anchorMax = cap.pivot = Vector2.one;
            cap.anchoredPosition = new Vector2(CapOverhang, CapOverhang);
            _capInside = NewImage("Inside", cap, Vector2.zero, null);
            Fill(_capInside.rectTransform, 1.5f);
            var label = new GameObject("Label");
            RectTransform labelRect = label.AddComponent<RectTransform>();
            labelRect.SetParent(cap, false);
            Fill(labelRect, 0f);
            _key = label.AddComponent<TextMeshProUGUI>();
            _key.fontSize = 13f;
            _key.alignment = TextAlignmentOptions.Center;
            _key.textWrappingMode = TextWrappingModes.NoWrap;
            _key.raycastTarget = false;
            _cap.gameObject.SetActive(false);
        }

        private static void Fill(RectTransform rect, float border)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(border, border);
            rect.offsetMax = new Vector2(-border, -border);
        }

        private void ShowHint(string hint)
        {
            if (hint == _shownHint)
            {
                return;
            }

            _shownHint = hint;
            _cap.gameObject.SetActive(hint != null);
            if (hint != null)
            {
                _key.text = hint;
                float width = Mathf.Max(CapHeight, Mathf.Ceil(_key.GetPreferredValues(hint).x) + 8f);
                _cap.rectTransform.sizeDelta = new Vector2(width, CapHeight);
            }
        }

        internal void Show(CuMoodleEntry entry, Sprite background, Sprite icon)
        {
            Entry = entry;
            _background.sprite = background;
            _glyph.sprite = icon;

            // Tarkov's pictures bring their own coloured square, which fills the frame.
            _own = entry.Icon == null && !entry.FillsFrame;
            _glyph.preserveAspect = _own;
            FitGlyph();
            ShowHint(entry.Hint);
            if (_shownCount != entry.Count)
            {
                _shownCount = entry.Count;
                _count.text = entry.Count > 1 ? entry.Count.ToString() : string.Empty;
            }
        }

        /// <param name="pixels">Screen pixels per unit of the row.</param>
        internal void Tick(Vector2 place, float pixels)
        {
            FitFrame(pixels);
            float step = Time.unscaledDeltaTime * SettleSpeed;
            _place = _placed ? Vector2.Lerp(_place, place, step) : place;
            _placed = true;

            bool critical = Entry.Critical;
            _lift = Mathf.Lerp(_lift, critical ? Mathf.Sin(Time.unscaledTime * 6f) * 4f : 0f, step);
            _scale = Mathf.Lerp(_scale, 1f, step);
            _hidden = Mathf.Max(0f, _hidden - Time.unscaledDeltaTime);

            var color = new Color(1f, 1f, 1f, Mathf.Clamp01(1f - _hidden * 2f));
            _background.color = _background.sprite == null ? new Color(0.12f, 0.12f, 0.12f, color.a) : color;
            _frame.color = new Color(FrameColor.r, FrameColor.g, FrameColor.b, color.a);
            _glyph.enabled = _glyph.sprite != null;
            _glyph.color = color;
            _cap.color = new Color(0.8f, 0.8f, 0.8f, color.a);
            _capInside.color = new Color(0.08f, 0.08f, 0.09f, color.a);
            _key.color = color;

            _glow.enabled = critical;
            if (critical)
            {
                _glow.color = new Color(1f, 1f, 1f, Mathf.PingPong(Time.unscaledTime * 2.5f, 1f));
            }

            _rect.anchoredPosition = _place + new Vector2(0f, _lift);
            _rect.localScale = new Vector3(_scale, _scale, 1f);
        }

        /// <summary>
        /// A frame of a whole number of pixels is equally thick on all four sides, whatever the scale and resolution.
        /// </summary>
        private void FitFrame(float pixels)
        {
            if (pixels <= 0f)
            {
                return;
            }

            float inside = Size - 2f * Mathf.Max(1f, Mathf.Round(FrameWidth * pixels)) / pixels;
            if (Mathf.Abs(inside - _inside) > 0.001f)
            {
                _inside = inside;
                _background.rectTransform.sizeDelta = new Vector2(inside, inside);
                FitGlyph();
            }
        }

        private void FitGlyph()
        {
            float side = _own ? OwnIconSize : _inside;
            _glyph.rectTransform.sizeDelta = new Vector2(side, side);
        }

        internal void Destroy()
        {
            if (_object != null)
            {
                Object.Destroy(_object);
            }
        }

        private static Image NewImage(string name, Transform parent, Vector2 size, Sprite sprite)
        {
            var holder = new GameObject(name);
            RectTransform rect = holder.AddComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = size;
            Image image = holder.AddComponent<Image>();
            image.sprite = sprite;
            image.raycastTarget = false;
            return image;
        }
    }
}
