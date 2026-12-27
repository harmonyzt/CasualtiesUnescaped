using System;
using System.Collections.Generic;
using BepInEx.Logging;
using EFT.UI;
using EFT.UI.Settings;
using Il2CppInterop.Runtime;
using TMPro;
using UnityEngine;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// A damaged brain garbles the game's own text, as C:U does with its tooltips. Works on the character list
    /// TextMeshPro builds for drawing, right after it is built: the label's real text is never touched, so
    /// whatever reads it back gets the truth, and building the list again brings the clear text back.
    /// Costs something only when a label changes, plus one spread out pass over the visible labels when the
    /// garbling gets stronger or weaker.
    /// </summary>
    internal sealed class CuTextScramble
    {
        private const string Noise = "#%&?!/=+*$@~^";
        private const int FewestNoise = 3;

        /// <summary>Not one letter left, whatever the state of the brain. For the hollow.</summary>
        internal const int Everything = 20;
        private const int MaxRemembered = 8192;
        private const float RefreshInterval = 2f;

        /// <summary>Redrawing one label takes about 0.06 ms, later in the same frame.</summary>
        private const int RefreshPerFrame = 20;

        /// <summary>Header of an IL2CPP array: object header, bounds, length, then the elements.</summary>
        private static readonly int ArrayLength = IntPtr.Size * 3;
        private static readonly int ArrayData = IntPtr.Size * 4;

        private static readonly HashSet<IntPtr> Clear = new HashSet<IntPtr>();

        private readonly CuConfig _config;
        private readonly ManualLogSource _log;
        private readonly Func<bool> _install;
        private readonly Dictionary<IntPtr, bool> _readable = new Dictionary<IntPtr, bool>();
        private readonly Dictionary<IntPtr, uint[]> _noise = new Dictionary<IntPtr, uint[]>();

        private Il2CppSystem.Type[] _readableParents;
        private int _arrayOffset;
        private int _sizeOffset;
        private int _sourceOffset;
        private int _fontOffset;
        private bool _installed;
        private bool _failed;
        private int _level;
        private float _nextRefresh;
        private Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<UnityEngine.Object> _labels;
        private int _nextLabel;

        /// <param name="install">Puts the hook in place. Called once, the first time there is something to garble.</param>
        internal CuTextScramble(CuConfig config, ManualLogSource log, Func<bool> install)
        {
            _config = config;
            _log = log;
            _install = install;
        }

        /// <summary>Keeps one of this mod's own labels as it is.</summary>
        internal static void KeepClear(TMP_Text label)
        {
            Clear.Add(label.Pointer);
        }

        internal void Tick(CuVitalsSystem vitals)
        {
            int level = 0;
            if (!_failed && vitals != null && vitals.IsTracking && _config.Enabled.Value)
            {
                level = Mathf.Max(LevelOf(vitals.Hollow), _config.ScrambleGameText.Value ? LevelOf(vitals.Vitals.Blood.Brain) : 0);
            }

            if (level != _level && (level == 0 || level == Everything || Time.unscaledTime >= _nextRefresh))
            {
                SetLevel(level);
            }

            if (_labels != null)
            {
                Refresh(RefreshPerFrame);
            }
        }

        /// <summary>C:U: 0.95 minus the brain health. In steps of 5%, like the moodle tooltip.</summary>
        internal static int LevelOf(float brain)
        {
            return Mathf.Clamp(Mathf.RoundToInt(95f - brain), 0, 95) / 5;
        }

        internal static int LevelOf(CuMindwipe hollow)
        {
            return Mathf.CeilToInt(hollow.Strength * Everything);
        }

        /// <summary>From the hook: this label's characters were just built.</summary>
        internal unsafe void OnParsed(TMP_Text label)
        {
            if (_level == 0)
            {
                return;
            }

            try
            {
                IntPtr pointer = label.Pointer;
                byte* fields = (byte*)pointer;

                // Text set as numbers into a pattern is built only once, so it could not be brought back.
                var source = *(TMP_Text.TextInputSources*)(fields + _sourceOffset);
                if (source == TMP_Text.TextInputSources.SetText || source == TMP_Text.TextInputSources.SetTextArray)
                {
                    return;
                }

                IntPtr array = *(IntPtr*)(fields + _arrayOffset);
                IntPtr font = *(IntPtr*)(fields + _fontOffset);
                int count = *(int*)(fields + _sizeOffset);
                if (array == IntPtr.Zero || font == IntPtr.Zero || count <= 0 || IsReadable(label, pointer))
                {
                    return;
                }

                uint[] noise = NoiseOf(label, font);
                if (noise == null)
                {
                    return;
                }

                count = (int)Math.Min(count, *(long*)((byte*)array + ArrayLength));
                CuTextGarbler.Garble((CuTextElement*)((byte*)array + ArrayData), count,
                    (uint)((long)pointer >> 4) * 2654435761u, _level * 0.05f, noise);
            }
            catch (Exception exception)
            {
                Fail(exception);
            }
        }

        /// <summary>Clear text again, all at once.</summary>
        internal void Dispose()
        {
            _failed = true;
            if (_level != 0)
            {
                SetLevel(0);
            }

            if (_labels != null)
            {
                Refresh(int.MaxValue);
            }
        }

        /// <summary>Turns the garbling off for good and brings the clear text back over the next frames.</summary>
        internal void Fail(Exception exception)
        {
            if (!_failed)
            {
                _log.LogError($"Casualties Unescaped: garbling the game's text failed, turned off: {exception}");
            }

            // The labels are refreshed from the next Tick: this may run while the canvas is being drawn.
            _failed = true;
        }

        private void SetLevel(int level)
        {
            if (level > 0 && !_installed)
            {
                Prepare();
                if (!_install())
                {
                    _failed = true;
                    return;
                }

                _installed = true;
            }

            _level = level;
            _nextRefresh = Time.unscaledTime + RefreshInterval;
            _readable.Clear();
            _noise.Clear();

            // Hidden labels are built again by themselves when they show up.
            _labels = UnityEngine.Object.FindObjectsByType(Il2CppType.Of<TMP_Text>(), FindObjectsInactive.Exclude);
            _nextLabel = 0;
        }

        private void Refresh(int most)
        {
            int count = _labels.Length;
            while (_nextLabel < count)
            {
                UnityEngine.Object found = _labels[_nextLabel++];
                if (found != null)
                {
                    found.TryCast<TMP_Text>()?.SetAllDirty();
                    if (--most <= 0)
                    {
                        return;
                    }
                }
            }

            _labels = null;
        }

        private void Prepare()
        {
            IntPtr type = Il2CppClassPointerStore<TMP_Text>.NativeClassPtr;
            _arrayOffset = OffsetOf(type, "m_TextProcessingArray");
            _sizeOffset = OffsetOf(type, "m_InternalTextProcessingArraySize");
            _sourceOffset = OffsetOf(type, "m_inputSource");
            _fontOffset = OffsetOf(type, "m_fontAsset");

            // What you type, the console, the settings and error messages stay readable.
            _readableParents = new[]
            {
                Il2CppType.Of<TMP_InputField>(), Il2CppType.Of<ConsoleScreen>(), Il2CppType.Of<SettingsScreen>(),
                Il2CppType.Of<ErrorScreen>()
            };
        }

        private static int OffsetOf(IntPtr type, string field)
        {
            IntPtr info = IL2CPP.GetIl2CppField(type, field);
            int offset = info == IntPtr.Zero ? 0 : (int)IL2CPP.il2cpp_field_get_offset(info);
            if (offset <= 0)
            {
                throw new MissingFieldException(nameof(TMP_Text), field);
            }

            return offset;
        }

        private bool IsReadable(TMP_Text label, IntPtr pointer)
        {
            if (Clear.Contains(pointer))
            {
                return true;
            }

            if (_readable.TryGetValue(pointer, out bool readable))
            {
                return readable;
            }

            foreach (Il2CppSystem.Type parent in _readableParents)
            {
                if (label.GetComponentInParent(parent, true) != null)
                {
                    readable = true;
                    break;
                }
            }

            if (_readable.Count >= MaxRemembered)
            {
                _readable.Clear();
            }

            _readable[pointer] = readable;
            return readable;
        }

        /// <summary>The noise this font can draw. Null for icon fonts. A missing one would show as a box and fill the log.</summary>
        private uint[] NoiseOf(TMP_Text label, IntPtr font)
        {
            if (_noise.TryGetValue(font, out uint[] noise))
            {
                return noise;
            }

            TMP_FontAsset asset = label.font;
            var drawable = new List<uint>();
            foreach (char letter in Noise)
            {
                if (asset.HasCharacter(letter, true, true))
                {
                    drawable.Add(letter);
                }
            }

            noise = drawable.Count >= FewestNoise ? drawable.ToArray() : null;
            _noise[font] = noise;
            return noise;
        }
    }
}
