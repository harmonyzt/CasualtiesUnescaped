using System;
using EFT;
using EFT.HealthSystem;
using EFTEffectManager;
using UnityEngine;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// A torn artery in an arm or a leg: worse than Tarkov's heavy bleed, and always on top of one. Whatever stops
    /// the heavy bleed stops this too, so tourniquets and hemostatics work as they always do.
    /// </summary>
    internal sealed class CuArteries
    {
        internal static readonly EBodyPart[] Limbs =
        {
            EBodyPart.LeftArm, EBodyPart.RightArm, EBodyPart.LeftLeg, EBodyPart.RightLeg
        };

        private const EDamageType Sharp = EDamageType.Bullet | EDamageType.Sniper | EDamageType.SniperBlackDivision
                                          | EDamageType.MachineGunner | EDamageType.Btr | EDamageType.GrenadeFragment
                                          | EDamageType.Explosion | EDamageType.Landmine | EDamageType.Artillery
                                          | EDamageType.ThermobaricExplosion | EDamageType.Melee;

        // Chances, given a heavy bleed.
        private const float SharpChance = 0.1f;
        private const float ChancePerDamage = 0.0025f;
        private const float MostChance = 0.35f;
        private const float OtherChance = 0.08f;

        /// <summary>Another hit into a limb that already bleeds heavily.</summary>
        private const float AgainShare = 0.5f;
        private const float AgainDamage = 15f;

        /// <summary>The bleed may start a little before or after the damage.</summary>
        private const float HitSeconds = 1.5f;

        private const float TearPain = 30f;
        private const float TearPainLimit = 72f;
        private const float TearTrauma = 8f;

        private readonly bool[] _torn = new bool[Limbs.Length];
        private readonly bool[] _heavy = new bool[Limbs.Length];
        private readonly float[] _hitTime = new float[Limbs.Length];
        private readonly float[] _hitDamage = new float[Limbs.Length];
        private bool _primed;

        internal int Count { get; private set; }

        internal void Reset()
        {
            Array.Clear(_torn, 0, _torn.Length);
            Array.Clear(_heavy, 0, _heavy.Length);
            Array.Clear(_hitDamage, 0, _hitDamage.Length);
            Count = 0;
            _primed = false;
        }

        internal bool Torn(EBodyPart part)
        {
            int index = Array.IndexOf(Limbs, part);
            return index >= 0 && _torn[index];
        }

        internal void OnHit(HitInfo hit)
        {
            int index = Array.IndexOf(Limbs, hit.BodyPart);
            if (index >= 0 && (hit.DamageType & Sharp) != 0)
            {
                // The pellets of one shell are one wound.
                bool same = Time.time - _hitTime[index] < 0.1f;
                _hitDamage[index] = same ? _hitDamage[index] + hit.Damage : hit.Damage;
                _hitTime[index] = Time.time;
            }
        }

        /// <summary>Call on every step. Bleeds that were there at the start of the raid stay what they are.</summary>
        internal void Tick(IHealthController health, CuVitals v, CuConfig config)
        {
            Count = 0;
            for (int i = 0; i < Limbs.Length; i++)
            {
                bool heavy = EffectsManager.HasEffect<IHeavyBleeding>(health, Limbs[i]);
                float damage = Time.time - _hitTime[i] < HitSeconds ? _hitDamage[i] : 0f;
                if (!heavy)
                {
                    _torn[i] = false;
                }
                else if (_primed && !_torn[i])
                {
                    float chance = damage > 0f ? Mathf.Min(MostChance, SharpChance + damage * ChancePerDamage) : OtherChance;
                    bool again = _heavy[i];
                    if (again)
                    {
                        chance = damage >= AgainDamage ? chance * AgainShare : 0f;
                    }

                    _hitDamage[i] = 0f;
                    if (UnityEngine.Random.value < chance * config.ArterialChance.Value)
                    {
                        _torn[i] = true;
                        v.HurtPart(Limbs[i], TearPain, TearPainLimit);
                        v.AddNoise(0f, TearTrauma);
                        CuBodyActs.SayPain();
                    }
                }

                _heavy[i] = heavy;
                Count += _torn[i] ? 1 : 0;
            }

            _primed = true;
        }
    }
}
