using System;
using System.Collections;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP.Utils.Collections;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.UI;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// C:U's FlashBrain: what you just saw stays burnt into the screen in a wrong colour, then fades.
    /// Uses real time and has a hard time limit, so the picture can never stay.
    /// </summary>
    internal sealed class CuFlashScreen
    {
        private const float FadePerSecond = 0.14f;
        private const float HoldMin = 0.75f;
        private const float HoldMax = 2.5f;
        private const float CaptureLimit = 0.5f;
        private const float HardLimit = 11f;
        private const string Sound = "lobotomy.ogg";
        private const string CaptureCall = "UnityEngine.ScreenCapture::CaptureScreenshotAsTexture_Injected";

        private readonly ManualLogSource _log;
        private bool _running;
        private bool _noScreenshot;
        private int _run;
        private float _start;
        private float _hold;
        private Color _tint;
        private RenderTexture _copy;
        private Texture _picture;
        private GameObject _root;
        private RawImage _image;

        internal CuFlashScreen(ManualLogSource log)
        {
            _log = log;
        }

        internal bool Running => _running;

        internal void Begin()
        {
            End();
            _running = true;
            _run++;
            _start = Time.unscaledTime;
            _hold = UnityEngine.Random.Range(HoldMin, HoldMax);
            _tint = new Color(UnityEngine.Random.Range(0.5f, 1f), UnityEngine.Random.Range(0.5f, 1f), UnityEngine.Random.Range(0.5f, 1f), 1f);
            CasualtiesUnescapedPlugin.Soundtrack?.PlayOwn(Sound, 0.65f, true);

            CuRunner runner = CuRunner.Instance;
            if (!_noScreenshot && runner != null && IL2CPP.il2cpp_resolve_icall(CaptureCall) != IntPtr.Zero)
            {
                runner.StartCoroutine(Capture(_run).WrapToIl2Cpp());
            }
            else
            {
                CopyCamera();
            }
        }

        /// <summary>Screenshots are only complete once the frame is.</summary>
        private IEnumerator Capture(int run)
        {
            yield return new WaitForEndOfFrame();
            if (!_running || run != _run)
            {
                yield break;
            }

            try
            {
                Texture2D shot = ScreenCapture.CaptureScreenshotAsTexture();
                if (shot != null && shot.width > 16)
                {
                    _picture = Washed(shot);
                    Show(_picture);
                    yield break;
                }

                _log.LogWarning("Casualties Unescaped: the screenshot came back empty, copying the camera instead.");
            }
            catch (Exception exception)
            {
                _log.LogWarning($"Casualties Unescaped: no screenshot, copying the camera instead: {exception.Message}");
            }

            _noScreenshot = true;
            CopyCamera();
        }

        /// <summary>
        /// C:U runs in linear colour, where Unity reads such a screenshot without converting it: the picture comes
        /// out pale and too bright. Where this Unity marks it correctly, the mark is taken off again.
        /// </summary>
        private Texture Washed(Texture2D shot)
        {
            Texture2D plain = null;
            try
            {
                if (QualitySettings.activeColorSpace != ColorSpace.Linear || !shot.isDataSRGB || shot.format != TextureFormat.RGBA32 || shot.mipmapCount != 1)
                {
                    return shot;
                }

                plain = new Texture2D(shot.width, shot.height, TextureFormat.RGBA32, false, true);
                plain.hideFlags = HideFlags.DontUnloadUnusedAsset;
                Graphics.CopyTexture(shot, plain);
                UnityEngine.Object.Destroy(shot);
                return plain;
            }
            catch (Exception exception)
            {
                _log.LogWarning($"Casualties Unescaped: the flash keeps its normal brightness: {exception.Message}");
                if (plain != null)
                {
                    UnityEngine.Object.Destroy(plain);
                }

                return shot;
            }
        }

        private void CopyCamera()
        {
            try
            {
                _copy = new RenderTexture(Screen.width, Screen.height, 0, RenderTextureFormat.ARGB32);
                _copy.hideFlags = HideFlags.DontUnloadUnusedAsset;
                _copy.Create();
                CasualtiesUnescapedPlugin.ScreenFx?.RequestCopy(_copy);
            }
            catch (Exception exception)
            {
                _log.LogError($"Casualties Unescaped: could not copy the camera picture: {exception}");
                End();
            }
        }

        internal void Tick(bool inRaid)
        {
            if (!_running)
            {
                return;
            }

            float time = Time.unscaledTime - _start;
            if (!inRaid || time > HardLimit)
            {
                End();
                return;
            }

            if (_image == null)
            {
                CuScreenFx screen = CasualtiesUnescapedPlugin.ScreenFx;
                if (_copy != null && screen != null && screen.CopyDone(_copy))
                {
                    Show(_copy);
                }
                else if (time > CaptureLimit)
                {
                    // No picture, but the sound plays on.
                    DestroyPicture();
                    _running = false;
                }

                return;
            }

            float alpha = 1f - Mathf.Max(0f, time - _hold) * FadePerSecond;
            if (alpha <= 0f)
            {
                DestroyPicture();
                _running = false;
                return;
            }

            _tint.a = alpha;
            _image.color = _tint;
        }

        /// <summary>Safe to call at any time: picture and sound stop.</summary>
        internal void End()
        {
            if (_running)
            {
                CasualtiesUnescapedPlugin.Soundtrack?.StopOwn(Sound);
            }

            _running = false;
            DestroyPicture();
        }

        private void Show(Texture picture)
        {
            _root = new GameObject("CasualtiesUnescaped_Flash");
            UnityEngine.Object.DontDestroyOnLoad(_root);
            Canvas canvas = _root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 40;

            var child = new GameObject("Picture");
            RectTransform rect = child.AddComponent<RectTransform>();
            rect.SetParent(_root.transform, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            RawImage image = child.AddComponent<RawImage>();
            image.raycastTarget = false;
            image.texture = picture;
            image.color = _tint;
            _image = image;
        }

        private void DestroyPicture()
        {
            CasualtiesUnescapedPlugin.ScreenFx?.CancelCopy();
            if (_root != null)
            {
                UnityEngine.Object.Destroy(_root);
            }

            if (_picture != null)
            {
                UnityEngine.Object.Destroy(_picture);
            }

            if (_copy != null)
            {
                _copy.Release();
                UnityEngine.Object.Destroy(_copy);
            }

            _root = null;
            _image = null;
            _picture = null;
            _copy = null;
        }
    }
}
