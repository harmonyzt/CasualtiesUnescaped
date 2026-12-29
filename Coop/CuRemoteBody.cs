using System;
using System.Collections.Generic;
using BepInEx.Logging;
using EFT;
using UnityEngine;

namespace CasualtiesUnescaped.Coop
{
    /// <summary>
    /// Another player as seen here: lies the way they lie on their own screen, is silent when they are, and vomits.
    /// Their game runs the only ragdoll. This one just follows its bones, so that everyone sees, and hits, the same body.
    /// </summary>
    internal sealed class CuRemoteBody
    {
        private const float StepSeconds = 0.1f;
        private const float SnapDistance = 3f;

        /// <summary>Movement arrives a moment late, so the last pose is kept until they have lain down there too.</summary>
        private const float LeaveSeconds = 0.35f;

        private const float HideInterval = 0.25f;

        private readonly int _id;
        private readonly ManualLogSource _log;
        private readonly CuSpeakerBlock _voice;
        private readonly List<Renderer> _hidden = new List<Renderer>();

        private Player _player;
        private CuVomitFx _vomit;

        // The newest pose, also while there is no player to show it on yet.
        private CuMessage _pose;
        private bool _limp;
        private bool _ended;
        private byte _endedLimp;
        private float _leaveAt;
        private bool _silent;
        private bool _vomitSoon;
        private bool _vomitBlood;

        // What is held right now.
        private bool _held;
        private bool _refused;
        private CuBones _bones;
        private Vector3[] _localPositions;
        private Quaternion[] _localRotations;
        private Quaternion[] _from;
        private Quaternion[] _to;
        private Vector3 _fromPoint;
        private Vector3 _toPoint;
        private float _since;
        private float _nextHide;
        private Player.EAnimatorMask _mask;
        private IAnimator _bodyAnimator;
        private IAnimator _armsAnimator;

        internal CuRemoteBody(int id, ManualLogSource log)
        {
            _id = id;
            _log = log;
            _voice = new CuSpeakerBlock(log);
        }

        internal bool Is(Player player)
        {
            return _player != null && player == _player;
        }

        internal void OnPose(CuMessage pose)
        {
            if (_ended && pose.Limp == _endedLimp)
            {
                return;
            }

            if (_pose != null && _pose.Limp == pose.Limp && (short)(pose.Step - _pose.Step) <= 0)
            {
                return;
            }

            bool first = !_limp || _pose == null || _pose.Limp != pose.Limp;
            _pose = pose;
            _limp = true;
            _ended = false;
            if (first)
            {
                _refused = false;
            }

            if (_held)
            {
                Aim(false);
            }
        }

        internal void OnBodyEnd(byte limp)
        {
            _ended = true;
            _endedLimp = limp;
            _limp = false;
            _pose = null;
            _leaveAt = Time.time + LeaveSeconds;
        }

        internal void OnVoice(bool silent)
        {
            _silent = silent;
        }

        internal void OnVomitSoon(bool blood)
        {
            _vomitSoon = true;
            _vomitBlood = blood;
        }

        internal void OnVomit(bool blood, bool ownPuddle)
        {
            _vomitSoon = false;
            if (_player != null && Alive(_player))
            {
                Vomit.Begin(blood, ownPuddle);
            }
        }

        internal void OnVomitStop()
        {
            _vomitSoon = false;
            _vomit?.StopStream();
        }

        internal void OnPuddle(CuMessage message)
        {
            Vomit.AddPuddle(new CuVomitFx.PuddleShape
            {
                Blood = message.Blood,
                Center = new Vector3(message.Point.X, message.Point.Y, message.Point.Z),
                Half = message.Half,
                Turn = message.Angle,
                Look = message.Look
            });
        }

        /// <summary>Where a sound of this player comes from.</summary>
        internal static Vector3 SoundPlace(Player player, bool mouth)
        {
            Transform bone = mouth ? player.PlayerBones?.Head?.Original : player.PlayerBones?.Pelvis?.Original;
            return bone == null ? player.Position + Vector3.up : bone.position;
        }

