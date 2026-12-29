using EFT;
using UnityEngine;

namespace CasualtiesUnescaped.Coop
{
    /// <summary>Tells the others how your own body lies and whether you can speak. Only sends what has changed.</summary>
    internal sealed class CuLocalBody
    {
        private const float Interval = 1f / 12f;
        private const float RestSeconds = 0.3f;
        private const float LeastMove = 0.01f;
        private const float LeastTurn = 1f;

        private CuBones _bones;
        private bool _limp;
        private byte _number;
        private ushort _step;
        private bool _silent;
        private bool _truce;
        private float _next;
        private float _movedAt;
        private bool _rested;
        private Vector3 _lastPoint;
        private Quaternion[] _last;

        internal void Reset()
        {
            // The numbers go on, so that a late pose of the last raid means nothing in the next one.
            _bones = null;
            _limp = false;
            _silent = false;
            _truce = false;
        }

        internal void Tick(int id, Player player, bool limp, bool silent, bool truce)
        {
            if (truce != _truce)
            {
                _truce = truce;
                CuCoop.Share(new CuMessage
                {
                    Kind = CuMessageKind.Truce,
                    Player = id,
                    Flag = truce
                });
            }

            if (silent != _silent)
            {
                _silent = silent;
                CuCoop.Share(new CuMessage
                {
                    Kind = CuMessageKind.Voice,
                    Player = id,
                    Flag = silent
                });
            }

            if (limp && !_limp)
            {
                _limp = true;
                _number++;
                _step = 0;
                _bones = CuBones.Of(player);
                _last = null;
                _next = 0f;
                _movedAt = Time.time;
                _rested = false;
            }
            else if (!limp && _limp)
            {
                _limp = false;
                _bones = null;
                CuCoop.Share(new CuMessage
                {
                    Kind = CuMessageKind.BodyEnd,
                    Player = id,
                    Limp = _number
                });
            }

            if (_limp && _bones != null && Time.time >= _next)
            {
                _next = Time.time + Interval;
                SendPose(id);
            }
        }

        private void SendPose(int id)
        {
            bool moved = Moved();
            if (moved)
            {
                _movedAt = Time.time;
                _rested = false;
            }

            bool rest = !moved && !_rested && Time.time - _movedAt > RestSeconds;
            if (!moved && !rest)
            {
                return;
            }

            _rested = rest;
            Transform[] all = _bones.All;
            var turns = new CuTurn[all.Length];
            _last ??= new Quaternion[all.Length];
            for (int i = 0; i < all.Length; i++)
            {
                Quaternion turn = all[i].rotation;
                _last[i] = turn;
                turns[i] = new CuTurn
                {
                    X = turn.x,
                    Y = turn.y,
                    Z = turn.z,
                    W = turn.w
                };
            }

            _lastPoint = _bones.Pelvis.position;

            CuCoop.Share(new CuMessage
            {
                Kind = CuMessageKind.Pose,
                Player = id,
                Limp = _number,
                Step = ++_step,
                Flag = rest,
                Bones = _bones.Hash,
                Point = new CuVector(_lastPoint.x, _lastPoint.y, _lastPoint.z),
                Turns = turns
            });
        }

        private bool Moved()
        {
            if (_last == null || Vector3.Distance(_bones.Pelvis.position, _lastPoint) > LeastMove)
            {
                return true;
            }

            for (int i = 0; i < _last.Length; i++)
            {
                if (Quaternion.Angle(_bones.All[i].rotation, _last[i]) > LeastTurn)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
