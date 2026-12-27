using System;
using System.Collections.Generic;
using BepInEx.Logging;
using CasualtiesUnescaped.Coop;
using EFT;
using EFT.Ballistics;
using EFT.HealthSystem;
using EFTEffectManager;
using UnityEngine;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// Falling too fast makes the body go limp in the air. Each part is then hurt by what it really hits, with
    /// the numbers of Limb.ImpactDamage in C:U, and you get up once you lie still and the shock is over.
    /// <para>
    /// C:U measures everything in jumps: a jump there is 26 units a second and you go limp at two of them. For the
    /// force of a hit, two jumps are the speed after Tarkov's own safe height, three metres. Going limp takes more
    /// here (Limp Fall Speed); below that the fall and its damage stay Tarkov's.
    /// </para>
    /// </summary>
    internal sealed class CuFall
    {
        private const float Jump = 26f;
        private const float SafeFallSpeed = 7.67f;
        private const float ForcePerSpeed = 2f * Jump / SafeFallSpeed;

        // C:U, Body.Ragdoll and Body.Stand: 20 shock when you drop, up again below 10. It loses 10 a second.
        private const float StartShock = 20f;
        private const float UpBelowShock = 10f;
        private const float ShockPerSecond = 10f;

        private const float LeastDrop = 2f;
        private const float SampleSeconds = 0.1f;
        private const float FastestReal = 80f;
        private const float GatherSeconds = 0.1f;
        private const float RestSpeed = 0.35f;
        private const float RestSeconds = 0.5f;
        private const float RestlessLimit = 8f;
        private const float FallLimit = 15f;
        private const float DeepestFall = 300f;
        private const float BlinkSeconds = 0.6f;
        private const float QuietAfter = 1f;

        /// <summary>Losing this much speed at once without any contact reported means the reports do not work.</summary>
        private const float SilentStop = 5f;

        private const float HeavyBleedAbove = 13f;
        private const float LightBleedAbove = 3f;
        private const float BruisePainShare = 0.25f;
        private const float BruisePainLimit = 74f;

        private const float TripDeafSeconds = 0.1f;

        private const string HeadSound = "headhit.ogg";
        private const string LongRing = "tinnituslong.ogg";
        private const float HeadVolume = 0.7f;
        private const float RingVolume = 0.35f;
        private const float HeadRingSeconds = 4.4f;
        private const float LongRingSeconds = 11.5f;
        private const float RingFade = 3f;

        private static readonly string[] Sounds =
        {
            HeadSound, LongRing, "dislocation.ogg", "BoneBreak1.ogg", "BoneBreak2.ogg", "BoneBreak3.ogg",
            "bodyFall1.ogg", "bodyFall2.ogg", "bodyFall3.ogg", "bodyFall4.ogg", "bodyFall5.ogg"
        };

        private struct Sample
        {
            internal float Time;
            internal Vector3 Position;
        }

        private struct Impact
        {
            internal float Force;
            internal float Due;
        }

        // A drunk who trips: slow, and what it hits only bruises. Faster than this is a real fall, down the stairs or worse.
        private const float FastestTrip = 4.5f;
        private const float RealFallSpeed = 10f;
        private const float TripForceLimit = 40f;
        private const float TripPainShare = 0.4f;
        private const float TripPainLimit = 30f;
        private const float TripDamageShare = 0.05f;
        private const float MostTripDamage = 5f;
        private const float TripLeaves = 15f;

        private readonly CuConfig _config;
        private readonly ManualLogSource _log;
        private readonly CuVitals _vitals;
        private readonly CuConsciousness _mind;
        private readonly CuConcussion _concussion;
        private readonly CuGlass _gear;
        private readonly CuLimpBody _limp;
        private readonly Queue<Sample> _samples = new Queue<Sample>();
        private readonly Dictionary<EBodyPart, Impact> _impacts = new Dictionary<EBodyPart, Impact>();
        private readonly Dictionary<EBodyPart, float> _tornSkin = new Dictionary<EBodyPart, float>();
        private readonly List<EBodyPart> _ready = new List<EBodyPart>();

        private Vector3 _last;
        private Vector3 _safe;
        private bool _hasSafe;
        private float _highest;
        private bool _gaveUp;

        private bool _active;
        private bool _trip;
        private float _tripDamage;
        private bool _landed;
        private bool _placed;
        private float _shock;
        private float _started;
        private float _firstHit;
        private float _still;
        private float _blink;
        private float _quietUntil;
        private float _deafUntil;
        private float _nextThud;
        private float _startHeight;
        private int _contacts;
        private Vector3 _lastVelocity;
        private float _ringLeft;
        private bool _longRing;

        /// <summary>Tarkov's own fall damage can be held back. Without that nobody goes limp in the air.</summary>
        internal static bool HookReady { get; set; }

        /// <summary>Set while this deals its own damage: the general rules for hits must not add to it.</summary>
        internal bool Hurting { get; private set; }

        /// <summary>From going limp until ready to get up.</summary>
        internal bool Active => _active;

        /// <summary>Eyes closed for the moment in which the body is given back.</summary>
        internal bool Blinking => _active && _blink > 0f;

        /// <summary>0 to 1: how deaf the ringing makes you right now.</summary>
        internal float Deafness => Mathf.Clamp01(_ringLeft / RingFade);

        /// <summary>Tarkov's own fall damage would come on top of ours.</summary>
        internal bool ReplacesFallDamage => _active || Time.time < _quietUntil;

        internal CuFall(CuConfig config, ManualLogSource log, CuVitals vitals, CuConsciousness mind,
            CuConcussion concussion, CuGlass gear, CuLimpBody limp)
        {
            _config = config;
            _log = log;
            _vitals = vitals;
            _mind = mind;
            _concussion = concussion;
            _gear = gear;
            _limp = limp;
        }

        internal void Reset()
        {
            End();
            StopRinging();
            _samples.Clear();
            _hasSafe = false;
            _gaveUp = false;
            _quietUntil = 0f;
        }

        /// <summary>Call every frame while alive, right before the limp body.</summary>
        /// <param name="able">False while dying, in a last stand, or where a limp body could break something.</param>
        internal void Tick(Player player, bool able, bool dying)
        {
            TickRinging();
            if (_active)
            {
                if (!_limp.IsFalling)
                {
                    // Released by someone else, for example the end of the raid.
                    End();
                    return;
                }

                TickLimp(player, dying);
                return;
            }

            WatchAir(player, able);
        }

        /// <summary>Legs that give way while running: limp, forward and to the ground, with bruises at most.</summary>
        /// <returns>False when that is not possible now.</returns>
        internal bool Trip(Player player, bool able)
        {
            if (_active || _limp.IsDown || !able || !_mind.Conscious || !player.MovementContext.IsGrounded
                || !HookReady || !_config.FallLimp.Value || !_config.LimpBody.Value || CuLimpBody.Unsuitable(player) != null)
            {
                return false;
            }

            Vector3 running = player.Velocity;
            running.y = 0f;
            _safe = player.Position;
            _hasSafe = true;
            _highest = player.Position.y;
            Begin(player, Vector3.ClampMagnitude(running, FastestTrip), true);
            _deafUntil = Time.time + TripDeafSeconds;
            return _active;
        }

        private void WatchAir(Player player, bool able)
        {
            Vector3 position = player.Position;
            float now = Time.time;
            float step = Vector3.Distance(position, _last);
            _last = position;

            if (player.MovementContext.IsGrounded)
            {
                _safe = position;
                _hasSafe = true;
                _gaveUp = false;
                _samples.Clear();
                _highest = position.y;
                return;
            }

            // Being moved by the game is not falling.
            if (step > FastestReal * Mathf.Max(Time.deltaTime, 0.02f))
            {
                _samples.Clear();
                _highest = position.y;
            }

            _highest = _samples.Count == 0 ? position.y : Mathf.Max(_highest, position.y);
            _samples.Enqueue(new Sample { Time = now, Position = position });
            while (_samples.Count > 2 && now - _samples.Peek().Time > SampleSeconds)
            {
                _samples.Dequeue();
            }

            Sample oldest = _samples.Peek();
            float seconds = now - oldest.Time;
            if (!able || !HookReady || _gaveUp || !_config.FallLimp.Value || seconds < 0.03f || _highest - position.y < LeastDrop
                || !(player.ActiveHealthController.DamageCoeff > 0f) || _limp.IsSettling)
            {
                return;
            }

            // The average of the last moment, brought up to now.
            Vector3 velocity = (position - oldest.Position) / seconds + Physics.gravity * (seconds * 0.5f);
            if (-velocity.y < _config.FallSpeed.Value || CuLimpBody.Unsuitable(player) != null)
            {
                return;
            }

            Begin(player, velocity);
        }

        private void Begin(Player player, Vector3 velocity, bool trip = false)
        {
            foreach (string sound in Sounds)
            {
                CasualtiesUnescapedPlugin.Soundtrack?.Prepare(sound);
            }

            // C:U screams at 2.25 jumps, a little above the speed at which you go limp.
            CuBodyActs.SayPain();
            _impacts.Clear();
            _tornSkin.Clear();
            _contacts = 0;
            _landed = _placed = false;
            _still = _blink = 0f;
            _shock = StartShock;
            _started = Time.time;
            _deafUntil = 0f;
            _startHeight = player.Position.y;
            _lastVelocity = velocity;
            _trip = trip;
            _tripDamage = 0f;
            _samples.Clear();
            CuImpact.Report = OnContact;
            _active = _limp.BeginFall(player, velocity);
            if (!_active)
            {
                // Tarkov's own fall damage takes over.
                CuImpact.Report = null;
                _gaveUp = true;
                return;
            }
        }

        private void TickLimp(Player player, bool dying)
        {
            float now = Time.time;
            float dt = Time.deltaTime;
            _shock = Mathf.Max(0f, _shock - ShockPerSecond * dt);
            WatchForSilentStop();
            if (_limp.CatchTunnelling(out float through))
            {
                OnContact(EBodyPart.Stomach, through);
                OnContact(EBodyPart.Chest, through);
            }

            Resolve(player, dying);
            if (!_landed && (now - _started > FallLimit || _startHeight - _limp.Position.y > DeepestFall))
            {
                Lost();
                return;
            }

            if (!_landed)
            {
                return;
            }

            _still = _limp.Speed < RestSpeed ? _still + dt : 0f;
            bool rests = _still >= RestSeconds || now - _firstHit > RestlessLimit;
            if (!_placed && rests)
            {
                // Now, not when getting up: whoever lies there for long must also be there for grenades and bots.
                _placed = true;
                _limp.PlaceUnderBody(player, _hasSafe ? _safe : player.Position);
            }

            if (!_placed || _shock >= UpBelowShock || _impacts.Count > 0 || !_mind.Conscious || dying)
            {
                _blink = 0f;
                return;
            }

            _blink += dt;
            if (_blink >= BlinkSeconds)
            {
                End();
            }
        }

        /// <summary>Out of the map or falling for ever: back to where you last stood.</summary>
        private void Lost()
        {
            _log.LogWarning($"Casualties Unescaped: the body found no ground at {_limp.Position}, putting you back to {_safe}.");
            _limp.CarryTo(_hasSafe ? _safe + Vector3.up : _limp.Position);
            _lastVelocity = Vector3.zero;
            _landed = true;
            _firstHit = Time.time;
            _shock = StartShock;
        }

        private void End()
        {
            if (_active)
            {
                _quietUntil = Time.time + QuietAfter;
            }

            _active = false;
            _blink = 0f;
            _impacts.Clear();
            _samples.Clear();
            CuImpact.Report = null;
        }

        /// <summary>The way out when the engine reports no contacts at all: the body still stops.</summary>
        private void WatchForSilentStop()
        {
            Vector3 velocity = _limp.Velocity;
            float lost = (_lastVelocity - velocity).magnitude;
            _lastVelocity = velocity;
            if (_contacts > 0 || lost < SilentStop || Time.time < _deafUntil || Time.time - _started < 0.1f)
            {
                return;
            }

            _log.LogWarning("Casualties Unescaped: the body stopped without a reported contact, guessing what it hit.");
            OnContact(UnityEngine.Random.value < 0.5f ? EBodyPart.LeftLeg : EBodyPart.RightLeg, lost);
            OnContact(EBodyPart.Stomach, lost);
            OnContact(EBodyPart.Chest, lost);
        }

        /// <summary>Runs inside the physics step, so it only takes notes and starts sounds.</summary>
        private void OnContact(EBodyPart part, float speed)
        {
            float now = Time.time;
            if (!_active || now < _deafUntil)
            {
                return;
            }

            _contacts++;
            if (!_landed)
            {
                _landed = true;
                _firstHit = now;
            }

            float force = speed * ForcePerSpeed;
            if (force > 13f && now >= _nextThud)
            {
                _nextThud = now + 0.25f;
                CuCoop.PlayBodySound($"bodyFall{UnityEngine.Random.Range(1, 6)}.ogg",
                    Mathf.Clamp(force / 80f, 0.25f, 1f));
            }

            if (force <= Jump)
            {
                return;
            }

            // A leg is several bones here but one part in Tarkov: only the hardest of their hits counts.
            if (!_impacts.TryGetValue(part, out Impact impact))
            {
                impact.Due = now + GatherSeconds;
            }

            impact.Force = Mathf.Max(impact.Force, force);
            _impacts[part] = impact;
        }

        private void Resolve(Player player, bool dying)
        {
            _ready.Clear();
            foreach (KeyValuePair<EBodyPart, Impact> pair in _impacts)
            {
                if (Time.time >= pair.Value.Due)
                {
                    _ready.Add(pair.Key);
                }
            }

            foreach (EBodyPart part in _ready)
            {
                float force = _impacts[part].Force;
                _impacts.Remove(part);
                Hurting = true;
                try
                {
                    if (_trip && force < Mathf.Max(RealFallSpeed, _config.FallSpeed.Value) * ForcePerSpeed)
                    {
                        Bruise(player, part, force, dying);
                    }
                    else
                    {
                        Hurt(player, part, force, dying);
                    }
                }
                catch (Exception exception)
                {
                    _log.LogError($"Casualties Unescaped: an impact on {part} failed: {exception}");
                }
                finally
                {
                    Hurting = false;
                }
            }
        }

        /// <summary>
        /// The ground after a drunken trip. Pain anywhere, a few points of health from arms and legs only, and never
        /// from a part that is badly hurt already. No bleeding, no broken bones, no knockout.
        /// </summary>
        private void Bruise(Player player, EBodyPart part, float force, bool dying)
        {
            force = Mathf.Min(force, TripForceLimit);
            CuBodyActs.Shake(force / 160f, 0.5f);
            ActiveHealthController health = player.ActiveHealthController;
            if (!dying && health.IsAlive && health.DamageCoeff > 0f && _config.FallDamage.Value > 0f)
            {
                _vitals.HurtPart(part, force * TripPainShare, TripPainLimit);
                float room = Mathf.Min(MostTripDamage - _tripDamage, health.GetBodyPartHealth(part).Current - TripLeaves);
                if (EffectsManager.IsLimb(part) && room > 0f)
                {
                    float points = Mathf.Min(room, force * TripDamageShare);
                    _tripDamage += points;
                    health.ChangeHealth(part, -points, new DamageInfo { DamageType = EDamageType.Fall, Damage = points });
                }
            }
        }

        /// <summary>C:U's Limb.ImpactDamage. Muscle and skin are both health here.</summary>
        private void Hurt(Player player, EBodyPart part, float force, bool dying)
        {
            ActiveHealthController health = player.ActiveHealthController;
            float armour = 1f + 0.5f * (1f - _gear.GearLeaves(player, part));
            bool head = part == EBodyPart.Head;
            bool limb = EffectsManager.IsLimb(part);
            float left = health.GetBodyPartHealth(part).Normalized;

            CuBodyActs.Shake(Mathf.Clamp(force / 160f, 0.15f, 1f), 0.6f);
            _shock = Mathf.Min(StartShock * 2f, _shock + force * 0.05f / armour);

            float hurt = force * 0.33f / armour;
            float bleed = 0f;
            if (force > UnityEngine.Random.Range(Jump * 1.55f, Jump * 4.4f) * (left < 0.5f ? 0.632f : 1f))
            {
                _tornSkin.TryGetValue(part, out float torn);
                torn = Mathf.Min(100f, torn + force * 0.33f / armour);
                _tornSkin[part] = torn;
                hurt += force * 0.33f / armour;
                if (force > Jump * 2.6f)
                {
                    bleed = UnityEngine.Random.Range(0f, torn * 0.4f);
                }
            }

            float brittle = Mathf.Clamp01(left + 0.5f);
            bool dislocated = force > UnityEngine.Random.Range(Jump * 3.5f, Jump * 5f) * brittle;
            bool broken = force > UnityEngine.Random.Range(Jump * 4f, Jump * 7f) * brittle;
            float inside = 0f;
            if (broken)
            {
                hurt += 33f;
                bleed += UnityEngine.Random.Range(0f, 20f);
                inside += limb ? 10f : 34f;
            }

            if (!limb && force > Jump * 2f && UnityEngine.Random.value < 0.66f)
            {
                inside += force * 0.22f / armour;
            }

            if (broken)
            {
                CuCoop.PlayBodySound($"BoneBreak{UnityEngine.Random.Range(1, 4)}.ogg", 0.8f);
            }
            else if (dislocated)
            {
                CuCoop.PlayBodySound("dislocation.ogg", 0.8f);
            }

            if (head && force > Jump * 1.8f)
            {
                Ring(force > Jump * 3.2f);
            }

            float points = hurt * 0.01f * health.GetBodyPartHealth(part).Maximum * _config.FallDamage.Value;
            if (dying || _config.FallDamage.Value <= 0f || !(health.DamageCoeff > 0f) || !health.IsAlive)
            {
                return;
            }

            // Wounds first: a part that is destroyed can no longer break.
            if (limb && (broken || dislocated) && !EffectsManager.IsFractured(health, part))
            {
                // Tarkov knows no dislocation. A broken limb is the nearest thing.
                EffectsManager.ApplyFracture(health, part);
            }

            bool heavy = bleed > HeavyBleedAbove;
            if (bleed > LightBleedAbove && !(heavy ? EffectsManager.HasEffect<IHeavyBleeding>(health, part)
                    : EffectsManager.IsBleeding(health, part)))
            {
                EffectsManager.ApplyBleed(health, part, heavy);
            }

            _vitals.Bones.OnFall(part, broken, dislocated, _vitals, _config);
            _vitals.HurtInside(inside);
            _vitals.HurtPart(part, force * BruisePainShare / armour, BruisePainLimit);
            _vitals.AddAdrenaline(force * 0.075f / armour);
            if (head)
            {
                float brain = (force > Jump * 1.8f ? force * 0.04f : 0f) + (force > Jump * 3.2f ? force * 0.12f : 0f)
                              + (UnityEngine.Random.value < 0.25f ? force * 0.025f : 0f);
                _vitals.Blood.HurtBrain(brain / armour);
                _vitals.Skull.Jolt(force * 0.6f / armour, _config);
                _mind.Knock(force * 1.6f / armour);
                _concussion.OnHeadHit(points);
            }

            // Last, since this can kill. The dying code then takes over as for any other death.
            EffectsManager.DamagePart(health, part, points, EDamageType.Fall);
        }

        internal void Ring(bool hard)
        {
            // C:U plays it past its mixer, so that it stays clear while everything else is dull.
            CasualtiesUnescapedPlugin.Soundtrack?.PlayOwn(HeadSound, HeadVolume, false);
            _ringLeft = Mathf.Max(_ringLeft, hard ? LongRingSeconds : HeadRingSeconds);
            if (hard && !_longRing)
            {
                _longRing = true;
                CasualtiesUnescapedPlugin.Soundtrack?.PlayOwn(LongRing, RingVolume, false);
            }
        }

        private void TickRinging()
        {
            if (_ringLeft <= 0f)
            {
                return;
            }

            _ringLeft -= Time.deltaTime;
            if (_longRing)
            {
                CasualtiesUnescapedPlugin.Soundtrack?.SetOwnVolume(LongRing, RingVolume * Deafness);
            }

            if (_ringLeft <= 0f)
            {
                StopRinging();
            }
        }

        private void StopRinging()
        {
            _ringLeft = 0f;
            if (_longRing)
            {
                _longRing = false;
                CasualtiesUnescapedPlugin.Soundtrack?.StopOwn(LongRing);
            }
        }
    }
}
