using EFT;
using EFTEffectManager;
using UnityEngine;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// A bleed in the skull
    /// </summary>
    internal sealed class CuHeadTrauma
    {
        private const float MostJolt = 60f;
        private const float BlastJolt = 45f;

        private const float BleedFrom = 20f;
        private const float BleedChance = 0.2f;
        private const float BleedAgain = 15f;
        private const float FewestLucidSeconds = 60f;
        private const float MostLucidSeconds = 150f;

        // About five minutes to its worst, two minutes there, then the body takes it back.
        private const float RisePerSecond = 0.33f;
        private const float WorstSeconds = 120f;
        private const float FallPerSecond = 0.5f;
        private const float StoppedFallPerSecond = 1f;
        private const float LyingFactor = 0.5f;
        private const float BrainPerSecond = 0.12f;

        internal const float ConfusedFrom = 45f;
        private const float AcheShare = 0.55f;
        private const float CapPerPoint = 0.85f;
        private const float NauseaPerSecond = 0.15f;
        private const float NauseaLimit = 60f;

        private enum Bleed
        {
            None,
            Hidden,
            Rising,
            Worst,
            Falling,
            Stopped
        }

        private Bleed _bleed;
        private float _timer;

        /// <summary>0 to 100, how hard the blood presses on the brain.</summary>
        internal float Pressure { get; private set; }

        internal bool Clotted => _bleed == Bleed.Stopped;

        internal float HeadAche => Pressure * AcheShare;

        internal float ConsciousnessCap => 100f - Mathf.Max(0f, Pressure - ConfusedFrom) * CapPerPoint;

        internal void Reset()
        {
            _bleed = Bleed.None;
            _timer = 0f;
            Pressure = 0f;
        }

        /// <param name="strength">In C:U's force: a rifle round on the helmet is about 40.</param>
        internal void Jolt(float strength, CuConfig config)
        {
            strength = Mathf.Min(strength, MostJolt);
            if (strength < BleedFrom)
            {
                return;
            }

            if (_bleed == Bleed.Rising || _bleed == Bleed.Worst)
            {
                Pressure = Mathf.Min(100f, Pressure + BleedAgain);
            }
            else if (_bleed != Bleed.Hidden && UnityEngine.Random.value < Mathf.InverseLerp(BleedFrom, MostJolt, strength)
                     * BleedChance * config.BrainBleedChance.Value)
            {
                _bleed = Bleed.Hidden;
                _timer = UnityEngine.Random.Range(FewestLucidSeconds, MostLucidSeconds);
            }
        }

        /// <summary>A hit to the head that nothing stopped. Blasts come through <see cref="OnBlast"/>.</summary>
        internal void OnHit(HitInfo hit, CuConfig config)
        {
            const EDamageType solid = EDamageType.Bullet | EDamageType.GrenadeFragment | EDamageType.Melee | EDamageType.Sniper
                                      | EDamageType.SniperBlackDivision | EDamageType.MachineGunner | EDamageType.Btr
                                      | EDamageType.Blunt | EDamageType.Impact;
            if (hit.BodyPart == EBodyPart.Head && (hit.DamageType & solid) != 0)
            {
                Jolt(hit.Damage * 1.6f, config);
            }
        }

        /// <param name="loudness">0 to 1, one right next to it.</param>
        internal void OnBlast(float loudness, CuConfig config)
        {
            Jolt(BlastJolt * loudness, config);
        }

        /// <summary>Something that makes blood clot. It works on a bleed you do not feel yet, too.</summary>
        internal void Clot()
        {
            if (_bleed != Bleed.None)
            {
                _bleed = Bleed.Stopped;
            }
        }

        /// <summary>Call every frame while alive and not dying.</summary>
        internal void Tick(Player player, CuVitals v, float dt)
        {
            // Both the pressure and the damage, or a slower bleed would only cost more in the end.
            float slowed = player.IsInPronePose ? LyingFactor : 1f;
            switch (_bleed)
            {
                case Bleed.None:
                    return;
                case Bleed.Hidden:
                    _timer -= dt;
                    if (_timer <= 0f)
                    {
                        _bleed = Bleed.Rising;
                    }

                    return;
                case Bleed.Rising:
                    Pressure = Mathf.Min(100f, Pressure + RisePerSecond * slowed * dt);
                    if (Pressure >= 100f)
                    {
                        _bleed = Bleed.Worst;
                        _timer = WorstSeconds;
                    }

                    break;
                case Bleed.Worst:
                    _timer -= dt;
                    if (_timer <= 0f)
                    {
                        _bleed = Bleed.Falling;
                    }

                    break;
                default:
                    Pressure = Mathf.Max(0f, Pressure - (Clotted ? StoppedFallPerSecond : FallPerSecond) * dt);
                    if (Pressure <= 0f)
                    {
                        _bleed = Bleed.None;
                        return;
                    }

                    break;
            }

            v.Blood.HurtBrain(Pressure * 0.01f * BrainPerSecond * slowed * dt);
            if (Pressure > ConfusedFrom && v.Nausea < NauseaLimit)
            {
                v.Nausea = Mathf.Min(NauseaLimit, v.Nausea + NauseaPerSecond * dt);
            }
        }
    }
}
