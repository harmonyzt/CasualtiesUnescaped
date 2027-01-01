using System;
using System.Collections.Generic;
using System.IO;
using BepInEx.Logging;
using UnityEngine;
using UnityEngine.UI;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// The mod's own row of moodles at the bottom centre of the raid screen, in place of Tarkov's effect icons.
    /// It lies over the blackout, and while you are out the mouse cursor is freed so you can read it.
    /// </summary>
    internal sealed class CuMoodleHud
    {
        /// <summary>Over the blackout (40), the unconscious screen (50) and the last stand (60).</summary>
        private const int SortingOrder = 65;

        private const float Spacing = 51f;
        private const float WidestRow = 0.5f;
        private const float ListInterval = 0.1f;
        private const int MaxFailures = 3;
        private const float RetrySeconds = 20f;
        private const float HiddenNoteSeconds = 20f;

        private readonly CuConfig _config;
        private readonly ManualLogSource _log;
        private readonly CuMoodleList _list = new CuMoodleList();
        private readonly CuGameStrip _strip = new CuGameStrip();
        private readonly CuHudCursor _cursor = new CuHudCursor();
        private readonly CuMoodleSpot _spot = new CuMoodleSpot();
        private readonly List<CuMoodleIcon> _icons = new List<CuMoodleIcon>();
        private readonly Dictionary<string, Sprite> _sprites = new Dictionary<string, Sprite>();
        private readonly List<UnityEngine.Object> _assets = new List<UnityEngine.Object>();

        private GameObject _root;
        private RectTransform _canvasRect;
        private Canvas _canvas;
        private RectTransform _row;
        private GraphicRaycaster _raycaster;
        private GameObject _shield;
        private CuMoodleTooltip _tooltip;
        private Sprite _glow;
        private float _nextList;
        private int _failures;
        private float _retryAt;
        private float _hiddenSince;
        private bool _running;

        internal CuMoodleHud(CuConfig config, ManualLogSource log)
        {
            _config = config;
            _log = log;
        }

        /// <summary>
        /// The row stands in for Tarkov's icons, so EFTEffectManager must not animate those.
        /// False when it is off, or when Tarkov's icons had to come back.
        /// </summary>
        internal bool Showing => _running && !_list.Broken;

        internal void Tick(CuVitalsSystem vitals)
        {
            if (vitals == null || !_config.MoodleHud.Value || !_config.Enabled.Value || !vitals.IsTracking)
            {
                if (_running && vitals != null && vitals.LocalPlayer == null)
                {
                    _log.LogInfo("Casualties Unescaped: the player is gone, the moodle row ends.");
                }

                // Between raids. The next one starts with a clean slate.
                _failures = 0;
                _hiddenSince = 0f;
                Stop();
                return;
            }

            if (_failures >= MaxFailures && Time.unscaledTime < _retryAt)
            {
                return;
            }

            EnsureBuilt();
            _running = true;

            if (Time.unscaledTime >= _nextList)
            {
                _nextList = Time.unscaledTime + ListInterval;
                _list.Refresh(vitals);
                Match();
            }

            // Whatever our row cannot show must stay visible somewhere.
            if (_list.Broken)
            {
                _strip.Restore();
            }
            else
            {
                _strip.Hide();
            }

            bool inventory = vitals.LocalPlayer.IsInventoryOpened;
            bool gameplay = _cursor.InGameplay || _cursor.Locked;
            bool visible = inventory || gameplay;
            NoteHidden(vitals, visible);
            _cursor.Tick(visible && !inventory && gameplay && vitals.BlocksInput);
            _raycaster.enabled = _cursor.Held;
            if (_shield.activeSelf != _cursor.Held)
            {
                _shield.SetActive(_cursor.Held);
            }

            if (_root.activeSelf != visible)
            {
                _root.SetActive(visible);
                _tooltip.Hide();
            }

            if (visible)
            {
                Arrange(inventory);
                TickTooltip(Mathf.Max(CuTextScramble.LevelOf(vitals.Hollow), CuTextScramble.LevelOf(vitals.Vitals.Blood.Brain)));
            }
        }

        /// <summary>Says in the log why the row is hidden for long, which a menu explains and nothing else should.</summary>
        private void NoteHidden(CuVitalsSystem vitals, bool visible)
        {
            if (visible)
            {
                _hiddenSince = 0f;
            }
            else if (_hiddenSince == 0f)
            {
                _hiddenSince = Time.unscaledTime;
            }
            else if (_hiddenSince > 0f && Time.unscaledTime - _hiddenSince > HiddenNoteSeconds)
            {
                _hiddenSince = -1f;
                _log.LogInfo($"Casualties Unescaped: the moodle row has been hidden for {HiddenNoteSeconds} s. Cursor: {_cursor.State}. BTR: {vitals.LocalPlayer.BtrState}. Moodles: {_list.Entries.Count}.");
            }
        }

        /// <summary>After an error: everything of the game's goes back at once. Gives up after a few.</summary>
        internal void Fail()
        {
            _failures++;
            if (_failures >= MaxFailures)
            {
                _retryAt = Time.unscaledTime + RetrySeconds;
                if (_failures == MaxFailures)
                {
                    _log.LogWarning("Casualties Unescaped: the moodle row keeps failing. Tarkov's own icons are back, and it tries again every now and then.");
                }
            }

            Dispose();
        }

        internal void Dispose()
        {
            Stop();
            if (_root != null)
            {
                UnityEngine.Object.Destroy(_root);
            }

            foreach (UnityEngine.Object asset in _assets)
            {
                if (asset != null)
                {
                    UnityEngine.Object.Destroy(asset);
                }
            }

            _root = null;
            _assets.Clear();
            _sprites.Clear();
        }

        private void Stop()
        {
            if (!_running)
            {
                return;
            }

            _running = false;
            try
            {
                _cursor.Release();
            }
            finally
            {
                _strip.Restore();
            }

            _list.Reset();
            foreach (CuMoodleIcon icon in _icons)
            {
                icon.Destroy();
            }

            _icons.Clear();
            if (_root != null)
            {
                _tooltip?.Hide();
                _root.SetActive(false);
            }
        }

        /// <summary>Makes the icons match the list. One that stays keeps its movement.</summary>
        private void Match()
        {
            bool round = _config.MoodleHudStyle.Value == CuMoodleStyle.CasualtiesUnknown;
            List<CuMoodleEntry> entries = _list.Entries;
            for (int i = _icons.Count - 1; i >= 0; i--)
            {
                string key = _icons[i].Entry.Key;
                if (!entries.Exists(entry => entry.Key == key))
                {
                    _icons[i].Destroy();
                    _icons.RemoveAt(i);
                }
            }

            for (int i = 0; i < entries.Count; i++)
            {
                CuMoodleEntry entry = entries[i];
                int at = _icons.FindIndex(icon => icon.Entry.Key == entry.Key);
                CuMoodleIcon shown;
                if (at < 0)
                {
                    shown = new CuMoodleIcon(_row, _glow);
                }
                else
                {
                    shown = _icons[at];
                    _icons.RemoveAt(at);
                }

                _icons.Insert(i, shown);
                string over = round ? entry.OverFile : entry.OverSquareFile;
                shown.Show(entry, Background(entry, round), entry.Icon != null ? entry.Icon : IconFrom(entry.IconFile), over == null ? null : IconFrom(over),
                    round ? CasualtiesUnescapedPlugin.IconBackgrounds?.Ring : null);
            }
        }

        private static Sprite Background(CuMoodleEntry entry, bool round)
        {
            int mood = entry.Mood < 0 ? 0 : entry.Mood;
            CuIconBackgrounds backgrounds = CasualtiesUnescapedPlugin.IconBackgrounds;
            return round ? backgrounds?.Disc(mood) : backgrounds?.Inside(mood);
        }

        private void Arrange(bool inventory)
        {
            float scale = _config.MoodleHudScale.Value;
            _row.localScale = new Vector3(scale, scale, 1f);

            int perLine = Mathf.Max(1, Mathf.FloorToInt(_canvasRect.rect.width * WidestRow / (Spacing * scale)));
            int count = _icons.Count;
            int lines = Mathf.Max(1, (count + perLine - 1) / perLine);
            int widest = Mathf.Max(1, Mathf.Min(count, perLine));
            float height = _spot.Tick(inventory, new Vector2(widest * Spacing, lines * Spacing) * scale, _canvas.scaleFactor);
            _row.anchoredPosition = new Vector2(0f, height);

            for (int i = 0; i < count; i++)
            {
                // The first line is the top one, and it is the full one.
                int line = i / perLine;
                int inLine = Mathf.Min(perLine, count - line * perLine);
                var place = new Vector2((i % perLine - (inLine - 1) * 0.5f) * Spacing, CuMoodleIcon.Size * 0.5f + (lines - 1 - line) * Spacing);
                _icons[i].Tick(place, _canvas.scaleFactor * scale);
            }
        }

        private void TickTooltip(int garble)
        {
            CuMoodleIcon under = null;
            if (Cursor.visible && Cursor.lockState != CursorLockMode.Locked)
            {
                Vector2 mouse = Input.mousePosition;
                foreach (CuMoodleIcon icon in _icons)
                {
                    if (RectTransformUtility.RectangleContainsScreenPoint(icon.Rect, mouse, null))
                    {
                        under = icon;
                        break;
                    }
                }
            }

            if (under == null)
            {
                _tooltip.Hide();
                return;
            }

            float scale = _config.MoodleHudScale.Value;
            Vector2 above = _row.anchoredPosition + (under.Place + new Vector2(0f, CuMoodleIcon.Size * 0.5f + 14f)) * scale;
            _tooltip.Show(under.Entry, above, _canvasRect.rect.size, garble);
        }

        private void EnsureBuilt()
        {
            if (_root != null)
            {
                return;
            }

            _root = new GameObject("CasualtiesUnescaped_Moodles");
            _root.SetActive(false);
            UnityEngine.Object.DontDestroyOnLoad(_root);

            _canvas = _root.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = SortingOrder;
            _canvasRect = _root.GetComponent<RectTransform>();

            CanvasScaler scaler = _root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1f;

            _raycaster = _root.AddComponent<GraphicRaycaster>();
            _raycaster.enabled = false;

            // Swallows every click on the game's own interface while the cursor is free.
            _shield = new GameObject("Shield");
            RectTransform shield = _shield.AddComponent<RectTransform>();
            Stretch(shield, _root.transform);
            Image image = _shield.AddComponent<Image>();
            image.color = Color.clear;
            image.raycastTarget = true;
            _shield.SetActive(false);

            _row = NewHolder("Row", _root.transform);
            _tooltip = new CuMoodleTooltip(_root.transform);

            _glow = LoadSprite(Path.Combine("Hud", "moodleglow.png"), FilterMode.Bilinear);
        }

        private static void Stretch(RectTransform rect, Transform parent)
        {
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        /// <summary>A point at the bottom centre of its parent, which its children are placed around.</summary>
        private static RectTransform NewHolder(string name, Transform parent)
        {
            var holder = new GameObject(name);
            RectTransform rect = holder.AddComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0f);
            rect.sizeDelta = Vector2.zero;
            rect.anchoredPosition = Vector2.zero;
            return rect;
        }

        private Sprite IconFrom(string file)
        {
            if (string.IsNullOrEmpty(file))
            {
                return null;
            }

            if (!_sprites.TryGetValue(file, out Sprite sprite))
            {
                sprite = LoadSprite(Path.Combine("Icons", file), FilterMode.Point);
                _sprites[file] = sprite;
            }

            return sprite;
        }

        /// <summary>Returns null and logs when the file is missing; the moodle then shows only its background.</summary>
        private Sprite LoadSprite(string file, FilterMode filter)
        {
            string path = Path.Combine(Path.GetDirectoryName(typeof(CuMoodleHud).Assembly.Location) ?? string.Empty, "Resources", file);
            try
            {
                Texture2D texture = NewTexture(2, 2, filter);
                if (!ImageConversion.LoadImage(texture, File.ReadAllBytes(path)))
                {
                    throw new InvalidDataException("not a readable PNG");
                }

                return NewSprite(texture);
            }
            catch (Exception exception)
            {
                _log.LogWarning($"Casualties Unescaped: no moodle picture from '{path}': {exception.Message}");
                return null;
            }
        }

        private Texture2D NewTexture(int width, int height, FilterMode filter)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            texture.filterMode = filter;
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.hideFlags = HideFlags.HideAndDontSave;
            _assets.Add(texture);
            return texture;
        }

        private Sprite NewSprite(Texture2D texture)
        {
            Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 0.5f), 100f, 0u, SpriteMeshType.FullRect);
            sprite.hideFlags = HideFlags.HideAndDontSave;
            _assets.Add(sprite);
            return sprite;
        }
    }
}
