using System;
using System.IO;
using BepInEx.Logging;
using UnityEngine;
using UnityEngine.UI;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// C:U's LastStandSequence: a laugh in the dark, the world's sound coming back over four seconds, and
    /// flickering handwriting that fades away as you wake. Its heartbeat is left out on purpose.
    /// </summary>
    internal sealed class CuLastStandScreen
    {
        private const float DroneAt = 2f;
        private const float TextEnds = 6.7f;
        private const float FadeSpeed = 0.25f;
        private const float FramesPerSecond = 8f;
        private const int Images = 3;

        private readonly ManualLogSource _log;
        private readonly Texture2D[] _textures = new Texture2D[Images];

        private bool _running;
        private bool _dronePlayed;
        private float _time;
        private float _volume = -1f;
        private GameObject _root;
        private RawImage _image;

        internal CuLastStandScreen(ManualLogSource log)
        {
            _log = log;
        }

        internal void Begin()
        {
            End();
            _running = true;
            _dronePlayed = false;
            _time = 0f;
            float volume = AudioListener.volume;
            if (volume > 0.01f)
            {
                _volume = volume;
                AudioListener.volume = 0f;
            }

            CasualtiesUnescapedPlugin.Soundtrack?.PlayCue("observerlaugh.ogg", 1f);
            try
            {
                Build();
            }
            catch (Exception exception)
            {
                _log.LogError($"Casualties Unescaped: could not build the last stand screen: {exception}");
                DestroyScreen();
            }
        }

        internal void Tick(bool inRaid)
        {
            if (!_running)
            {
                return;
            }

            if (!inRaid)
            {
                End();
                return;
            }

            float deltaTime = Time.unscaledDeltaTime;
            _time += deltaTime;
            if (_volume > 0f)
            {
                AudioListener.volume = Mathf.Min(_volume, _volume * _time * FadeSpeed);
                if (_time * FadeSpeed >= 1f)
                {
                    _volume = -1f;
                }
            }

            if (_time > DroneAt && !_dronePlayed)
            {
                _dronePlayed = true;
                CasualtiesUnescapedPlugin.Soundtrack?.PlayCue("laststanddrone.ogg", 0.6f);
            }

            float fade = 1f - (_time - TextEnds) * FadeSpeed;
            if (fade <= 0f)
            {
                End();
                return;
            }

            if (_image == null)
            {
                return;
            }

            if (_time > TextEnds)
            {
                _image.color = new Color(1f, 1f, 1f, fade);
                return;
            }

            float light = Mathf.Max(0f, _time - DroneAt) * FadeSpeed;
            _image.texture = _textures[(int)(Time.unscaledTime * FramesPerSecond) % Images];
            _image.color = new Color(Flicker(light), Flicker(light), Flicker(light), 1f);
        }

        /// <summary>Safe to call at any time. Always gives the sound back.</summary>
        internal void End()
        {
            _running = false;
            if (_volume > 0f)
            {
                AudioListener.volume = _volume;
                _volume = -1f;
            }

            DestroyScreen();
        }

        private static float Flicker(float light)
        {
            return Mathf.Clamp01(light * UnityEngine.Random.Range(0.75f, 1f));
        }

        private void Build()
        {
            string folder = Path.Combine(Path.GetDirectoryName(typeof(CuLastStandScreen).Assembly.Location) ?? string.Empty, "Resources", "Hud");
            for (int i = 0; i < Images; i++)
            {
                var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                texture.hideFlags = HideFlags.DontUnloadUnusedAsset;
                _textures[i] = texture;
                string path = Path.Combine(folder, $"laststand{i + 1}.png");
                if (!texture.LoadImage(File.ReadAllBytes(path)))
                {
                    throw new InvalidDataException("could not decode " + path);
                }

                texture.wrapMode = TextureWrapMode.Clamp;
            }

            _root = new GameObject("CasualtiesUnescaped_LastStand");
            UnityEngine.Object.DontDestroyOnLoad(_root);
            Canvas canvas = _root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 60;

            var child = new GameObject("Text");
            RectTransform rect = child.AddComponent<RectTransform>();
            rect.SetParent(_root.transform, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            _image = child.AddComponent<RawImage>();
            _image.raycastTarget = false;
            _image.texture = _textures[0];
            _image.color = Color.black;
        }

        private void DestroyScreen()
        {
            if (_root != null)
            {
                UnityEngine.Object.Destroy(_root);
            }

            _root = null;
            _image = null;
            for (int i = 0; i < Images; i++)
            {
                if (_textures[i] != null)
                {
                    UnityEngine.Object.Destroy(_textures[i]);
                }

                _textures[i] = null;
            }
        }
    }
}
