using System;
using BepInEx.Logging;
using EFT;
using UnityEngine;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// The view and the aim of a drunk drift slowly around where they point. Only the change since the last frame is
    /// turned, so the drift always comes back and the mouse works as usual on top of it.
    /// </summary>
    internal sealed class CuSway
    {
        /// <summary>After a hitch the view must not jump.</summary>
        private const float MostStep = 0.5f;

        private readonly ManualLogSource _log;
        private float _time;
        private Vector2 _offset;
        private bool _failed;

        internal CuSway(ManualLogSource log)
        {
            _log = log;
        }

        internal void Reset()
        {
            _offset = Vector2.zero;
        }

        /// <summary>Call every frame while alive. Never throws.</summary>
        /// <param name="degrees">How far to each side.</param>
        /// <param name="free">False while the view belongs to someone else: on the ground, dying, vomiting.</param>
        internal void Tick(Player player, float degrees, bool free)
        {
            if (_failed || !free || (degrees <= 0f && _offset == Vector2.zero))
            {
                return;
            }

            try
            {
                if (player.IsInventoryOpened || Cursor.lockState != CursorLockMode.Locked || CuLimpBody.Unsuitable(player) != null || player.MovementContext.IsInMountedState
                    || player.MovementContext.IsAxesIgnored)
                {
                    return;
                }

                // Different paces, so that it never repeats in a way you could learn.
                _time += Time.deltaTime;
                Vector2 wanted = degrees <= 0f
                    ? Vector2.zero
                    : degrees * new Vector2(0.65f * Mathf.Sin(_time * 0.83f) + 0.35f * Mathf.Sin(_time * 1.71f), 0.4f * Mathf.Sin(_time * 1.13f) + 0.2f * Mathf.Sin(_time * 0.47f));
                Vector2 step = Vector2.ClampMagnitude(wanted - _offset, MostStep);
                _offset += step;
                player.Rotate(step, true);
            }
            catch (Exception exception)
            {
                _failed = true;
                _log.LogError($"Casualties Unescaped: the drunken drift of the view failed, none from now on: {exception}");
            }
        }
    }
}
