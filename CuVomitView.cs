using System;
using System.Collections.Generic;
using BepInEx.Logging;
using EFT;
using EFT.InputSystem;
using UnityEngine;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// Vomiting, you know.
    /// </summary>
    internal sealed class CuVomitView
    {
        /// <summary>Degrees below the horizon</summary>
        private const float TargetPitch = 48f;

        /// <summary>Degrees per second at the very end</summary>
        private const float PullAtEnd = 20f;

        /// <summary>For someone who was looking up at the start and has further to go</summary>
        private const float MaxPullAtEnd = 45f;

        /// <summary>The pull lets go softly over the last degrees</summary>
        private const float SoftDegrees = 5f;

        /// <summary>After a hitch the view must not jump</summary>
        private const float MaxStep = 3f;

        private const float HardLimit = 9f;
        private const int FramesValid = 2;

        private static readonly HashSet<ECommand> Blocked = new HashSet<ECommand>
        {
            ECommand.Jump,
            ECommand.Vaulting,
            ECommand.VaultingEnd,
            ECommand.ToggleSprinting,
            ECommand.PressSprinting,
            ECommand.ToggleShooting,
            ECommand.ToggleAlternativeShooting,
            ECommand.PressAlternativeShooting,
            ECommand.ToggleBlindAbove,
            ECommand.ToggleBlindRight,
            ECommand.ToggleAnimBlindFireAbove,
            ECommand.ToggleAnimBlindFireRight,
            ECommand.ThrowGrenade,
            ECommand.PressThrowGrenade,
            ECommand.TryHighThrow,
            ECommand.TryLowThrow,
            ECommand.QuickKnifeKick,
            ECommand.WeaponMounting,
            ECommand.ToggleBipods,
            ECommand.ToggleInventory
        };

        private readonly ManualLogSource _log;
        private bool _on;
        private bool _given;
        private bool _logged;
        private int _frame;
        private float _started;
        private float _pullAtEnd;
        private float _lastProgress;

        internal CuVomitView(ManualLogSource log)
        {
            _log = log;
        }

        /// <summary>What is left of the mouse sensitivity meanwhile.</summary>
        internal const float MouseShare = 0.6f;

        /// <summary>True while the view is dragged: slower mouse, no sprinting, shooting and so on.</summary>
        internal bool Dragging => _on && Time.frameCount - _frame <= FramesValid;

        internal static bool Blocks(ECommand command)
        {
            return Blocked.Contains(command);
        }

        /// <summary>Call every frame while alive.</summary>
        /// <param name="wanted">True during the build-up only.</param>
        /// <param name="progress">0 when it starts, 1 when it comes out.</param>
        internal void Tick(Player player, bool wanted, float progress)
        {
            if (!wanted)
            {
                End();
                return;
            }

            if (_given)
            {
                return;
            }

            try
            {
                string reason = Unsuitable(player);
                if (reason != null || (_on && Time.unscaledTime - _started > HardLimit))
                {
                    // Once given back it stays the player's until the next time.
                    _on = false;
                    _given = true;
                    return;
                }

                if (!_on)
                {
                    Begin(player, progress);
                }

                _frame = Time.frameCount;
                Pull(player, progress);
            }
            catch (Exception exception)
            {
                _on = false;
                _given = true;
                if (!_logged)
                {
                    _logged = true;
                    _log.LogError($"Casualties Unescaped: could not drag the view while vomiting: {exception}");
                }
            }
        }

        /// <summary>Safe to call at any time: the pull ends and the mouse is normal again at once.</summary>
        internal void End()
        {
            _on = false;
            _given = false;
        }

        /// <summary>Places where the game turns the player in its own way.</summary>
        private static string Unsuitable(Player player)
        {
            return CuLimpBody.Unsuitable(player) ?? (player.MovementContext.IsInMountedState ? "weapon rested on something" :
                player.MovementContext.IsAxesIgnored ? "the game holds the player" : null);
        }

        private void Begin(Player player, float progress)
        {
            _on = true;
            _started = Time.unscaledTime;
            _frame = Time.frameCount;
            _lastProgress = progress;
            _pullAtEnd = Mathf.Clamp((TargetPitch - Pitch(player)) * 2f / CuVomit.BuildUpSeconds, PullAtEnd, MaxPullAtEnd);

            GamePlayerOwner owner = player.GetComponent<GamePlayerOwner>();
            if (owner == null)
            {
                return;
            }

            if (player.IsInventoryOpened)
            {
                owner.CloseInventoryIfOpen();
            }

            // Whatever is held right now would go on, because only its key-down is blocked from here.
            owner.TranslateCommand(ECommand.EndSprinting);
            Player.FirearmController gun = player.HandsController == null ? null : player.HandsController.TryCast<Player.FirearmController>();
            if (gun != null)
            {
                owner.TranslateCommand(ECommand.EndShooting);
                if (gun.IsAiming)
                {
                    owner.TranslateCommand(ECommand.EndAlternativeShooting);
                }
            }
        }

        /// <summary>
        /// The pull grows evenly with time
        /// </summary>
        private void Pull(Player player, float progress)
        {
            float down = _pullAtEnd * CuVomit.BuildUpSeconds * 0.5f * (progress * progress - _lastProgress * _lastProgress);
            _lastProgress = progress;
            float left = TargetPitch - Pitch(player);
            if (left < SoftDegrees)
            {
                down = left * (1f - Mathf.Exp(-down / SoftDegrees));
            }

            down = Mathf.Min(down, MaxStep);
            if (left > 0f && down > 0f)
            {
                // Without the mouse sensitivity, which would scale the step.
                player.Rotate(new Vector2(0f, down), true);
            }
        }

        private static float Pitch(Player player)
        {
            return Mathf.DeltaAngle(0f, player.MovementContext.Rotation.y);
        }
    }
}
