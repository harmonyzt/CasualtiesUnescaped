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

        // Like the edge of a backpack grid in Tarkov: a thin grey line, and a dark one inside it.
        private const float LineWidth = 1f;
        private static readonly Color FrameColor = new Color(0.44f, 0.47f, 0.48f);
        private static readonly Color InnerColor = new Color(0.06f, 0.07f, 0.075f);

        private const float SettleSpeed = 12f;
        private const float DropHeight = 60f;
        private const float DropScale = 2.5f;
        private const float HiddenSeconds = 0.5f;

        // This mod's icons are drawn on a canvas of 24 by 22 with room for a border around them.
        private const float OwnIconSize = 46f;

        // In the round frame it is a little smaller, so that lines which reach the edge end under the ring.
        private const float RoundIconSize = 42f;

        // Tarkov's own square pictures have to fit inside the circle.
        private const float RoundSquareSize = 28f;

        // C:U's glow is 20 by 120 pixels on a square 22 high, centred on it. Its lower half is empty.
        private const float GlowWidth = Size * 20f / 22f;
        private const float GlowHeight = Size * 120f / 22f;

        private readonly GameObject _object;
        private readonly RectTransform _rect;
        private readonly Image _frame;
        private readonly Image _inner;
        private readonly Image _background;
        private readonly Mask _disc;
        private readonly Image _ring;
        private readonly Image _over;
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
        private float _line = LineWidth;
        private float _inside = Size - LineWidth * 4f;
        private bool _round;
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

            _inner = NewImage("Inner", _rect, new Vector2(Size - _line * 2f, Size - _line * 2f), null);
            _background = NewImage("Background", _rect, new Vector2(_inside, _inside), null);

            // Only for the round frame, where the picture of the background is a disc.
            _disc = _background.gameObject.AddComponent<Mask>();
            _disc.enabled = false;

            // Nothing of the icon may lie on the frame or outside it.
            _background.gameObject.AddComponent<RectMask2D>();
            _glyph = NewImage("Icon", _background.rectTransform, new Vector2(OwnIconSize, OwnIconSize), null);
            _glyph.preserveAspect = true;

            _ring = NewImage("Ring", _rect, new Vector2(Size, Size), null);
            _ring.enabled = false;

            // The part of an icon that runs over the border.
            _over = NewImage("Over", _rect, new Vector2(OwnIconSize, OwnIconSize), null);
            _over.enabled = false;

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

        /// <param name="over">What lies over the border, or null.</param>
        /// <param name="ring">C:U's round border, or null for the square one.</param>
        internal void Show(CuMoodleEntry entry, Sprite background, Sprite icon, Sprite over, Sprite ring)
        {
            Entry = entry;
            _background.sprite = background;
            _glyph.sprite = icon;
            _over.sprite = over;
            _ring.sprite = ring;
            _round = ring != null;
            _ring.enabled = _round;
            _disc.enabled = _round && background != null;
            _frame.enabled = _inner.enabled = !_round;
            FitBackground();

            // Tarkov's pictures bring their own coloured square, which fills the frame.
            _own = entry.Icon == null;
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
            _inner.color = new Color(InnerColor.r, InnerColor.g, InnerColor.b, color.a);
            _ring.color = color;
            _over.enabled = _over.sprite != null;
            _over.color = color;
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

            float line = Mathf.Max(1f, Mathf.Round(LineWidth * pixels)) / pixels;
            if (Mathf.Abs(line - _line) > 0.001f)
            {
                _line = line;
                _inside = Size - line * 4f;
                _inner.rectTransform.sizeDelta = new Vector2(Size - line * 2f, Size - line * 2f);
                FitBackground();
                FitGlyph();
            }
        }

        private void FitBackground()
        {
            float side = _round ? Size : _inside;
            _background.rectTransform.sizeDelta = new Vector2(side, side);
        }

        private void FitGlyph()
        {
            float own = _round ? RoundIconSize : OwnIconSize;
            float side = _own ? own : _round ? RoundSquareSize : _inside;
            _glyph.rectTransform.sizeDelta = new Vector2(side, side);
            if (_over.sprite != null)
            {
                // As wide as the icon's own canvas, and as much higher as it has to be.
                Rect picture = _over.sprite.rect;
                _over.rectTransform.sizeDelta = new Vector2(own, own * picture.height / picture.width);
            }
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