        private CuVomitFx Vomit => _vomit ??= new CuVomitFx(_log, FindMouth);

        private bool FindMouth(out Vector3 mouth, out Vector3 ahead)
        {
            mouth = ahead = default;
            Transform head = _player == null ? null : _player.PlayerBones?.Head?.Original;
            if (head == null)
            {
                return false;
            }

            ahead = _player.Transform.forward;
            ahead.y = 0f;
            ahead = ahead.sqrMagnitude < 0.0001f ? Vector3.forward : ahead.normalized;
            mouth = head.position + ahead * 0.12f;
            return true;
        }

        /// <summary>Call from LateUpdate, after the game has posed everyone.</summary>
        internal void LateTick(ICuNetwork network, bool visuals)
        {
            Player player = network.Find(_id);
            if (player != _player)
            {
                // Left, or spawned anew: whatever was held is gone with the old one.
                Forget();
                _player = player;
            }

            if (player != null)
            {
                if (!Alive(player) || network.IsDowned(player))
                {
                    // Fika lays a downed player out itself and gives everything back, but not on a headless host.
                    LetGo(network.IsHeadless && network.IsDowned(player));
                    _voice.Release(false);
                    _vomit?.StopStream();
                }
                else
                {
                    TickBody(player);
                    if (visuals)
                    {
                        _voice.Tick(player, _silent);
                    }
                }
            }

            if (visuals)
            {
                if (_vomitSoon && CasualtiesUnescapedPlugin.Settings.VisibleVomit.Value)
                {
                    Vomit.Prepare(_vomitBlood);
                }

                _vomit?.LateTick();
            }
        }

        private void TickBody(Player player)
        {
            if (!_held && _limp && !_refused)
            {
                Take(player);
            }

            if (!_held)
            {
                return;
            }

            if (!_limp && Time.time >= _leaveAt)
            {
                LetGo(true);
                return;
            }

            // Whatever turns these on again in between, for example when the player comes back into view.
            if (player.enabled)
            {
                player.enabled = false;
            }

            if (_bodyAnimator != null && _bodyAnimator.enabled)
            {
                _bodyAnimator.enabled = false;
            }

            if (Time.time >= _nextHide)
            {
                _nextHide = Time.time + HideInterval;
                Attempt("hiding what is in the hands", () => HideHands(player));
            }

            Show();
        }

        private void Take(Player player)
        {
            CuBones bones = CuBones.Of(player);
            if (bones == null || bones.Hash != _pose.Bones || bones.All.Length != _pose.Turns.Length)
            {
                _refused = true;
                _log.LogWarning("Casualties Unescaped: another player's body has other bones here, it will not go limp.");
                return;
            }

            _bones = bones;
            int count = bones.All.Length;
            _localPositions = new Vector3[count];
            _localRotations = new Quaternion[count];
            _from = new Quaternion[count];
            _to = new Quaternion[count];
            for (int i = 0; i < count; i++)
            {
                _localPositions[i] = bones.All[i].localPosition;
                _localRotations[i] = bones.All[i].localRotation;
            }

            _held = true;
            _mask = player.EnabledAnimators;
            player.EnabledAnimators = (Player.EAnimatorMask)0;
            _bodyAnimator = TurnOff(player.BodyAnimatorCommon);
            _armsAnimator = TurnOff(player.ArmsAnimatorCommon);
            player.enabled = false;
            _nextHide = 0f;
            Aim(true);
        }

        private static IAnimator TurnOff(IAnimator animator)
        {
            if (animator == null || !animator.enabled)
            {
                return null;
            }

            animator.enabled = false;
            return animator;
        }

