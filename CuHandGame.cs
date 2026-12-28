using System;
using System.IO;
using BepInEx.Logging;
using EFT;
using EFT.InputSystem;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// The window of a minigame that you play while Tarkov's own treatment runs. It never holds the treatment up:
    /// closing it, or having it turned off, leaves the plain game. What was done by then still counts.
    /// </summary>
    internal abstract class CuHandGame
    {
        /// <summary>The game stops reporting a treatment without a word when the player dies or leaves.</summary>
        private const float LostAfterSeconds = 4f;

        private const float ShownSize = 600f;

        /// <summary>Picture pixels for one step of the mouse axis, which is about 40 counts of the mouse.</summary>
        private const float MouseSpeed = 14f;

        /// <summary>The click that closes the view must not also aim or cancel the treatment.</summary>
        private const float ClickGuardSeconds = 0.25f;

        private const float HitJolt = 7f;

        protected readonly CuConfig Config;
        private readonly ManualLogSource _log;
        private readonly string _name;
        private bool _running;
        private bool _closed;
        private bool _failed;
        private float _lastReport;
        private float _guardUntil;
        private float _doneFor;
        private float _slide;

        private GameObject _root;
        private RectTransform _window;
        private Texture2D _texture;
        private TextMeshProUGUI _guide;

        /// <summary>True while the mouse belongs to the hand.</summary>
        internal bool Open { get; private set; }

        protected CuHandGame(CuConfig config, ManualLogSource log, string name)
        {
            Config = config;
            _log = log;
            _name = name;
        }

        /// <summary>The picture that <see cref="Play"/> has painted.</summary>
        protected abstract uint[] Pixels { get; }

        protected abstract CuHand Hand { get; }

        /// <summary>Nothing is left to do. The window stays a moment longer.</summary>
        protected abstract bool Done { get; }

        /// <summary>How long the last words stay.</summary>
        protected abstract float DoneSeconds { get; }

        /// <summary>One frame: move, make sounds, paint. Returns the text at the top.</summary>
        protected abstract string Play(System.Numerics.Vector2 move, bool pressed, float pain, float awake, float deltaTime);

        protected abstract void Forget();

        internal bool Blocks(ECommand command)
        {
            return (command == ECommand.ToggleShooting || command == ECommand.ToggleAlternativeShooting
                    || command == ECommand.PressAlternativeShooting)
                   && (Open || Time.unscaledTime < _guardUntil);
        }

        protected bool Running => _running;

        /// <param name="prepare">Makes the game. An error in it costs only the minigame.</param>
        protected void Start(Action prepare)
        {
            Drop();
            if (_failed)
            {
                return;
            }

            try
            {
                prepare();
                _running = true;
                Report();
            }
            catch (Exception exception)
            {
                Fail(exception);
            }
        }

        /// <summary>The treatment is still going.</summary>
        internal void Report()
        {
            _lastReport = Time.time;
        }

        internal virtual void Jolt()
        {
            if (Open)
            {
                Hand.Jolt(HitJolt);
            }
        }

        /// <summary>Call every frame. Never throws.</summary>
        /// <param name="able">False while the player cannot use their hands: out cold, on the ground, dying, blind.</param>
        /// <param name="pain">0 to 100, what is felt.</param>
        /// <param name="awake">0 to 1.</param>
        internal void Tick(Player player, bool able, float pain, float awake)
        {
            if (!_running)
            {
                return;
            }

            try
            {
                if (Time.time - _lastReport > LostAfterSeconds)
                {
                    Drop();
                    return;
                }

                if (_closed)
                {
                    return;
                }

                if (!able)
                {
                    Close();
                    return;
                }

                // The menu or the inventory is in front. The treatment goes on, and so can the minigame later.
                if (player.IsInventoryOpened || Cursor.lockState != CursorLockMode.Locked)
                {
                    Hide();
                    return;
                }

                if (Open && Input.GetMouseButtonDown(1))
                {
                    Close();
                    return;
                }

                Show();
                Step(pain, awake);
            }
            catch (Exception exception)
            {
                Fail(exception);
            }
        }

        /// <summary>Forget the treatment. Safe to call at any time.</summary>
        internal void Drop()
        {
            Guard();
            Open = _running = _closed = false;
            _doneFor = _slide = 0f;
            Forget();
            if (_root != null)
            {
                UnityEngine.Object.Destroy(_root);
            }

            if (_texture != null)
            {
                UnityEngine.Object.Destroy(_texture);
            }

            _root = null;
            _texture = null;
        }

        protected virtual void Close()
        {
            Hide();
            _closed = true;
        }

        private void Step(float pain, float awake)
        {
            float deltaTime = Time.deltaTime;
            if (Done)
            {
                _doneFor += deltaTime;
                if (_doneFor > DoneSeconds)
                {
                    Close();
                    return;
                }
            }

            var move = new System.Numerics.Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y"));
            _guide.text = Play(move * (MouseSpeed * Config.SurgeryMouseSpeed.Value), Input.GetMouseButton(0), pain, awake, deltaTime);
            Upload();

            // C:U's windows come up from below in the same way.
            _slide = Mathf.Lerp(_slide, 1f, Mathf.Clamp01(deltaTime * 10f));
            _window.anchoredPosition = new Vector2(0f, (_slide - 1f) * 1000f);
        }

        protected static void PlaySound(string file, float volume)
        {
            CasualtiesUnescapedPlugin.Soundtrack?.PlayCue(file, volume);
        }

        private void Guard()
        {
            if (Open)
            {
                _guardUntil = Time.unscaledTime + ClickGuardSeconds;
            }
        }

        private void Hide()
        {
            Guard();
            Open = false;
            _slide = 0f;
            if (_root != null && _root.activeSelf)
            {
                _root.SetActive(false);
            }
        }

        private void Show()
        {
            if (_root == null)
            {
                Build();
            }

            if (!_root.activeSelf)
            {
                _root.SetActive(true);
            }

            Open = true;
        }

        private unsafe void Upload()
        {
            uint[] painted = Pixels;
            fixed (uint* pixels = painted)
            {
                _texture.LoadRawTextureData((IntPtr)pixels, painted.Length * sizeof(uint));
            }

            _texture.Apply(false);
        }

        private void Build()
        {
            _root = new GameObject("CasualtiesUnescaped_" + _name);
            UnityEngine.Object.DontDestroyOnLoad(_root);
            Canvas canvas = _root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;

            // Above the afterimage of a flashbang, below the black of passing out.
            canvas.sortingOrder = 45;
            CanvasScaler scaler = _root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1f;

            _texture = new Texture2D(CuPixelArt.Size, CuPixelArt.Size, TextureFormat.RGBA32, false);
            _texture.filterMode = FilterMode.Point;
            _texture.wrapMode = TextureWrapMode.Clamp;
            _texture.hideFlags = HideFlags.HideAndDontSave;

            var picture = new GameObject("Picture");
            _window = picture.AddComponent<RectTransform>();
            _window.SetParent(_root.transform, false);
            _window.anchorMin = _window.anchorMax = _window.pivot = new Vector2(0.5f, 0.5f);
            _window.sizeDelta = new Vector2(ShownSize, ShownSize);
            _window.anchoredPosition = new Vector2(0f, -1000f);
            RawImage image = picture.AddComponent<RawImage>();
            image.texture = _texture;
            image.raycastTarget = false;

            var words = new GameObject("Guide");
            RectTransform rect = words.AddComponent<RectTransform>();
            rect.SetParent(_window, false);
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 1f);
            rect.sizeDelta = new Vector2(-32f, 60f);
            rect.anchoredPosition = new Vector2(0f, -14f);
            _guide = words.AddComponent<TextMeshProUGUI>();
            _guide.fontSize = 19f;
            _guide.alignment = TextAlignmentOptions.Top;
            _guide.color = new Color(0.92f, 0.92f, 0.92f);
            _guide.raycastTarget = false;
        }

        /// <summary>The drawings can be replaced, but they must keep their size and where the hand holds things.</summary>
        protected static uint[] LoadHand(string file)
        {
            string path = Path.Combine(Path.GetDirectoryName(typeof(CuHandGame).Assembly.Location) ?? string.Empty,
                "Resources", "Surgery", file);
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                if (!ImageConversion.LoadImage(texture, File.ReadAllBytes(path)) || texture.width != CuPixelArt.HandWidth
                    || texture.height != CuPixelArt.HandHeight)
                {
                    throw new InvalidDataException(
                        $"'{path}' is not a PNG of {CuPixelArt.HandWidth} by {CuPixelArt.HandHeight} pixels");
                }

                Color32[] colours = texture.GetPixels32();
                var pixels = new uint[colours.Length];
                for (int i = 0; i < pixels.Length; i++)
                {
                    Color32 colour = colours[i];
                    pixels[i] = (uint)(colour.a << 24 | colour.b << 16 | colour.g << 8 | colour.r);
                }

                return pixels;
            }
            finally
            {
                UnityEngine.Object.Destroy(texture);
            }
        }

        /// <summary>An error costs the minigame for this session, never the treatment.</summary>
        private void Fail(Exception exception)
        {
            _failed = true;
            _log.LogError($"Casualties Unescaped: the {_name.ToLowerInvariant()} minigame failed, none from now on: {exception}");
            try
            {
                Drop();
            }
            catch (Exception)
            {
                Open = _running = false;
            }
        }
    }
}
