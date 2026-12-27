using CasualtiesUnescaped.Coop;
using EFT;
using EFTEffectManager;
using UnityEngine;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// Broken ribs and a broken spine. Tarkov only breaks arms and legs. The looks come from C:U's fractured ribs
    /// (less breath, weak arms) and dislocated spine (weak from the waist down, moving hurts). No splint helps:
    /// both mend by themselves, twice as fast lying down.
    /// </summary>
    internal sealed class CuSkeleton
    {
        private const float RibsSeconds = 720f;
        private const float SpineSeconds = 900f;
        private const float LyingFactor = 2f;

        // Alone this never stops the breathing. Together with a hard blow or morphine it can.
        private const float RibsBreath = 35f;

        // Mild hypoxemia, worse when out of breath, but above the 80 where the brain starts to suffer.
        private const float RibsOxygen = 88f;
        private const float TiredOxygen = 7f;

        private const float RibsAche = 22f;
        private const float SpineAche = 30f;
        private const float RunPainPerSecond = 2f;
        private const float RunPainLimit = 48f;
        private const float WalkPainPerSecond = 2.5f;
        private const float WalkPainLimit = 55f;
        private const float WalkSpeed = 0.3f;
        private const float RunStaminaPerSecond = 0.02f;

        private const float BreakPainLimit = 72f;

        private const float HardBlow = 57f;
        private const float StabDamage = 15f;

        private float _nextCough;

        /// <summary>Seconds until it has mended.</summary>
        internal float RibsLeft { get; private set; }

        internal float SpineLeft { get; private set; }

        internal bool RibsBroken => RibsLeft > 0f;

        internal bool SpineBroken => SpineLeft > 0f;

        internal float BreathLoss => RibsBroken ? RibsBreath : 0f;

        internal float ChestAche => RibsBroken ? RibsAche : 0f;

        internal float BackAche => SpineBroken ? SpineAche : 0f;

        /// <param name="tired">0 to 1, one with no stamina left.</param>
        internal float MostOxygen(float tired)
        {
            return RibsBroken ? RibsOxygen - TiredOxygen * tired : 100f;
        }

        /// <summary>A new raid or a last stand.</summary>
        internal void Heal()
        {
            RibsLeft = SpineLeft = 0f;
            _nextCough = 0f;
        }

        /// <summary>Anything that got through to the body.</summary>
        internal void OnHit(HitInfo hit, CuVitals v, CuConfig config)
        {
            bool chest = hit.BodyPart == EBodyPart.Chest;
            const EDamageType blasts = EDamageType.Explosion | EDamageType.Landmine | EDamageType.Artillery
                                       | EDamageType.ThermobaricExplosion;
            const EDamageType solid = blasts | EDamageType.Bullet | EDamageType.GrenadeFragment | EDamageType.Melee
                                      | EDamageType.Sniper | EDamageType.SniperBlackDivision | EDamageType.MachineGunner
                                      | EDamageType.Btr | EDamageType.Blunt | EDamageType.Impact | EDamageType.Fall;
            if ((!chest && hit.BodyPart != EBodyPart.Stomach) || (hit.DamageType & solid) == 0)
            {
                return;
            }

            float blast = (hit.DamageType & blasts) != 0 ? 1.75f : 1f;
            if (chest && hit.Damage >= StabDamage && RibsBroken && UnityEngine.Random.value < 0.25f)
            {
                // A loose end goes where it should not.
                v.HurtInside(15f);
                CuBodyActs.SayCough();
            }

            if (chest)
            {
                TryRibs(Mathf.InverseLerp(25f, 110f, hit.Damage) * 0.4f * blast, v, config);
            }

            TrySpine(Mathf.InverseLerp(35f, 110f, hit.Damage) * (chest ? 0.06f : 0.12f) * blast, v, config);
        }

        /// <summary>A blow that armour stopped.</summary>
        /// <param name="battered">Blunt trauma is at its worst.</param>
        internal void OnBlow(EBodyPart part, float force, bool battered, CuVitals v, CuConfig config)
        {
            bool hard = force >= HardBlow;
            if (part == EBodyPart.Chest)
            {
                TryRibs((battered ? 0.3f : 0f) + (hard ? 0.15f : 0f), v, config);
            }

            TrySpine(battered && hard ? 0.05f : 0f, v, config);
        }

        /// <summary>The ground, after a limp fall.</summary>
        internal void OnFall(EBodyPart part, bool broken, bool dislocated, CuVitals v, CuConfig config)
        {
            if (part == EBodyPart.Chest)
            {
                TryRibs(broken ? 1f : dislocated ? 0.4f : 0f, v, config);
                TrySpine(broken ? 0.2f : 0f, v, config);
            }
            else if (part == EBodyPart.Stomach)
            {
                TrySpine(broken ? 0.5f : dislocated ? 0.15f : 0f, v, config);
            }
        }

        private void TryRibs(float chance, CuVitals v, CuConfig config)
        {
            if (!Roll(chance, config.RibsChance.Value))
            {
                return;
            }

            bool again = RibsBroken;
            RibsLeft = RibsSeconds;
            _nextCough = Time.time + UnityEngine.Random.Range(3f, 8f);
            v.HurtPart(EBodyPart.Chest, 45f, BreakPainLimit);
            v.AddAdrenaline(10f);
            if (!again)
            {
                v.AddNoise(0f, 10f);
                v.WantedStaminaLoss += 0.4f;
                Crack(0.5f);
            }
        }

        private void TrySpine(float chance, CuVitals v, CuConfig config)
        {
            if (!Roll(chance, config.SpineChance.Value))
            {
                return;
            }

            bool again = SpineBroken;
            SpineLeft = SpineSeconds;
            v.HurtPart(EBodyPart.Stomach, 70f, BreakPainLimit);
            v.AddAdrenaline(20f);
            if (!again)
            {
                v.AddNoise(0f, 30f);
                Crack(0.9f);
            }
        }

        private static bool Roll(float chance, float setting)
        {
            return chance > 0f && UnityEngine.Random.value < chance * setting;
        }

        private static void Crack(float shake)
        {
            CuCoop.PlayBodySound($"BoneBreak{UnityEngine.Random.Range(1, 4)}.ogg", 0.9f);
            CuBodyActs.Shake(shake, 1f);
            CuBodyActs.SayPain();
        }

        /// <summary>Call every frame while alive and not dying.</summary>
        internal void Tick(Player player, CuVitals v, bool awake, float dt)
        {
            if (!RibsBroken && !SpineBroken)
            {
                return;
            }

            float mended = player.IsInPronePose ? dt * LyingFactor : dt;
            RibsLeft = Mathf.Max(0f, RibsLeft - mended);
            SpineLeft = Mathf.Max(0f, SpineLeft - mended);
            bool running = player.IsSprintEnabled;
            if (RibsBroken && awake)
            {
                if (running)
                {
                    v.HurtPart(EBodyPart.Chest, RunPainPerSecond * dt, RunPainLimit);
                    v.WantedStaminaLoss += RunStaminaPerSecond * dt;
                }

                if (Time.time >= _nextCough)
                {
                    _nextCough = Time.time + UnityEngine.Random.Range(35f, 80f) * (running ? 0.5f : 1f);
                    CuBodyActs.SayCough();
                    v.HurtPart(EBodyPart.Chest, 8f, RunPainLimit);
                }
            }

            if (!SpineBroken || !awake)
            {
                return;
            }

            if (running)
            {
                // It broke in the middle of a run.
                player.MovementContext?.EnableSprint(false);
            }

            Vector3 velocity = player.Velocity;
            velocity.y = 0f;
            if (velocity.magnitude > WalkSpeed)
            {
                v.HurtPart(EBodyPart.Stomach, WalkPainPerSecond * dt, WalkPainLimit);
            }
        }
    }
}