        /// <summary>From what is on the screen now to the newest pose.</summary>
        private void Aim(bool start)
        {
            for (int i = 0; i < _to.Length; i++)
            {
                CuTurn turn = _pose.Turns[i];
                _from[i] = _bones.All[i].rotation;
                _to[i] = new Quaternion(turn.X, turn.Y, turn.Z, turn.W);
            }

            _fromPoint = _bones.Pelvis.position;
            _toPoint = new Vector3(_pose.Point.X, _pose.Point.Y, _pose.Point.Z);
            _since = !start && Vector3.Distance(_fromPoint, _toPoint) > SnapDistance ? StepSeconds : 0f;
        }

        private void Show()
        {
            _since += Time.deltaTime;
            float share = Mathf.Clamp01(_since / StepSeconds);
            _bones.Pelvis.position = Vector3.Lerp(_fromPoint, _toPoint, share);
            for (int i = 0; i < _to.Length; i++)
            {
                _bones.All[i].rotation = Quaternion.Slerp(_from[i], _to[i], share);
            }
        }

        /// <param name="restore">
        /// Give the body back to its animator. False when the player is dead or down: the pose stays, and what the game
        /// or Fika has switched off stays off.
        /// </param>
        private void LetGo(bool restore)
        {
            if (!_held)
            {
                return;
            }

            _held = false;
            Player player = _player;
            Attempt("showing the weapon", ShowHands);
            if (!restore || player == null)
            {
                return;
            }

            Attempt("restoring the pose", () =>
            {
                for (int i = 0; i < _localPositions.Length; i++)
                {
                    _bones.All[i].localPosition = _localPositions[i];
                    _bones.All[i].localRotation = _localRotations[i];
                }
            });
            Attempt("restoring the body", () => GiveBack(player));
            Attempt("skipping the way down", () => CuLimpBody.SkipToPose(player));
        }

        private void GiveBack(Player player)
        {
            player.EnabledAnimators = _mask;
            if (_bodyAnimator != null)
            {
                _bodyAnimator.enabled = true;
            }

            if (_armsAnimator != null)
            {
                _armsAnimator.enabled = true;
            }

            player.enabled = true;
        }

        /// <summary>Right before the game's own death code, which needs a normal player. The pose stays.</summary>
        internal void OnDying()
        {
            _limp = false;
            _pose = null;
            bool held = _held;
            LetGo(false);
            if (held)
            {
                Attempt("handing over the body", () => GiveBack(_player));
            }

            _silent = false;
            _voice.Release(false);
            OnVomitStop();
        }

        private void HideHands(Player player)
        {
            Player.AbstractHandsController hands = player.HandsController;
            GameObject held = hands == null || hands.TryCast<Player.EmptyHandsController>() != null ? null : hands.ControllerGameObject;
            if (held == null)
            {
                return;
            }

            foreach (Renderer renderer in held.GetComponentsInChildren<Renderer>())
            {
                if (renderer != null && renderer.enabled && !renderer.forceRenderingOff)
                {
                    renderer.forceRenderingOff = true;
                    _hidden.Add(renderer);
                }
            }
        }

        private void ShowHands()
        {
            foreach (Renderer renderer in _hidden)
            {
                if (renderer != null)
                {
                    renderer.forceRenderingOff = false;
                }
            }

            _hidden.Clear();
        }

        private void Forget()
        {
            _held = false;
            _refused = false;
            _hidden.Clear();
            _voice.Release(false);
        }

        /// <summary>Raid over or connection gone: a player who is still here gets everything back.</summary>
        internal void Clear()
        {
            bool alive = false;
            Attempt("looking for the player", () => alive = _player != null && Alive(_player));
            LetGo(alive);
            _voice.Release(false);
            _vomit?.Clear();
            _vomit = null;
        }

        private static bool Alive(Player player)
        {
            return player.HealthController != null && player.HealthController.IsAlive;
        }

        private void Attempt(string what, Action action)
        {
            try
            {
                action();
            }
            catch (Exception exception)
            {
                _log.LogError($"Casualties Unescaped: {what} of another player failed: {exception}");
            }
        }
    }
}
