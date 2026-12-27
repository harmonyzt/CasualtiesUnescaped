using System;
using System.IO;
using BepInEx.Logging;
using UnityEngine;
using UnityEngine.UI;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// C:U's Hollow, left behind by its mindwipe: nothing moves you any more, you do not speak, there is no music and
    /// the world is grey, for good. The mixed up item pictures and the unreadable text are this mod's own. Unlike in
    /// C:U your energy and hearing stay as they are.
    /// </summary>
    internal sealed class CuMindwipe
    {
        internal const float OutSeconds = 20f;
        private const float FallDelay = 2f;
        private const float FadePerSecond = 0.4f;
        private const float MostDark = 0.75f;

        // You come back bit by bit over this share of the time.
        private const float ReturnShare = 0.3f;
        private const float IconsBackAt = 0.5f;

        /// <summary>Brain health it burns away, and where it stops.</summary>
        internal const float BrainLoss = 30f;
        internal const float BrainFloor = 50f;

        private readonly ManualLogSource _log;
        private float _fallIn;
        private bool _out;
        private float _left;
        private float _length;
        private float _alpha;
        private GameObject _root;
        private RawImage _image;
        private Texture2D _texture;

        internal CuMindwipe(ManualLogSource log, Func<bool> installIcons)
        {
            _log = log;
            Icons = new CuIconShuffle(log, installIcons);
        }

        internal CuIconShuffle Icons { get; }

        internal bool Active { get; private set; }

        /// <summary>1 while nothing is left of you, falling to 0 as you come back.</summary>
        internal float Strength => !Active ? 0f : _length <= 0f ? 1f : Mathf.Clamp01(_left / (_length * ReturnShare));

        /// <summary>You drop in two seconds and wake up hollow.</summary>
        internal void Begin()
        {
            _fallIn = FallDelay;
        }

        /// <summary>Call every frame while alive in a raid. True once: drop now.</summary>
        /// <param name="seconds">How long it lasts from waking up. 0 is until the raid ends.</param>
        internal bool Tick(bool conscious, float seconds)
        {
            if (_fallIn > 0f)
            {
                _fallIn -= Time.deltaTime;
                if (_fallIn <= 0f)
                {
                    _out = true;
                    return true;
                }
            }
            else if (_out && conscious)
            {
                _out = false;
                Start(seconds);
            }

            if (!Active)
            {
                return false;
            }

            if (_left > 0f)
            {
                _left -= Time.deltaTime;
                if (_left <= 0f)
                {
                    End();
                    return false;
                }
            }

            float strength = Strength;
            if (strength > IconsBackAt)
            {
                Icons.Tick();
            }
            else
            {
                Icons.End();
            }

            if (_image != null)
            {
                _alpha = Mathf.Min(1f, _alpha + Time.deltaTime * FadePerSecond);
                _image.color = new Color(1f, 1f, 1f, _alpha * strength * MostDark);
            }

            return false;
        }

        /// <summary>Safe to call at any time. Everything looks right again.</summary>
        internal void End()
        {
            _fallIn = 0f;
            _out = false;
            _left = 0f;
            Icons.End();
            DestroyScreen();
            Active = false;
        }

        private void Start(float seconds)
        {
            _left = _length = Mathf.Max(0f, seconds);
            if (Active)
            {
                // Another dose on the way back.
                Icons.Begin();
                return;
            }

            Active = true;
            Icons.Begin();
            try
            {
                Build();
            }
            catch (Exception exception)
            {
                _log.LogError($"Casualties Unescaped: could not build the hollow vignette: {exception}");
                DestroyScreen();
            }
        }

        private void Build()
        {
            string path = Path.Combine(Path.GetDirectoryName(typeof(CuMindwipe).Assembly.Location) ?? string.Empty,
                "Resources", "Hud", "hollowvignette.png");
            _texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            _texture.hideFlags = HideFlags.DontUnloadUnusedAsset;
            if (!_texture.LoadImage(File.ReadAllBytes(path)))
            {
                throw new InvalidDataException("could not decode " + path);
            }

            _texture.wrapMode = TextureWrapMode.Clamp;
            _root = new GameObject("CasualtiesUnescaped_Hollow");
            UnityEngine.Object.DontDestroyOnLoad(_root);
            Canvas canvas = _root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;

            // Behind the game's own interface.
            canvas.sortingOrder = -50;

            var child = new GameObject("Vignette");
            RectTransform rect = child.AddComponent<RectTransform>();
            rect.SetParent(_root.transform, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            _image = child.AddComponent<RawImage>();
            _image.raycastTarget = false;
            _image.texture = _texture;
            _alpha = 0f;
            _image.color = new Color(1f, 1f, 1f, 0f);
        }

        private void DestroyScreen()
        {
            if (_root != null)
            {
                UnityEngine.Object.Destroy(_root);
            }

            if (_texture != null)
            {
                UnityEngine.Object.Destroy(_texture);
            }

            _root = null;
            _image = null;
            _texture = null;
        }
    }
}
