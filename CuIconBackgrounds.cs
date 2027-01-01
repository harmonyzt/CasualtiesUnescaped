using System;
using System.IO;
using BepInEx.Logging;
using CasualtiesUnescaped.Effects;
using EFT.UI;
using UnityEngine;
using UnityEngine.UI;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// Puts C:U's coloured backgrounds behind effect icons: black to bright red for bad states,
    /// green for good ones, all square. The game's Image becomes the background and the icon
    /// moves to a child on top of it, so it keeps its place in the layout and in animations.
    /// </summary>
    internal sealed class CuIconBackgrounds
    {
        private const string GlyphName = "CU_Glyph";
        private const int Count = 9;

        /// <summary>Side of the coloured square in the middle of each picture. Around it lies C:U's white border.</summary>
        private const int InsideSize = 16;

        private readonly CuConfig _config;
        private readonly ManualLogSource _log;
        private readonly Sprite[] _sprites = new Sprite[Count];
        private readonly Sprite[] _insides = new Sprite[Count];
        private readonly Sprite[] _discs = new Sprite[Count];
        private Sprite _ring;

        /// <summary>Pixels across C:U's round frame. About as large on the screen as the pixels of the icons.</summary>
        private const int RoundSize = 28;

        private const float RingWidth = 2f;
        private bool _loaded;

        internal CuIconBackgrounds(CuConfig config, ManualLogSource log)
        {
            _config = config;
            _log = log;
        }

        /// <summary>Call after the game has put an effect's sprite on the icon.</summary>
        internal void Apply(EffectIcon icon, string effectTypeName)
        {
            Image image = icon == null ? null : icon._icon;
            if (image == null)
            {
                return;
            }

            Load();
            Image glyph = FindGlyph(image);
            Sprite sprite = image.sprite;
            if (sprite != null && IsBackground(sprite))
            {
                // The game did not set the sprite again, so the real icon is still on the child.
                sprite = glyph == null ? null : glyph.sprite;
            }

            int mood = _config.IconBackgrounds.Value ? CuMoods.For(effectTypeName) : -1;
            Sprite background = mood < 0 ? null : _sprites[mood];
            if (sprite == null || background == null)
            {
                if (glyph != null)
                {
                    glyph.enabled = false;
                    if (sprite != null)
                    {
                        image.sprite = sprite;
                    }
                }

                return;
            }

            if (glyph == null)
            {
                glyph = CreateGlyph(image);
            }

            glyph.sprite = sprite;
            glyph.preserveAspect = image.preserveAspect;
            glyph.enabled = true;
            image.sprite = background;
        }

        /// <summary>The background without its white border. Null for an unknown mood or a missing file.</summary>
        internal Sprite Inside(int mood)
        {
            Load();
            return mood >= 0 && mood < Count ? _insides[mood] : null;
        }

        /// <summary>The same as a circle, for C:U's round border.</summary>
        internal Sprite Disc(int mood)
        {
            Load();
            return mood >= 0 && mood < Count ? _discs[mood] : null;
        }

        /// <summary>C:U's round white border.</summary>
        internal Sprite Ring
        {
            get
            {
                if (_ring == null)
                {
                    var white = new Color(0.965f, 0.949f, 0.918f);
                    _ring = Round((x, y, fromCentre) => fromCentre >= RoundSize * 0.5f - RingWidth && fromCentre < RoundSize * 0.5f ? white : Color.clear);
                }

                return _ring;
            }
        }

        private static Sprite Round(Func<int, int, float, Color> pixel)
        {
            Texture2D texture = NewSquare(RoundSize);
            const float centre = (RoundSize - 1) * 0.5f;
            for (int y = 0; y < RoundSize; y++)
            {
                for (int x = 0; x < RoundSize; x++)
                {
                    texture.SetPixel(x, y, pixel(x, y, Mathf.Sqrt((x - centre) * (x - centre) + (y - centre) * (y - centre))));
                }
            }

            return Finish(texture);
        }

        private static Texture2D NewSquare(int side)
        {
            var texture = new Texture2D(side, side, TextureFormat.RGBA32, false);
            texture.filterMode = FilterMode.Point;
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.hideFlags = HideFlags.HideAndDontSave;
            return texture;
        }

        private static Sprite Finish(Texture2D texture)
        {
            texture.Apply(false);
            Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 0.5f), 100f, 0u, SpriteMeshType.FullRect);
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return sprite;
        }

        private bool IsBackground(Sprite sprite)
        {
            foreach (Sprite background in _sprites)
            {
                if (background == sprite)
                {
                    return true;
                }
            }

            return false;
        }

        private static Image FindGlyph(Image image)
        {
            Transform child = image.transform.Find(GlyphName);
            return child == null ? null : child.GetComponent<Image>();
        }

        private static Image CreateGlyph(Image image)
        {
            var holder = new GameObject(GlyphName);
            RectTransform rect = holder.AddComponent<RectTransform>();
            rect.SetParent(image.transform, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            Image glyph = holder.AddComponent<Image>();
            glyph.raycastTarget = false;
            return glyph;
        }

        /// <summary>
        /// C:U's border is rounded on the inside and covers the four corner pixels of the coloured square.
        /// They get the colour next to them, or each corner would show a light dot.
        /// </summary>
        private static Sprite CutInside(Texture2D source)
        {
            const int last = InsideSize - 1;
            int left = (source.width - InsideSize) / 2;
            int bottom = (source.height - InsideSize) / 2;
            Texture2D texture = NewSquare(InsideSize);
            for (int y = 0; y < InsideSize; y++)
            {
                for (int x = 0; x < InsideSize; x++)
                {
                    bool corner = (x == 0 || x == last) && (y == 0 || y == last);
                    int from = !corner ? x : x == 0 ? 1 : last - 1;
                    texture.SetPixel(x, y, source.GetPixel(left + from, bottom + y));
                }
            }

            return Finish(texture);
        }

        private void Load()
        {
            if (_loaded)
            {
                return;
            }

            _loaded = true;
            string folder = Path.Combine(Path.GetDirectoryName(typeof(CuIconBackgrounds).Assembly.Location) ?? string.Empty, "Resources", "Moods");
            for (int i = 0; i < Count; i++)
            {
                string path = Path.Combine(folder, $"mood{i + 1}.png");
                try
                {
                    var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    if (!ImageConversion.LoadImage(texture, File.ReadAllBytes(path)))
                    {
                        throw new InvalidDataException("not a readable PNG");
                    }

                    texture.filterMode = FilterMode.Point;
                    texture.wrapMode = TextureWrapMode.Clamp;
                    texture.hideFlags = HideFlags.HideAndDontSave;
                    Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 0.5f), 100f);
                    sprite.hideFlags = HideFlags.HideAndDontSave;
                    _sprites[i] = sprite;

                    _insides[i] = CutInside(texture);
                    Texture2D inside = _insides[i].texture;
                    _discs[i] = Round((x, y, fromCentre) => fromCentre < RoundSize * 0.5f - 1f ? inside.GetPixel(x * InsideSize / RoundSize, y * InsideSize / RoundSize) : Color.clear);
                }
                catch (Exception exception)
                {
                    _log.LogWarning($"Casualties Unescaped: no icon background from '{path}': {exception.Message}");
                }
            }
        }
    }
}
