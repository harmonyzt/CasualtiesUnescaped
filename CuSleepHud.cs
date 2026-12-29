using System;
using System.IO;
using BepInEx.Logging;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// C:U's unconscious screen: a ring that fills with your energy around a heartbeat line.
    /// It fades in once the screen has been black for a second. Uses real time throughout.
    /// </summary>
    internal sealed class CuSleepHud
    {
        private const float MaxBlack = 4f;
        private const float RingSize = 447f;
        private const float TextOffset = -290f;

        private const int LineWidth = 139;
        private const int LineHeight = 23;
        private const float LineScale = 3f;
        private const float StepSeconds = 0.028f;
        private const float MaxBacklog = 0.1f;
        private const float Decay = 0.985f;
        private const byte GlowAlpha = 50;

        /// <summary>C:U's heartCurveNormal: time, value, slope in, slope out.</summary>
        private static readonly float[,] HeartKeys =
        {
            { -0.1f, 0f, 0f, 1.2354f }, { -0.0059f, 0.1162f, -0.0158f, -0.3782f }, { 0.164f, -0.2316f, -0.0574f, 28.8334f }, { 0.2854f, 0.9988f, -0.3685f, -0.1441f },
            { 0.372f, -0.6999f, 0.3191f, -0.2658f }, { 0.4413f, -0.2915f, 7.3257f, 2.5289f }, { 0.5197f, -0.2318f, 0.715f, 1.1037f }, { 0.5627f, 0.0882f, 13.4437f, 7.3852f },
            { 0.6199f, 0.2699f, 0.9852f, 0.3543f }, { 0.7046f, 0.1489f, -2.3697f, -1.8848f }, { 0.8602f, -0.0407f, -0.1901f, 0f }, { 1f, 0f, 0.291f, 0f }
        };

        private static readonly Color DyingColor = new Color(1f, 0.08f, 0.08f, 1f);

        private readonly ManualLogSource _log;

        // RGBA32, bottom row first. Only the alpha changes.
        private readonly byte[] _pixels = new byte[LineWidth * LineHeight * 4];

        private float _black;
        private float _beat;
        private float _backlog;
        private int _column;
        private int _lastRow = -1;
        private bool _failed;
        private string _shownText;

        private GameObject _root;
        private CanvasGroup _group;
        private Image _ring;
        private RawImage _line;
        private TextMeshProUGUI _text;
        private Texture2D _ringTexture;
        private Sprite _ringSprite;
        private Texture2D _lineTexture;

        internal CuSleepHud(ManualLogSource log)
        {
            _log = log;
        }

        /// <param name="fill">0 to 100: energy, or what is left of the brain while dying.</param>
        /// <param name="dying">Turns the ring, the line and the text red.</param>
        internal void Tick(bool inRaid, bool dark, float fill, float heartRate, string text, bool dying)
        {
            float deltaTime = Time.unscaledDeltaTime;
            _black = inRaid ? Mathf.Clamp(_black + (dark ? (dying ? 3f : 1f) * deltaTime : -1.5f * deltaTime), 0f, MaxBlack) : 0f;
            float alpha = Mathf.Clamp01((_black - 1f) / 3f);

            if (alpha <= 0f)
            {
                if (_root != null && _root.activeSelf)
                {
                    _root.SetActive(false);
                }

                return;
            }

            if (_failed || !EnsureBuilt())
            {
                return;
            }

            if (!_root.activeSelf)
            {
                ClearLine();
                _root.SetActive(true);
            }

            _group.alpha = alpha;
            _ring.fillAmount = Mathf.Clamp01(fill / 100f);
            Color color = dying ? DyingColor : Color.white;
            _ring.color = _line.color = _text.color = color;

            if (_shownText != text)
            {
                _shownText = text;
                _text.text = text;
            }

            TickLine(deltaTime, heartRate);
        }

        internal void Dispose()
        {
            if (_root != null)
            {
                UnityEngine.Object.Destroy(_root);
            }

            if (_ringSprite != null)
            {
                UnityEngine.Object.Destroy(_ringSprite);
            }

            if (_ringTexture != null)
            {
                UnityEngine.Object.Destroy(_ringTexture);
            }

            if (_lineTexture != null)
            {
                UnityEngine.Object.Destroy(_lineTexture);
            }

            _root = null;
            _ringSprite = null;
            _ringTexture = null;
            _lineTexture = null;
            _shownText = null;
            _black = 0f;
        }

        private bool EnsureBuilt()
        {
            if (_root != null)
            {
                return true;
            }

            try
            {
                Build();
                return true;
            }
            catch (Exception exception)
            {
                _failed = true;
                _log.LogError($"Casualties Unescaped: could not build the sleep screen, it stays off: {exception}");
                Dispose();
                return false;
            }
        }

        private void Build()
        {
            _root = new GameObject("CasualtiesUnescaped_SleepHud");
            _root.SetActive(false);
            UnityEngine.Object.DontDestroyOnLoad(_root);

            Canvas canvas = _root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 50;

            CanvasScaler scaler = _root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1f;

            _group = _root.AddComponent<CanvasGroup>();
            _group.interactable = false;
            _group.blocksRaycasts = false;

            string path = Path.Combine(Path.GetDirectoryName(typeof(CuSleepHud).Assembly.Location) ?? string.Empty, "Resources", "Hud", "sleepcircle.png");
            _ringTexture = NewTexture(2, 2);
            if (!_ringTexture.LoadImage(File.ReadAllBytes(path)))
            {
                throw new InvalidDataException("could not decode " + path);
            }

            _ringTexture.filterMode = FilterMode.Point;
            _ringSprite = Sprite.Create(_ringTexture, new Rect(0f, 0f, _ringTexture.width, _ringTexture.height), new Vector2(0.5f, 0.5f), 100f, 0u, SpriteMeshType.FullRect);
            _ringSprite.hideFlags = HideFlags.DontUnloadUnusedAsset;

            _ring = NewChild("Ring", RingSize, RingSize, 0f).AddComponent<Image>();
            _ring.sprite = _ringSprite;
            _ring.raycastTarget = false;
            _ring.type = Image.Type.Filled;
            _ring.fillMethod = Image.FillMethod.Radial360;
            _ring.fillOrigin = (int)Image.Origin360.Top;
            _ring.fillClockwise = true;

            _lineTexture = NewTexture(LineWidth, LineHeight);
            _line = NewChild("Heartbeat", LineWidth * LineScale, LineHeight * LineScale, 0f).AddComponent<RawImage>();
            _line.texture = _lineTexture;
            _line.raycastTarget = false;

            _text = NewChild("Text", 900f, 60f, TextOffset).AddComponent<TextMeshProUGUI>();
            _text.fontSize = 26f;
            _text.alignment = TextAlignmentOptions.Center;
            _text.color = Color.white;
            _text.raycastTarget = false;
            CuTextScramble.KeepClear(_text);
        }

        private static Texture2D NewTexture(int width, int height)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            texture.filterMode = FilterMode.Point;
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.hideFlags = HideFlags.DontUnloadUnusedAsset;
            return texture;
        }

        private GameObject NewChild(string name, float width, float height, float y)
        {
            var child = new GameObject(name);
            RectTransform rect = child.AddComponent<RectTransform>();
            rect.SetParent(_root.transform, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(width, height);
            rect.anchoredPosition = new Vector2(0f, y);
            return child;
        }

        private void ClearLine()
        {
            for (int i = 0; i < _pixels.Length; i += 4)
            {
                _pixels[i] = _pixels[i + 1] = _pixels[i + 2] = 255;
                _pixels[i + 3] = 0;
            }

            _column = 0;
            _lastRow = -1;
            _backlog = 0f;
            Upload();
        }

        private void TickLine(float deltaTime, float heartRate)
        {
            _backlog = Mathf.Min(_backlog + deltaTime, MaxBacklog);
            bool changed = false;
            while (_backlog >= StepSeconds)
            {
                _backlog -= StepSeconds;
                _beat = Mathf.Repeat(_beat + StepSeconds * heartRate / 60f, 1f);
                DrawStep(heartRate < 1f ? 0f : HeartCurve(_beat));
                changed = true;
            }

            if (changed)
            {
                Upload();
            }
        }

        private void DrawStep(float height)
        {
            for (int i = 3; i < _pixels.Length; i += 4)
            {
                _pixels[i] = (byte)(_pixels[i] * Decay);
            }

            int row = Mathf.Clamp(Mathf.RoundToInt((height + 1f) * 0.5f * (LineHeight - 1)), 0, LineHeight - 1);
            int from = _lastRow < 0 ? row : Mathf.Min(_lastRow, row);
            int to = _lastRow < 0 ? row : Mathf.Max(_lastRow, row);
            for (int y = from; y <= to; y++)
            {
                Raise(_column, y, 255);
                Raise(_column - 1, y, GlowAlpha);
                Raise(_column + 1, y, GlowAlpha);
            }

            Raise(_column, from - 1, GlowAlpha);
            Raise(_column, to + 1, GlowAlpha);

            _lastRow = row;
            _column = (_column + 1) % LineWidth;
        }

        private void Raise(int x, int y, byte alpha)
        {
            if (x < 0 || x >= LineWidth || y < 0 || y >= LineHeight)
            {
                return;
            }

            int index = (y * LineWidth + x) * 4 + 3;
            _pixels[index] = Math.Max(_pixels[index], alpha);
        }

        private unsafe void Upload()
        {
            fixed (byte* pixels = _pixels)
            {
                _lineTexture.LoadRawTextureData((IntPtr)pixels, _pixels.Length);
            }

            _lineTexture.Apply(false);
        }

        private static float HeartCurve(float time)
        {
            int last = HeartKeys.GetLength(0) - 1;
            int i = 0;
            while (i < last - 1 && time > HeartKeys[i + 1, 0])
            {
                i++;
            }

            float width = HeartKeys[i + 1, 0] - HeartKeys[i, 0];
            float t = Mathf.Clamp01((time - HeartKeys[i, 0]) / width);
            float t2 = t * t;
            float t3 = t2 * t;
            return (2f * t3 - 3f * t2 + 1f) * HeartKeys[i, 1] + (t3 - 2f * t2 + t) * width * HeartKeys[i, 3] + (3f * t2 - 2f * t3) * HeartKeys[i + 1, 1]
                   + (t3 - t2) * width * HeartKeys[i + 1, 2];
        }
    }
}
