using System;
using EFT.UI;
using EFT.UI.Matchmaker;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// The "Unchipped" box right of the NEXT and BACK buttons, on the screen where you choose between PMC and SCAV.
    /// It sets the config entry, which is what remembers it.
    /// </summary>
    internal static class CuUnchippedSwitch
    {
        private const float Gap = 40f;
        private const float Width = 420f;
        private const float Height = 56f;
        private const float BoxSize = 28f;
        private const float TextLeft = 44f;

        private static readonly Color Bright = new Color(0.77f, 0.76f, 0.70f);
        private static readonly Color Dim = new Color(0.50f, 0.50f, 0.47f);
        private static readonly Color Dark = new Color(0.05f, 0.05f, 0.05f);

        private static GameObject _root;
        private static GameObject _tick;
        private static TextMeshProUGUI _name;

        internal static void Show(MatchMakerSideSelectionScreen screen)
        {
            // Unity's == also catches a screen that is gone.
            if (_root == null)
            {
                Build(screen._nextButton);
            }

            bool wanted = CasualtiesUnescapedPlugin.Settings.Enabled.Value;
            if (_root != null && _root.activeSelf != wanted)
            {
                _root.SetActive(wanted);
            }

            Refresh();
        }

        internal static void Dispose()
        {
            if (_root != null)
            {
                UnityEngine.Object.Destroy(_root);
            }

            _root = null;
        }

        private static void Build(DefaultUIButton next)
        {
            if (next == null || next._headerLabel == null)
            {
                return;
            }

            // The holder of both buttons, so the box moves and scales with them.
            Transform holder = next.transform.parent;
            _root = new GameObject("CU Unchipped");
            _root.layer = holder.gameObject.layer;
            RectTransform rect = _root.AddComponent<RectTransform>();
            rect.SetParent(holder, false);
            rect.anchorMin = rect.anchorMax = new Vector2(1f, 0.5f);
            rect.pivot = new Vector2(0f, 0.5f);
            rect.anchoredPosition = new Vector2(Gap, 0f);
            rect.sizeDelta = new Vector2(Width, Height);
            _root.AddComponent<LayoutElement>().ignoreLayout = true;

            // Invisible, but it makes the words clickable too.
            _root.AddComponent<Image>().color = Color.clear;

            Image frame = Box(rect, "Frame", 0f, Bright);
            Box(frame.rectTransform, "Inside", 2f, Dark);
            _tick = Box(frame.rectTransform, "Tick", 7f, Bright).gameObject;

            TMP_FontAsset font = next._headerLabel.font;
            _name = Words(rect, font, "UNCHIPPED", 24f, 22f, 34f);
            _name.color = Bright;
            Words(rect, font, "Hides what your PMC could not feel. It still hurts you.", 14f, 2f, 20f).color = Dim;

            Button button = _root.AddComponent<Button>();
            button.targetGraphic = frame;
            Navigation navigation = button.navigation;
            navigation.mode = Navigation.Mode.None;
            button.navigation = navigation;
            button.onClick.AddListener((UnityAction)(Action)Toggle);
        }

        /// <param name="inset">0 is the frame itself, more lies inside the parent.</param>
        private static Image Box(RectTransform parent, string name, float inset, Color colour)
        {
            RectTransform rect = Child(parent, name);
            if (inset <= 0f)
            {
                rect.anchorMin = rect.anchorMax = new Vector2(0f, 0.5f);
                rect.pivot = new Vector2(0f, 0.5f);
                rect.anchoredPosition = Vector2.zero;
                rect.sizeDelta = new Vector2(BoxSize, BoxSize);
            }
            else
            {
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = new Vector2(inset, inset);
                rect.offsetMax = new Vector2(-inset, -inset);
            }

            Image image = rect.gameObject.AddComponent<Image>();
            image.color = colour;
            image.raycastTarget = false;
            return image;
        }

        private static TextMeshProUGUI Words(RectTransform parent, TMP_FontAsset font, string text, float size, float bottom, float height)
        {
            RectTransform rect = Child(parent, "Text");
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.zero;
            rect.anchoredPosition = new Vector2(TextLeft, bottom);
            rect.sizeDelta = new Vector2(Width - TextLeft, height);

            TextMeshProUGUI words = rect.gameObject.AddComponent<TextMeshProUGUI>();
            words.font = font;
            words.fontSize = size;
            words.alignment = TextAlignmentOptions.Left;
            words.enableWordWrapping = false;
            words.raycastTarget = false;
            words.text = text;
            return words;
        }

        private static RectTransform Child(RectTransform parent, string name)
        {
            var child = new GameObject(name);
            child.layer = parent.gameObject.layer;
            RectTransform rect = child.AddComponent<RectTransform>();
            rect.SetParent(parent, false);
            return rect;
        }

        private static void Toggle()
        {
            try
            {
                var setting = CasualtiesUnescapedPlugin.Settings.Unchipped;
                setting.Value = !setting.Value;
                CasualtiesUnescapedPlugin.Soundtrack?.PlayCue("miniClick.ogg", 0.5f);
                Refresh();
            }
            catch (Exception exception)
            {
                CasualtiesUnescapedPlugin.LogSource?.LogError($"Casualties Unescaped: the unchipped switch failed: {exception}");
            }
        }

        private static void Refresh()
        {
            if (_root == null)
            {
                return;
            }

            bool on = CuUnchipped.On;
            _tick.SetActive(on);
            _name.color = on ? Bright : Dim;
        }
    }
}
