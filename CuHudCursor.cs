using EFT.InputSystem;
using UnityEngine;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// Shows the mouse cursor while the player lies unconscious. It uses the game's own "show the cursor
    /// anyway" switch, so the game itself locks and hides the cursor again. What the mouse does meanwhile never
    /// reaches the player: SleepInputPatches drops every command and look movement.
    /// </summary>
    internal sealed class CuHudCursor
    {
        private const float SearchInterval = 2f;

        /// <summary>The game reacts within a frame. After this long without a cursor it is shown directly.</summary>
        private const float Patience = 0.25f;

        private InputManager _input;
        private float _nextSearch;
        private float _heldSince;
        private bool _saved;
        private bool _warned;

        internal bool Held { get; private set; }

        /// <summary>True while the game itself wants the cursor locked: no menu or other screen is open.</summary>
        internal bool InGameplay
        {
            get
            {
                InputManager input = Find();
                
                return input == null ? Cursor.lockState == CursorLockMode.Locked : input._shouldLockCursor == ECursorResult.LockCursor;
            }
        }

        /// <summary>The cursor is out of sight and captured, whatever the input manager says. Our own hold on it does not count.</summary>
        internal bool Locked => !Held && !Cursor.visible && Cursor.lockState == CursorLockMode.Locked;

        /// <summary>For the log.</summary>
        internal string State
        {
            get
            {
                InputManager input = Find();
                return $"visible {Cursor.visible}, {Cursor.lockState}, game wants {(input == null ? "nothing, no input manager" : input._shouldLockCursor.ToString())}";
            }
        }

        internal void Tick(bool show)
        {
            if (!show)
            {
                Release();
                return;
            }

            InputManager input = Find();
            if (input == null)
            {
                Warn("the game's input manager was not found");
                return;
            }

            // When the game changed the switch while we held it, its new value is what to give back.
            if (!Held || !input._forceShowCursor)
            {
                if (!Held)
                {
                    _heldSince = Time.unscaledTime;
                }

                _saved = input._forceShowCursor;
                input._forceShowCursor = true;
                Held = true;
            }

            bool usable = Cursor.visible && Cursor.lockState != CursorLockMode.Locked;
            if (!usable && Time.unscaledTime - _heldSince > Patience)
            {
                Warn($"the game did not show it (visible {Cursor.visible}, {Cursor.lockState})");

                // The game compares only the visibility with what it wants, so it locks the cursor again by itself.
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
        }

        internal void Release()
        {
            if (Held && _input != null)
            {
                _input._forceShowCursor = _saved;
            }

            Held = false;
        }

        private void Warn(string reason)
        {
            if (!_warned)
            {
                _warned = true;
                CasualtiesUnescapedPlugin.LogSource?.LogWarning($"Casualties Unescaped: cursor while passed out: {reason}.");
            }
        }

        /// <summary>
        /// The game marks its input object HideFlags.DontSave, and FindObjectOfType leaves such objects out. The
        /// game keeps the object in a static field of its own.
        /// </summary>
        private InputManager Find()
        {
            if (_input == null)
            {
                Held = false;
                if (Time.unscaledTime >= _nextSearch)
                {
                    _nextSearch = Time.unscaledTime + SearchInterval;
                    GameObject holder = InputManager._mainGameObject;
                    _input = holder == null ? null : holder.GetComponent<InputManager>();
                }
            }

            return _input;
        }
    }
}
