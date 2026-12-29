using System;
using System.Collections.Generic;
using EFT.UI;
using EFT.UI.Health;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.UI;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// The health screen for the hollow: its effect, damage and value icons trade places among themselves. Items are
    /// left to <see cref="CuIconShuffle"/>. Errors go to the caller.
    /// </summary>
    internal sealed class CuHealthIconShuffle
    {
        private sealed class Shown
        {
            internal Image Image;
            internal Sprite Real;
            internal Sprite Put;
        }

        private readonly Dictionary<IntPtr, Shown> _shown = new Dictionary<IntPtr, Shown>();
        private readonly Dictionary<IntPtr, Sprite> _known = new Dictionary<IntPtr, Sprite>();
        private readonly Dictionary<IntPtr, Sprite> _swaps = new Dictionary<IntPtr, Sprite>();
        private readonly List<Sprite> _candidates = new List<Sprite>();

        internal void Begin()
        {
            // Every effect the game has a picture for, so that a short list of icons is still a good mix.
            var icons = EFTHardSettings.Instance?.StaticIcons?.EffectIcons?.EffectIcons;
            if (icons != null)
            {
                foreach (var pair in icons)
                {
                    Learn(pair.Value);
                }
            }
        }

        internal void Sweep()
        {
            Forget();
            foreach (UnityEngine.Object found in Find<EffectIcon>())
            {
                // Tarkov's own row on the raid screen, not the health screen.
                if (found.TryCast<StackedEffectIcon>() == null)
                {
                    Apply(found.TryCast<EffectIcon>()?._icon, false);
                }
            }

            foreach (UnityEngine.Object found in Find<DamageIcon>())
            {
                Apply(found.TryCast<DamageIcon>()?._icon, false);
            }

            foreach (UnityEngine.Object found in Find<HealthParameterPanel>())
            {
                Apply(found.TryCast<HealthParameterPanel>()?._icon, false);
            }
        }

        /// <param name="fresh">The game has just set the picture, so it is the real one even if it looks like ours.</param>
        internal void Apply(Image image, bool fresh)
        {
            Sprite now = image == null ? null : image.sprite;
            if (now == null)
            {
                return;
            }

            _shown.TryGetValue(image.Pointer, out Shown shown);
            if (!fresh && shown != null && now.Pointer == shown.Put.Pointer)
            {
                return;
            }

            Learn(now);
            Sprite wrong = WrongFor(now);
            if (wrong == null)
            {
                return;
            }

            if (shown == null)
            {
                shown = new Shown
                {
                    Image = image
                };
                _shown[image.Pointer] = shown;
            }

            shown.Real = now;
            shown.Put = wrong;
            image.sprite = wrong;
        }

        internal void End()
        {
            foreach (Shown shown in _shown.Values)
            {
                if (shown.Image != null && shown.Image.sprite != null && shown.Image.sprite.Pointer == shown.Put.Pointer)
                {
                    shown.Image.sprite = shown.Real;
                }
            }

            _shown.Clear();
            _known.Clear();
            _swaps.Clear();
        }

        private static IEnumerable<UnityEngine.Object> Find<T>() where T : UnityEngine.Object
        {
            return UnityEngine.Object.FindObjectsByType(Il2CppType.Of<T>(), FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        }

        private void Forget()
        {
            var gone = new List<IntPtr>();
            foreach (KeyValuePair<IntPtr, Shown> pair in _shown)
            {
                if (pair.Value.Image == null)
                {
                    gone.Add(pair.Key);
                }
            }

            foreach (IntPtr key in gone)
            {
                _shown.Remove(key);
            }
        }

        private void Learn(Sprite sprite)
        {
            if (sprite != null)
            {
                _known[sprite.Pointer] = sprite;
            }
        }

        private Sprite WrongFor(Sprite real)
        {
            if (_swaps.TryGetValue(real.Pointer, out Sprite wrong) && wrong != null)
            {
                return wrong;
            }

            _candidates.Clear();
            foreach (Sprite other in _known.Values)
            {
                if (other != null && other.Pointer != real.Pointer)
                {
                    _candidates.Add(other);
                }
            }

            if (_candidates.Count == 0)
            {
                return null;
            }

            wrong = _candidates[UnityEngine.Random.Range(0, _candidates.Count)];
            _swaps[real.Pointer] = wrong;
            return wrong;
        }
    }
}
