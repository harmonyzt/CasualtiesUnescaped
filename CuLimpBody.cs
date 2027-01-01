using System;
using System.Collections.Generic;
using BepInEx.Logging;
using EFT;
using EFT.AssetsManager;
using EFT.CameraControl;
using EFT.Interactive;
using UnityEngine;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// Lets the living local player go limp with the game's own corpse ragdoll, and stand up again.
    ///
    /// Every change made while going limp first puts its own undo on a stack. Getting up, dying and a
    /// failure half way all run that same stack, so the player can never stay partly limp.
    /// When a ragdoll is not possible the player just lies down.
    /// </summary>
    internal sealed class CuLimpBody
    {
        private const float HandsTimeout = 1.5f;
        private const float HurryInterval = 0.3f;
        private const float LandingTimeout = 2f;
        private const float SettleTimeout = 3f;
        private const float SettleCalm = 0.25f;
        private const float CalmHeadSpeed = 0.1f;
        private const float CapsuleRadius = 0.28f;
        private const float CrouchHeight = 1.05f;
        private const float CameraRadius = 0.1f;
        private const float ProneHeight = 0.6f;
        private const float FallViewSharpness = 9f;
        private const float FallPitchSpin = 1.2f;
        private const float BehindWallSeconds = 0.25f;
        private const float NavMeshReach = 4f;
        private const float HideHandsInterval = 0.25f;

        private enum Phase
        {
            Up,

            /// <summary>Putting the weapon away and waiting for solid ground.</summary>
            Preparing,
            Limp,

            /// <summary>No ragdoll: lying down with input blocked.</summary>
            Lying,

            /// <summary>The game has the body back; waiting for it to lie still before showing it.</summary>
            Settling
        }

        private struct BodyPose
        {
            internal Transform Bone;
            internal Vector3 LocalPosition;
            internal Quaternion LocalRotation;
        }

        // The ragdoll stores these on the IL2CPP side, so they must stay alive here. Made on first use.
        private Il2CppSystem.Func<bool, float, bool> _neverStill;
        private Il2CppSystem.Func<bool> _alwaysVisible;
        private Il2CppSystem.Action _nothing;

        private readonly ManualLogSource _log;
        private readonly Stack<KeyValuePair<string, Action>> _undo = new Stack<KeyValuePair<string, Action>>();
        private readonly List<BodyPose> _poses = new List<BodyPose>();
        private readonly List<Collider> _colliders = new List<Collider>();

        private Player _player;
        private Phase _phase;
        private float _timer;
        private float _nextHurry;
        private bool _weaponPutAway;
        private bool _keepPose;
        private float _settleStart;
        private float _calm;
        private float _lastHeadHeight;
        private Vector3 _startPosition;
        private CorpseRagdoll _ragdoll;
        private Transform _pelvis;

        private PlayerCameraController _cameraController;
        private Transform _head;
        private Vector3 _cameraOffset;
        private Quaternion _cameraTurn;
        private int _solidMask;

        // Only while limp from a fall.
        private readonly List<Rigidbody> _bodies = new List<Rigidbody>();
        private bool _falling;
        private Quaternion _viewTurn;
        private Vector3 _freeSpot;
        private Vector3 _wallSpot;
        private float _wallSince;
        private float _wallSpeed;
        private bool _behindWall;
        private float _nextHide;
        private bool _placed;

        /// <summary>Limp because of a fall, not because of passing out.</summary>
        internal bool IsFalling => _falling && _phase == Phase.Limp;

        internal Vector3 Position => _pelvis == null ? _startPosition : _pelvis.position;

        /// <summary>Of the pelvis, metres per second.</summary>
        internal Vector3 Velocity { get; private set; }

        /// <summary>Of the fastest of pelvis and head.</summary>
        internal float Speed { get; private set; }

        internal bool IsDown => _phase != Phase.Up;

        /// <summary>The ragdoll has the body.</summary>
        internal bool IsLimp => _phase == Phase.Limp;

        /// <summary>True for the moment between getting the body back and it lying still.</summary>
        internal bool IsSettling => _phase == Phase.Settling;

        internal CuLimpBody(ManualLogSource log)
        {
            _log = log;
        }

        internal void Tick(Player player, bool down, bool allowLimp)
        {
            if (_phase != Phase.Up && player != _player)
            {
                Release(true);
            }

            if (_phase == Phase.Up)
            {
                if (down)
                {
                    Begin(player, allowLimp);
                }

                return;
            }

            if (_phase == Phase.Settling)
            {
                // Passing out again waits for this too, so that the weapon is never lost half way.
                TickSettling();
                return;
            }

            if (!down)
            {
                Release(false);
                return;
            }

            if (IsFalling && Time.time >= _nextHide)
            {
                // Stopping a treatment brings the last weapon back by itself.
                _nextHide = Time.time + HideHandsInterval;
                Attempt("hiding what is in the hands", () => HideHands(player));
            }

            if (_phase == Phase.Preparing)
            {
                _timer += Time.deltaTime;
                TickPreparing();
            }
        }

        /// <summary>Call from LateUpdate: puts the camera where the falling head is.</summary>
        internal void LateTick()
        {
            if (_phase != Phase.Limp || _cameraController == null || _head == null)
            {
                return;
            }

            Camera camera = _cameraController.Camera;
            if (camera == null)
            {
                return;
            }

            // Start inside the body and stop at the first wall or floor on the way to the eyes.
            Vector3 eyes = _head.position + _head.rotation * _cameraOffset;
            Vector3 from = _pelvis != null ? Vector3.Lerp(_pelvis.position, _head.position, 0.6f) : _head.position;
            Vector3 way = eyes - from;
            float length = way.magnitude;
            if (length > 0.01f && Physics.SphereCast(from, CameraRadius, way / length, out RaycastHit hit, length, _solidMask, QueryTriggerInteraction.Ignore))
            {
                eyes = from + way / length * hit.distance;
            }

            Quaternion turn = _head.rotation * _cameraTurn;
            if (_falling)
            {
                // A tumbling head would only be a blur.
                _viewTurn = Quaternion.Slerp(_viewTurn, turn, 1f - Mathf.Exp(-FallViewSharpness * Time.deltaTime));
                turn = _viewTurn;
            }

            camera.transform.SetPositionAndRotation(eyes, turn);
        }

        /// <summary>
        /// Gives the player back. <paramref name="immediate"/> is for death, raid end and shutdown: no weapon,
        /// no lying down first, and the body keeps the pose it has.
        /// </summary>
        internal void Release(bool immediate)
        {
            if (_phase == Phase.Up)
            {
                return;
            }

            Phase was = _phase;
            Player player = _player;
            bool weapon = _weaponPutAway;
            bool fell = _falling;
            float? facing = null;
            Vector3 pelvis = _startPosition;
            try
            {
                if (_pelvis != null)
                {
                    pelvis = _pelvis.position;
                    if (fell && _head != null)
                    {
                        Vector3 along = _head.position - pelvis;
                        along.y = 0f;
                        if (along.magnitude > 0.15f)
                        {
                            facing = Mathf.Atan2(along.x, along.z) * Mathf.Rad2Deg;
                        }
                    }
                }
            }
            catch (Exception exception)
            {
                LogFailure("reading the body position", exception);
            }

            // Leave the down state first, so that input comes back whatever happens below.
            _phase = Phase.Up;
            _player = null;
            _weaponPutAway = false;
            _keepPose = immediate;

            if (player == null)
            {
                // Destroyed together with its raid: there is nothing left to restore.
                _undo.Clear();
                UndoAll();
                return;
            }

            List<KeyValuePair<Transform, Pose>> lying = immediate && was == Phase.Limp ? WorldPoses() : null;
            UndoAll();

            if (was == Phase.Limp)
            {
                Attempt("moving to the body", () => MoveTo(player, pelvis, fell && immediate && !_placed));
                if (lying != null)
                {
                    Attempt("keeping the pose", () => ApplyWorldPoses(lying));
                }
            }

            if (immediate)
            {
                return;
            }

            if (was == Phase.Limp)
            {
                if (facing.HasValue)
                {
                    // Head and feet stay on their own sides.
                    Attempt("turning to the body", () => player.Rotation = new Vector2(facing.Value, 0f));
                }

                Attempt("lying down", () => LieDown(player));
                Attempt("skipping the way down", () => SkipToPose(player));
            }

            if (weapon)
            {
                Attempt("taking the weapon back", () => player.TrySetLastEquippedWeapon(true));
            }

            if (was == Phase.Limp || (was == Phase.Lying && weapon))
            {
                _player = player;
                _weaponPutAway = weapon;
                _settleStart = Time.unscaledTime;
                _nextHurry = 0f;
                _calm = 0f;
                _lastHeadHeight = float.MaxValue;
                _phase = Phase.Settling;
            }
        }

        /// <summary>Ends when the body lies still and the weapon is back, or after <see cref="SettleTimeout"/>.</summary>
        private void TickSettling()
        {
            Player player = _player;
            float waited = Time.unscaledTime - _settleStart;
            bool still = false;
            bool armed = false;
            try
            {
                still = IsStill(player);
                armed = !_weaponPutAway || IsArmed(player, waited);
            }
            catch (Exception exception)
            {
                LogFailure("waiting for the body to lie still", exception);
                waited = SettleTimeout;
            }

            if ((!still || !armed) && waited < SettleTimeout)
            {
                return;
            }

            _phase = Phase.Up;
            _player = null;
            _weaponPutAway = false;
        }

        private bool IsStill(Player player)
        {
            MovementContext movement = player.MovementContext;
            float height = player.PlayerBones.Head.Original.position.y - player.Position.y;
            float moved = Mathf.Abs(height - _lastHeadHeight);
            _lastHeadHeight = height;

            EPlayerState state = player.CurrentStateName;
            bool posed = state != EPlayerState.Transit2Prone && (!movement.IsInPronePose || state == EPlayerState.ProneIdle || state == EPlayerState.ProneMove)
                                                             && !player.BodyAnimatorCommon.IsInTransition(movement.PlayerAnimator.BaseLayer);
            _calm = posed && moved <= CalmHeadSpeed * Time.deltaTime ? _calm + Time.deltaTime : 0f;
            return _calm >= SettleCalm;
        }

        /// <summary>True once the weapon is up. Until then its draw animation is skipped.</summary>
        private bool IsArmed(Player player, float waited)
        {
            Player.AbstractHandsController hands = player.HandsController;
            if (hands != null && !HandsEmpty(player))
            {
                Player.FirearmController firearm = hands.TryCast<Player.FirearmController>();
                if (firearm == null || !firearm.IsInSpawnOperation())
                {
                    return true;
                }
            }

            if (hands != null && waited >= _nextHurry)
            {
                _nextHurry = waited + HurryInterval;
                hands.FastForwardCurrentState();
            }

            return false;
        }

        /// <summary>
        /// Goes limp at once, in the air, with whatever is in the hands: it is only hidden, since there is no time
        /// to put it away. False when that is not possible; the player is then as before.
        /// </summary>
        internal bool BeginFall(Player player, Vector3 velocity)
        {
            if (_phase != Phase.Up && (_phase != Phase.Preparing || player != _player))
            {
                return false;
            }

            if (_phase == Phase.Up)
            {
                _weaponPutAway = false;
            }

            _player = player;
            _keepPose = false;
            _startPosition = player.Position;
            _pelvis = null;
            _falling = true;
            _placed = false;
            _behindWall = false;
            _nextHide = 0f;
            Attempt("closing the inventory", () =>
            {
                if (player.IsInventoryOpened)
                {
                    player.GetComponent<GamePlayerOwner>()?.CloseInventoryIfOpen();
                }
            });
            Attempt("letting go of the trigger", () => LetGo(player));
            Attempt("stopping the treatment", () => StopTreatment(player));

            try
            {
                GoLimp(velocity);
                return true;
            }
            catch (Exception exception)
            {
                LogFailure("going limp in the air", exception);
                UndoAll();
                bool weapon = _weaponPutAway;
                _weaponPutAway = false;
                _phase = Phase.Up;
                _player = null;
                if (weapon)
                {
                    Attempt("taking the weapon back", () => player.TrySetLastEquippedWeapon(true));
                }

                return false;
            }
        }

        private static void LetGo(Player player)
        {
            Player.FirearmController firearm = player.HandsController?.TryCast<Player.FirearmController>();
            if (firearm != null)
            {
                firearm.SetTriggerPressed(false);
                if (firearm.IsAiming)
                {
                    firearm.SetAim(false);
                }
            }
        }

        private void HideHands(Player player)
        {
            GameObject held = player.HandsController == null ? null : player.HandsController.ControllerGameObject;
            if (held == null)
            {
                return;
            }

            foreach (Renderer renderer in held.GetComponentsInChildren<Renderer>())
            {
                if (renderer == null || !renderer.enabled || renderer.forceRenderingOff)
                {
                    continue;
                }

                Renderer hidden = renderer;
                Push("weapon picture", () =>
                {
                    if (hidden != null)
                    {
                        hidden.forceRenderingOff = false;
                    }
                });
                hidden.forceRenderingOff = true;
            }
        }

        private void Begin(Player player, bool allowLimp)
        {
            _player = player;
            _timer = 0f;
            _nextHurry = HurryInterval;
            _weaponPutAway = false;
            _keepPose = false;
            _startPosition = player.Position;
            _pelvis = null;
            _phase = Phase.Preparing;

            Attempt("closing the inventory", () =>
            {
                if (player.IsInventoryOpened)
                {
                    player.GetComponent<GamePlayerOwner>()?.CloseInventoryIfOpen();
                }
            });

            Attempt("stopping the treatment", () => StopTreatment(player));

            string reason = allowLimp ? Unsuitable(player) : "turned off in the settings";
            if (reason != null)
            {
                Lie(reason);
                return;
            }

            try
            {
                player.CurrentManagedState?.Cancel();
                Player.AbstractHandsController hands = player.HandsController;
                if (!HandsEmpty(player))
                {
                    player.TrySaveLastItemInHands();
                    _weaponPutAway = true;
                    hands?.FastForwardCurrentState();
                    player.Proceed(true, (Comfort.Common.Callback<IEmptyHandsController>)null);
                }
            }
            catch (Exception exception)
            {
                LogFailure("putting the weapon away", exception);
                Lie("the weapon could not be put away");
            }
        }

        private void TickPreparing()
        {
            string failure = null;
            try
            {
                string reason = Unsuitable(_player);
                bool ready = HandsEmpty(_player);
                bool grounded = _player.MovementContext.IsGrounded;
                if (reason != null)
                {
                    failure = reason;
                }
                else if (ready && grounded)
                {
                    GoLimp();
                    return;
                }
                else if (!ready && _timer > HandsTimeout)
                {
                    failure = "the hands were not empty in time";
                }
                else if (!ready && _timer > _nextHurry)
                {
                    // Putting a long weapon away can take longer than we have.
                    _nextHurry = _timer + HurryInterval;
                    _player.HandsController?.FastForwardCurrentState();
                }
                else if (ready && _timer > LandingTimeout)
                {
                    failure = "still in the air";
                }
            }
            catch (Exception exception)
            {
                LogFailure("going limp", exception);
                UndoAll();
                failure = "going limp failed";
            }

            if (failure != null)
            {
                Lie(failure);
            }
        }

        /// <summary>The fallback: lie down, or crouch where there is no room.</summary>
        private void Lie(string reason)
        {
            _phase = Phase.Lying;
            _pelvis = null;
            Player player = _player;
            if (reason != VehicleReason && reason != StationaryReason)
            {
                Attempt("lying down", () => LieDown(player));
            }
        }

        private const string VehicleReason = "in a vehicle";
        private const string StationaryReason = "at a mounted weapon";

        /// <summary>Why the body cannot be taken over here, or null.</summary>
        internal static string Unsuitable(Player player)
        {
            if (player.BtrState != EPlayerBtrState.Outside)
            {
                return VehicleReason;
            }

            if (player.MovementContext.IsStationaryWeaponInHands)
            {
                return StationaryReason;
            }

            if (player.IsInBufferZone)
            {
                return "in a transit zone";
            }

            string state = player.CurrentStateName.ToString();
            return state.StartsWith("Climb", StringComparison.Ordinal) || state.StartsWith("Vaulting", StringComparison.Ordinal) ? "climbing" : null;
        }

        /// <summary>
        /// Only with the item in hand: Continuous Healing remembers every cancel until the next treatment, and bots get it too.
        /// </summary>
        private static void StopTreatment(Player player)
        {
            if (player.HandsController?.TryCast<Player.MedsController>() != null)
            {
                player.HealthController.CancelApplyingItem();
            }
        }

        private static bool HandsEmpty(Player player)
        {
            Player.AbstractHandsController hands = player.HandsController;
            return hands != null && hands.TryCast<Player.EmptyHandsController>() != null;
        }

        private static void LieDown(Player player)
        {
            MovementContext movement = player.MovementContext;
            movement.IsInPronePose = true;
            if (!movement.IsInPronePose)
            {
                movement.SetPoseLevel(0f, true);
            }
        }

        /// <summary>
        /// Puts the animator straight into the lying state, as the game does when it takes a state back.
        /// Otherwise it goes on from the standing pose it had before the ragdoll and lies down visibly.
        /// </summary>
        internal static void SkipToPose(Player player)
        {
            MovementContext movement = player.MovementContext;
            IAnimator body = player.BodyAnimatorCommon;
            if (movement.IsInPronePose)
            {
                if (movement.States.TryGetValue(EPlayerState.ProneIdle, out BaseMovementState prone) && prone != null && prone.AnimatorStateHash != 0)
                {
                    body.Play(prone.AnimatorStateHash, movement.PlayerAnimator.BaseLayer, 0f);
                }
                else
                {
                    movement.PlayerAnimator.SetProneStateForce();
                }

                // The skipped state would have made the capsule low.
                movement.AdjustCharacterController(true);
            }

            body.Update(0f);
        }

        /// <param name="falling">The speed of a fall. Null: passed out on the ground.</param>
        private void GoLimp(Vector3? falling = null)
        {
            Player player = _player;
            PlayerPoolObject pool = player.GetComponent<PlayerPoolObject>();
            if (pool == null || pool.RigidbodySpawners == null || pool.JointSpawners == null || pool.RigidbodySpawners.Length == 0)
            {
                throw new InvalidOperationException("the player has no ragdoll parts");
            }

            _solidMask = LayerMask.GetMask("Terrain", "HighPolyCollider", "LowPolyCollider", "DoorLowPolyCollider");
            _startPosition = player.Position;
            _head = player.PlayerBones.Head.Original;
            Transform pelvis = player.PlayerBones.Pelvis.Original;
            Vector3 velocity = falling ?? player.Velocity;

            TakeCamera(player);
            FreezePlayer(player);
            RememberBodies(player, pool);

            _ragdoll = null;
            Push("ragdoll", () =>
            {
                CorpseRagdoll ragdoll = _ragdoll;
                _ragdoll = null;
                ragdoll?.StopSimulation();
            });

            _neverStill ??= (Il2CppSystem.Func<bool, float, bool>)new Func<bool, float, bool>((sleeping, time) => false);
            _alwaysVisible ??= (Il2CppSystem.Func<bool>)new Func<bool>(() => true);
            _nothing ??= (Il2CppSystem.Action)new Action(() => { });

            // Not put to sleep: that coroutine would end the simulation and never tell us.
            _ragdoll = new CorpseRagdoll(pool.RigidbodySpawners, pool.JointSpawners, pool.PlayerRigidbodySleepHierarchy, velocity,
                EFTHardSettings.Instance.CorpseMaxDepenetrationVelocity, falling.HasValue ? CollisionDetectionMode.ContinuousDynamic : CollisionDetectionMode.Discrete, player,
                _neverStill, player.PlayerBody, _alwaysVisible, _nothing, true, false);

            _pelvis = pelvis;
            if (falling.HasValue)
            {
                Launch(player, pool, velocity);
            }

            _phase = Phase.Limp;
        }

        /// <summary>Every part gets the speed of the fall, a slow turn forward and an ear for what it hits.</summary>
        private void Launch(Player player, PlayerPoolObject pool, Vector3 velocity)
        {
            _bodies.Clear();
            Vector3 centre = _pelvis.position;
            Vector3 spin = player.Transform.right * FallPitchSpin;
            foreach (RigidbodySpawner spawner in pool.RigidbodySpawners)
            {
                Rigidbody body = spawner.Rigidbody;
                if (body == null)
                {
                    continue;
                }

                _bodies.Add(body);
                body.linearVelocity = velocity + Vector3.Cross(spin, body.worldCenterOfMass - centre);
                body.angularVelocity = spin;
                CuImpact ear = spawner.gameObject.AddComponent<CuImpact>();
                Push("impact reports", () =>
                {
                    if (ear != null)
                    {
                        UnityEngine.Object.Destroy(ear);
                    }
                });
            }

            if (_bodies.Count == 0)
            {
                throw new InvalidOperationException("the ragdoll made no bodies");
            }

            Velocity = velocity;
            Speed = velocity.magnitude;
            _freeSpot = centre;
            if (_head != null && _cameraController != null)
            {
                _viewTurn = _head.rotation * _cameraTurn;
            }

            HideHands(player);
        }

        /// <summary>
        /// Call every frame of a fall, first. True when the body got through a surface: it is then back on the side
        /// it came from, standing still, and <paramref name="speed"/> is how hard it should have hit.
        /// </summary>
        internal bool CatchTunnelling(out float speed)
        {
            speed = 0f;
            Vector3 before = Velocity;
            ReadSpeed();
            Vector3 now = _pelvis.position;
            if (!_behindWall)
            {
                if (Physics.Linecast(_freeSpot, now, out RaycastHit hit, _solidMask, QueryTriggerInteraction.Ignore))
                {
                    _behindWall = true;
                    _wallSince = Time.time;
                    _wallSpot = hit.point + hit.normal * 0.35f;
                    _wallSpeed = Mathf.Abs(Vector3.Dot(before, hit.normal));
                }

                _freeSpot = _behindWall ? _freeSpot : now;
                return false;
            }

            if (!Physics.Linecast(_wallSpot, now, _solidMask, QueryTriggerInteraction.Ignore))
            {
                _behindWall = false;
                _freeSpot = now;
                return false;
            }

            if (Time.time - _wallSince < BehindWallSeconds)
            {
                return false;
            }

            _behindWall = false;
            speed = _wallSpeed;
            CarryTo(_wallSpot);
            return true;
        }

        private void ReadSpeed()
        {
            float fastest = 0f;
            foreach (Rigidbody body in _bodies)
            {
                if (body == null)
                {
                    continue;
                }

                Transform bone = body.transform;
                if (bone == _pelvis)
                {
                    Velocity = body.linearVelocity;
                    fastest = Mathf.Max(fastest, Velocity.magnitude);
                }
                else if (bone == _head)
                {
                    fastest = Mathf.Max(fastest, body.linearVelocity.magnitude);
                }
            }

            Speed = fastest;
        }

        /// <summary>Moves the whole limp body in the pose it has and stops it.</summary>
        internal void CarryTo(Vector3 pelvis)
        {
            Vector3 way = pelvis - _pelvis.position;
            List<KeyValuePair<Transform, Pose>> poses = WorldPoses();
            for (int i = 0; i < poses.Count; i++)
            {
                Pose pose = poses[i].Value;
                poses[i] = new KeyValuePair<Transform, Pose>(poses[i].Key, new Pose(pose.position + way, pose.rotation));
            }

            ApplyWorldPoses(poses);
            StopBodies();
            Physics.SyncTransforms();
            Velocity = Vector3.zero;
            Speed = 0f;
            _freeSpot = pelvis;
            _behindWall = false;
        }

        private void StopBodies()
        {
            foreach (Rigidbody body in _bodies)
            {
                if (body != null)
                {
                    body.linearVelocity = Vector3.zero;
                    body.angularVelocity = Vector3.zero;
                }
            }
        }

        /// <summary>
        /// Puts the player itself, which stayed behind in the air, on safe ground at the resting body. The body does
        /// not move. Getting up later starts from there.
        /// </summary>
        internal void PlaceUnderBody(Player player, Vector3 lastSafe)
        {
            if (!FindPlace(out Vector3 ground))
            {
                if (UnityEngine.AI.NavMesh.SamplePosition(_pelvis.position, out UnityEngine.AI.NavMeshHit near, NavMeshReach, UnityEngine.AI.NavMesh.AllAreas))
                {
                    ground = near.position + Vector3.up * 0.03f;
                }
                else
                {
                    ground = lastSafe;
                }
            }

            List<KeyValuePair<Transform, Pose>> poses = WorldPoses();
            player.Teleport(ground);
            player.MovementContext.ResetFlying();
            ApplyWorldPoses(poses);
            StopBodies();
            Physics.SyncTransforms();
            _startPosition = ground;
            _placed = true;
        }

        /// <summary>The body itself is in free space, so every place is judged from it.</summary>
        private bool FindPlace(out Vector3 ground)
        {
            Vector3 pelvis = _pelvis.position + Vector3.up * 0.1f;
            foreach (float height in new[] { CrouchHeight, ProneHeight })
            {
                foreach (float distance in new[] { 0f, 0.35f, 0.7f, 1.1f })
                {
                    int ways = distance > 0f ? 8 : 1;
                    for (int i = 0; i < ways; i++)
                    {
                        Vector3 near = pelvis + Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward * distance;
                        if ((distance <= 0f || !Physics.Linecast(pelvis, near, _solidMask, QueryTriggerInteraction.Ignore)) && TryStand(near, pelvis, height, out ground))
                        {
                            return true;
                        }
                    }
                }
            }

            ground = default;
            return false;
        }

        private void TakeCamera(Player player)
        {
            _cameraController = player.GetComponent<PlayerCameraController>();
            Camera camera = _cameraController == null ? null : _cameraController.Camera;
            if (camera == null)
            {
                _cameraController = null;
                _log.LogWarning("Casualties Unescaped: no player camera found, the view will not follow the body.");
                return;
            }

            PlayerCameraController controller = _cameraController;
            bool external = controller.ExternalControl;
            Transform view = camera.transform;
            Vector3 position = view.localPosition;
            Quaternion rotation = view.localRotation;
            Push("camera", () =>
            {
                _cameraController = null;
                if (controller != null)
                {
                    controller.ExternalControl = external;
                }

                if (view != null)
                {
                    view.localPosition = position;
                    view.localRotation = rotation;
                }
            });

            // The view keeps the place it has relative to the head right now, whatever way the bone's axes point.
            Quaternion toHead = Quaternion.Inverse(_head.rotation);
            _cameraOffset = toHead * (view.position - _head.position);
            _cameraTurn = toHead * view.rotation;
            controller.ExternalControl = true;
        }

        /// <summary>
        /// Stops everything that would pose or move the body. The capsule stays on: grenades look for it
        /// to find the player, so without it a sleeping player could not be hurt by them.
        /// </summary>
        private void FreezePlayer(Player player)
        {
            // LateUpdate runs IK and mouse look. Health is ticked by the game's own update queue instead.
            bool enabled = player.enabled;
            Push("player component", () => player.enabled = enabled);
            player.enabled = false;

            Player.EAnimatorMask mask = player.EnabledAnimators;
            Push("animator mask", () => player.EnabledAnimators = mask);
            player.EnabledAnimators = (Player.EAnimatorMask)0;

            IAnimator body = player.BodyAnimatorCommon;
            if (body != null)
            {
                bool bodyEnabled = body.enabled;
                Push("body animator", () => body.enabled = bodyEnabled);
                body.enabled = false;
            }

            SimpleCharacterController controller = player.CharacterController?.TryCast<SimpleCharacterController>();
            if (controller == null)
            {
                throw new InvalidOperationException("unknown character controller");
            }

            bool ignored = controller.IsMoveIgnored;
            Push("movement", () => controller.IsMoveIgnored = ignored);
            controller.IsMoveIgnored = true;

            PlayerOverlapManager overlap = player.POM;
            if (overlap != null)
            {
                TurnOff(overlap.CameraCollider);
                foreach (Collider head in overlap._headColliders)
                {
                    TurnOff(head);
                }
            }
        }

        private void TurnOff(Collider collider)
        {
            if (collider == null || !collider.enabled)
            {
                return;
            }

            Push("overlap collider", () =>
            {
                if (collider != null)
                {
                    collider.enabled = true;
                }
            });
            collider.enabled = false;
        }

        private void RememberBodies(Player player, PlayerPoolObject pool)
        {
            _poses.Clear();
            _colliders.Clear();
            int hitLayer = LayerMask.NameToLayer("HitCollider");
            int bodyLayer = LayerMask.NameToLayer("Deadbody");
            bool keepLayer = CollidesWithWorld(hitLayer);
            Collider capsule = player.CharacterController.GetCollider();

            foreach (ArmorPlateCollider plate in player.PlayerBones.ArmorPlateColliders)
            {
                if (plate == null)
                {
                    continue;
                }

                GameObject plateObject = plate.gameObject;
                bool active = plateObject.activeSelf;
                Push("armor plate", () =>
                {
                    if (plateObject != null)
                    {
                        plateObject.SetActive(active);
                    }
                });
            }

            foreach (RigidbodySpawner spawner in pool.RigidbodySpawners)
            {
                Transform bone = spawner.transform;
                _poses.Add(new BodyPose
                {
                    Bone = bone,
                    LocalPosition = bone.localPosition,
                    LocalRotation = bone.localRotation
                });

                GameObject boneObject = spawner.gameObject;
                int layer = boneObject.layer;
                if (!keepLayer && layer != bodyLayer)
                {
                    Push("layer", () =>
                    {
                        if (boneObject != null)
                        {
                            boneObject.layer = layer;
                        }
                    });
                    boneObject.layer = bodyLayer;
                }

                foreach (Collider collider in boneObject.GetComponents<Collider>())
                {
                    if (capsule == null || collider == null || collider == capsule || Physics.GetIgnoreCollision(collider, capsule))
                    {
                        continue;
                    }

                    _colliders.Add(collider);
                    Physics.IgnoreCollision(collider, capsule, true);
                }
            }

            Push("capsule collisions", () =>
            {
                foreach (Collider collider in _colliders)
                {
                    if (collider != null && capsule != null)
                    {
                        Physics.IgnoreCollision(collider, capsule, false);
                    }
                }

                _colliders.Clear();
            });

            Push("pose", () =>
            {
                if (_keepPose)
                {
                    return;
                }

                foreach (BodyPose pose in _poses)
                {
                    if (pose.Bone != null)
                    {
                        pose.Bone.localPosition = pose.LocalPosition;
                        pose.Bone.localRotation = pose.LocalRotation;
                    }
                }
            });

            foreach (CharacterJointSpawner spawner in pool.JointSpawners)
            {
                CharacterJointSpawner joint = spawner;
                CharacterJoint existing = joint._joint == null ? null : joint._joint.TryCast<CharacterJoint>();
                if (joint._joint == null)
                {
                    Push("joint", joint.Remove);
                    continue;
                }

                bool preprocessing = joint._joint.enablePreprocessing;
                bool projection = existing != null && existing.enableProjection;
                float mass = joint._joint.massScale;
                float connectedMass = joint._joint.connectedMassScale;
                Push("joint", () =>
                {
                    if (joint._joint == null)
                    {
                        return;
                    }

                    joint._joint.enablePreprocessing = preprocessing;
                    joint._joint.massScale = mass;
                    joint._joint.connectedMassScale = connectedMass;
                    if (existing != null)
                    {
                        existing.enableProjection = projection;
                    }
                });
            }

            foreach (RigidbodySpawner spawner in pool.RigidbodySpawners)
            {
                RigidbodySpawner owner = spawner;
                Rigidbody before = owner.Rigidbody;
                if (before == null)
                {
                    Push("rigidbody", () =>
                    {
                        Rigidbody created = owner.Rigidbody;
                        if (created != null)
                        {
                            PhysicsExtensions.UpdateController.UnsupportRigidbody(created);
                            created.collisionDetectionMode = CollisionDetectionMode.Discrete;
                            created.isKinematic = true;
                        }
                    });
                    continue;
                }

                CollisionDetectionMode detection = before.collisionDetectionMode;
                float depenetration = before.maxDepenetrationVelocity;
                Push("rigidbody", () =>
                {
                    if (before == null)
                    {
                        return;
                    }

                    PhysicsExtensions.UpdateController.UnsupportRigidbody(before);
                    before.collisionDetectionMode = detection;
                    before.maxDepenetrationVelocity = depenetration;
                    before.isKinematic = true;
                });
            }
        }

        private static bool CollidesWithWorld(int layer)
        {
            return layer >= 0 && !Physics.GetIgnoreLayerCollision(layer, LayerMask.NameToLayer("Terrain"))
                              && !Physics.GetIgnoreLayerCollision(layer, LayerMask.NameToLayer("LowPolyCollider"));
        }

        /// <summary>Stands the player where the body lies, or as near to it as there is room.</summary>
        /// <param name="anywhere">Dead or handed back in the middle of a fall: there may be no ground at all.</param>
        private void MoveTo(Player player, Vector3 pelvis, bool anywhere)
        {
            Vector3 target = anywhere ? pelvis : _startPosition;
            foreach (float share in new[] { 1f, 0.66f, 0.33f })
            {
                if (anywhere && share < 1f)
                {
                    break;
                }

                Vector3 from = anywhere ? pelvis + Vector3.up * 0.1f : _startPosition + Vector3.up * 0.8f;
                if (TryStand(Vector3.Lerp(_startPosition, pelvis, share), from, CrouchHeight, out Vector3 ground))
                {
                    target = ground;
                    break;
                }
            }

            player.Teleport(target);
            player.MovementContext.ResetFlying();
        }

        private bool TryStand(Vector3 near, Vector3 from, float height, out Vector3 ground)
        {
            ground = near;
            if (!Physics.Raycast(near + Vector3.up * 0.3f, Vector3.down, out RaycastHit hit, 2f, _solidMask, QueryTriggerInteraction.Ignore) || hit.normal.y < 0.6f)
            {
                return false;
            }

            ground = hit.point + Vector3.up * 0.03f;
            Vector3 low = ground + Vector3.up * (CapsuleRadius + 0.05f);
            Vector3 high = ground + Vector3.up * Mathf.Max(CapsuleRadius + 0.05f, height - CapsuleRadius);
            return !Physics.CheckCapsule(low, high, CapsuleRadius, _solidMask, QueryTriggerInteraction.Ignore)
                   && !Physics.Linecast(from, high, _solidMask, QueryTriggerInteraction.Ignore);
        }

        private List<KeyValuePair<Transform, Pose>> WorldPoses()
        {
            var poses = new List<KeyValuePair<Transform, Pose>>();
            Attempt("reading the pose", () =>
            {
                foreach (BodyPose pose in _poses)
                {
                    if (pose.Bone != null)
                    {
                        poses.Add(new KeyValuePair<Transform, Pose>(pose.Bone, new Pose(pose.Bone.position, pose.Bone.rotation)));
                    }
                }
            });
            return poses;
        }

        private static void ApplyWorldPoses(List<KeyValuePair<Transform, Pose>> poses)
        {
            // Twice, because the list does not promise parents before children.
            for (int pass = 0; pass < 2; pass++)
            {
                foreach (KeyValuePair<Transform, Pose> pose in poses)
                {
                    if (pose.Key != null)
                    {
                        pose.Key.SetPositionAndRotation(pose.Value.position, pose.Value.rotation);
                    }
                }
            }
        }

        private void Push(string what, Action undo)
        {
            _undo.Push(new KeyValuePair<string, Action>(what, undo));
        }

        private void UndoAll()
        {
            while (_undo.Count > 0)
            {
                KeyValuePair<string, Action> step = _undo.Pop();
                Attempt("restoring the " + step.Key, step.Value);
            }

            _ragdoll = null;
            _pelvis = null;
            _head = null;
            _cameraController = null;
            _poses.Clear();
            _bodies.Clear();
            _falling = false;
        }

        private void Attempt(string what, Action action)
        {
            try
            {
                action();
            }
            catch (Exception exception)
            {
                LogFailure(what, exception);
            }
        }

        private void LogFailure(string what, Exception exception)
        {
            _log.LogError($"Casualties Unescaped: {what} failed: {exception}");
        }
    }
}
