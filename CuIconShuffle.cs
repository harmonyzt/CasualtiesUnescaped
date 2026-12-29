using System;
using System.Collections.Generic;
using BepInEx.Logging;
using EFT.UI;
using EFT.UI.DragAndDrop;
using EFT.UI.Health;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.UI;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// Shows items with each other's pictures. Only the picture of a view on the screen is exchanged: the item, its
    /// icon and the icon cache are never touched, so nothing of this can be saved or sent. One icon always gets the
    /// same wrong one, of the same size if there is any.
    /// </summary>
    internal sealed class CuIconShuffle
    {
        private const float SweepInterval = 1f;
        private const string WrongItemName = "CasualtiesUnescaped_WrongItem";

        // A tab builds its items over several frames.
        private const float HurrySeconds = 1.5f;
        private const float HurryInterval = 0.15f;

        private sealed class Shown
        {
            internal Image Image;
            internal ItemIcon Icon;
            internal Sprite Real;
            internal Sprite Put;
            internal bool Aspect;
        }

        /// <summary>An item window: the model is made invisible and a wrong picture lies in its place.</summary>
        private sealed class Preview
        {
            internal RawImage Model;
            internal Color Color;
            internal Image Picture;
        }

        private readonly Dictionary<IntPtr, Preview> _previews = new Dictionary<IntPtr, Preview>();
        private readonly CuHealthIconShuffle _health = new CuHealthIconShuffle();
        private readonly ManualLogSource _log;
        private readonly Func<bool> _install;
        private readonly Dictionary<IntPtr, Shown> _shown = new Dictionary<IntPtr, Shown>();
        private readonly Dictionary<IntPtr, Sprite> _known = new Dictionary<IntPtr, Sprite>();
        private readonly Dictionary<IntPtr, Sprite> _swaps = new Dictionary<IntPtr, Sprite>();
        private readonly List<Sprite> _candidates = new List<Sprite>();
        private bool _active;
        private bool _installed;
        private bool _failed;
        private float _nextSweep;
        private float _hurryUntil;
        private bool _reportHealthTab;

        /// <param name="install">Puts the hooks in place. Called once, the first time it is needed.</param>
        internal CuIconShuffle(ManualLogSource log, Func<bool> install)
        {
            _log = log;
            _install = install;
        }

        internal void Begin()
        {
            if (_active || _failed)
            {
                return;
            }

            if (!_installed)
            {
                // Without the hooks the sweep still finds everything, up to a second late.
                _installed = true;
                _install();
            }

            _active = true;
            _nextSweep = 0f;
            Guarded(() =>
            {
                _health.Begin();
                Sweep(true);
            });
        }

        internal void Tick()
        {
            if (_active && Cursor.visible && Time.unscaledTime >= _nextSweep)
            {
                _nextSweep = Time.unscaledTime + (Time.unscaledTime < _hurryUntil ? HurryInterval : SweepInterval);
                Guarded(() => Sweep(false));
            }
        }

        /// <summary>Every picture goes back. Safe to call at any time.</summary>
        internal void End()
        {
            _active = false;
            foreach (Shown shown in _shown.Values)
            {
                try
                {
                    Restore(shown);
                }
                catch (Exception exception)
                {
                    _log.LogError($"Casualties Unescaped: an item icon could not be put back: {exception}");
                }
            }

            try
            {
                _health.End();
                foreach (Preview preview in _previews.Values)
                {
                    Restore(preview);
                }
            }
            catch (Exception exception)
            {
                _log.LogError($"Casualties Unescaped: the health screen or an item window could not be put back: {exception}");
            }

            _previews.Clear();
            _shown.Clear();
            _known.Clear();
            _swaps.Clear();
        }

        internal void OnShown(DraggedItemView view)
        {
            if (_active)
            {
                Guarded(() => Apply(view._mainImage, view._itemIcon));
            }
        }

        internal void OnShown(ItemSpecificationPanel window)
        {
            if (_active)
            {
                Guarded(() => Cover(window));
            }
        }

        /// <summary>The health tab was opened.</summary>
        internal void OnHealthTab()
        {
            if (_active)
            {
                _nextSweep = 0f;
                _hurryUntil = Time.unscaledTime + HurrySeconds;
                _reportHealthTab = true;
            }
        }

        /// <summary>An effect on the health screen.</summary>
        internal void OnShown(EffectIcon icon)
        {
            if (_active)
            {
                Guarded(() => _health.Apply(icon._icon, true));
            }
        }

        private void Cover(ItemSpecificationPanel window)
        {
            RawImage model = window._cameraImage?._rawImage;
            if (model == null)
            {
                return;
            }

            if (!_previews.TryGetValue(model.Pointer, out Preview preview) || preview.Picture == null)
            {
                var holder = new GameObject(WrongItemName);
                RectTransform rect = holder.AddComponent<RectTransform>();
                rect.SetParent(model.rectTransform, false);
                rect.anchorMin = new Vector2(0.15f, 0.15f);
                rect.anchorMax = new Vector2(0.85f, 0.85f);
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                Image picture = holder.AddComponent<Image>();
                picture.raycastTarget = false;
                picture.preserveAspect = true;
                preview = new Preview
                {
                    Model = model,
                    Color = preview?.Color ?? model.color,
                    Picture = picture
                };
                _previews[model.Pointer] = preview;
            }

            Color hidden = preview.Color;
            hidden.a = 0f;
            model.color = hidden;

            Sprite real = window._item == null ? null : ItemViewFactory.LoadItemIcon(window._item)?.Sprite;
            Learn(real);
            Sprite wrong = real == null ? null : WrongFor(real);
            preview.Picture.sprite = wrong;
            preview.Picture.enabled = wrong != null;
        }

        private static void Restore(Preview preview)
        {
            if (preview.Model != null)
            {
                preview.Model.color = preview.Color;
            }

            if (preview.Picture != null)
            {
                UnityEngine.Object.Destroy(preview.Picture.gameObject);
            }
        }

        internal void OnShown(ItemView view)
        {
            if (_active)
            {
                Guarded(() => Apply(view.MainImage, view._itemIcon));
            }
        }

        internal void OnShown(ItemIconView view)
        {
            if (_active)
            {
                Guarded(() => Apply(view.MainImage, view.ItemIcon));
            }
        }

        private void Guarded(Action action)
        {
            try
            {
                action();
            }
            catch (Exception exception)
            {
                _failed = true;
                _log.LogError($"Casualties Unescaped: swapping item icons failed, turned off: {exception}");
                End();
            }
        }

        /// <param name="learn">Look at everything once before the first swap, for a better mix.</param>
        private void Sweep(bool learn)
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

            FindObjectsInactive which = learn ? FindObjectsInactive.Include : FindObjectsInactive.Exclude;
            var views = new List<(Image, ItemIcon)>();
            foreach (UnityEngine.Object found in UnityEngine.Object.FindObjectsByType(Il2CppType.Of<ItemView>(), which, FindObjectsSortMode.None))
            {
                ItemView view = found.TryCast<ItemView>();
                if (view != null)
                {
                    views.Add((view.MainImage, view._itemIcon));
                }
            }

            foreach (UnityEngine.Object found in UnityEngine.Object.FindObjectsByType(Il2CppType.Of<ItemIconView>(), which, FindObjectsSortMode.None))
            {
                ItemIconView view = found.TryCast<ItemIconView>();
                if (view != null)
                {
                    views.Add((view.MainImage, view.ItemIcon));
                }
            }

            foreach ((Image _, ItemIcon icon) in views)
            {
                Learn(icon?.Sprite);
            }

            int swapped = 0;
            foreach ((Image image, ItemIcon icon) in views)
            {
                swapped += Apply(image, icon) ? 1 : 0;
            }

            foreach (UnityEngine.Object found in UnityEngine.Object.FindObjectsByType(Il2CppType.Of<DraggedItemView>(), FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                DraggedItemView view = found.TryCast<DraggedItemView>();
                if (view != null)
                {
                    Apply(view._mainImage, view._itemIcon);
                }
            }

            foreach (UnityEngine.Object found in UnityEngine.Object.FindObjectsByType(Il2CppType.Of<ItemSpecificationPanel>(), FindObjectsInactive.Exclude,
                         FindObjectsSortMode.None))
            {
                ItemSpecificationPanel window = found.TryCast<ItemSpecificationPanel>();
                if (window != null)
                {
                    Cover(window);
                }
            }

            _health.Sweep();
            SweepHealthTab(views.Count, swapped);
        }

        private void Learn(Sprite sprite)
        {
            if (sprite != null)
            {
                _known[sprite.Pointer] = sprite;
            }
        }

        /// <param name="icon">Null when only the picture itself is known.</param>
        private bool Apply(Image image, ItemIcon icon)
        {
            Sprite now = image == null ? null : image.sprite;
            if (now == null)
            {
                return false;
            }

            Sprite real = icon?.Sprite;
            _shown.TryGetValue(image.Pointer, out Shown shown);
            if (real == null || real.Pointer != now.Pointer)
            {
                if (shown == null || now.Pointer != shown.Put.Pointer)
                {
                    // Not the item's own icon and not ours: some screens draw it another way. What is there is the real one.
                    real = now;
                    icon = null;
                }
                else if (real == null)
                {
                    real = shown.Real;
                    icon = shown.Icon;
                }
            }

            Learn(real);
            Sprite wrong = WrongFor(real);
            if (wrong == null)
            {
                return false;
            }

            if (shown == null)
            {
                shown = new Shown
                {
                    Image = image,
                    Aspect = image.preserveAspect
                };
                _shown[image.Pointer] = shown;
            }

            shown.Icon = icon;
            shown.Real = real;
            shown.Put = wrong;
            if (now.Pointer != wrong.Pointer)
            {
                image.preserveAspect = shown.Aspect || !SameSize(real, wrong);
                image.sprite = wrong;
            }

            return true;
        }

        private static void Restore(Shown shown)
        {
            if (shown.Image == null)
            {
                return;
            }

            shown.Image.preserveAspect = shown.Aspect;
            Sprite now = shown.Image.sprite;
            if (now == null || now.Pointer == shown.Put.Pointer)
            {
                Sprite real = shown.Icon?.Sprite;
                shown.Image.sprite = real != null ? real : shown.Real;
            }
        }

        /// <summary>
        /// The health tab shows items that no item view tells about. There, every picture that is known to be an item's
        /// is exchanged, whatever draws it.
        /// </summary>
        private void SweepHealthTab(int views, int swapped)
        {
            Transform screen = null;
            foreach (UnityEngine.Object found in UnityEngine.Object.FindObjectsByType(Il2CppType.Of<InventoryScreenHealthPanel>(), FindObjectsInactive.Exclude,
                         FindObjectsSortMode.None))
            {
                InventoryScreenHealthPanel panel = found.TryCast<InventoryScreenHealthPanel>();
                if (panel != null)
                {
                    InventoryScreen inventory = panel.GetComponentInParent<InventoryScreen>();
                    screen = inventory != null ? inventory.transform : panel.transform.root;
                }
            }

            if (screen == null)
            {
                return;
            }

            int others = 0;
            string first = null;
            foreach (Image image in screen.GetComponentsInChildren<Image>(false))
            {
                Sprite now = image == null ? null : image.sprite;
                if (now == null || _shown.ContainsKey(image.Pointer) || !_known.ContainsKey(now.Pointer) || image.name == WrongItemName)
                {
                    continue;
                }

                if (Apply(image, null))
                {
                    others++;
                    first ??= image.transform.parent == null ? image.name : image.transform.parent.name + "/" + image.name;
                }
            }

            if (_reportHealthTab && Time.unscaledTime >= _hurryUntil)
            {
                _reportHealthTab = false;
                _log.LogInfo($"Casualties Unescaped: health tab while hollow: {views} item views, {swapped} swapped, "
                             + $"{others} other item pictures{(first == null ? "" : ", such as " + first)}.");
            }
        }

        private Sprite WrongFor(Sprite real)
        {
            if (_swaps.TryGetValue(real.Pointer, out Sprite wrong) && wrong != null)
            {
                return wrong;
            }

            // Same size if possible, else the most similar shape.
            _candidates.Clear();
            float shape = Shape(real);
            float best = float.MaxValue;
            foreach (Sprite other in _known.Values)
            {
                if (other == null || other.Pointer == real.Pointer)
                {
                    continue;
                }

                float off = SameSize(real, other) ? -1f : Mathf.Abs(Shape(other) - shape);
                if (off < best - 0.001f)
                {
                    best = off;
                    _candidates.Clear();
                }

                if (off <= best + 0.001f)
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

        private static float Shape(Sprite sprite)
        {
            Rect rect = sprite.rect;
            return Mathf.Log(Mathf.Max(1f, rect.width) / Mathf.Max(1f, rect.height));
        }

        private static bool SameSize(Sprite one, Sprite other)
        {
            Rect a = one.rect;
            Rect b = other.rect;
            return Mathf.Abs(a.width - b.width) < 1.5f && Mathf.Abs(a.height - b.height) < 1.5f;
        }
    }
}
