using System;
using EFT.HealthSystem;
using EFTEffectManager;
using UnityEngine;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// Pain the C:U way. Every body part carries its own pain: injuries add to it at once, then
    /// it fades slowly to a low resting level for wounds that are still there. What you feel is
    /// the worst part, not the sum, and adrenaline dulls it after the first shock.
    /// </summary>
    internal sealed class CuPain
    {
        private static readonly EBodyPart[] Parts =
        {
            EBodyPart.Head, EBodyPart.Chest, EBodyPart.Stomach, EBodyPart.LeftArm, EBodyPart.RightArm, EBodyPart.LeftLeg, EBodyPart.RightLeg
        };

        // Pain added at the moment of injury. Losing all of a part's health adds DamagePain.
        private const float DamagePain = 60f;
        private const float DestroyedPain = 25f;
        private const float FracturePain = 45f;
        private const float HeavyBleedPain = 20f;
        private const float LightBleedPain = 8f;

        /// <summary>Higher = each extra injury adds less, so extreme pain needs several bad ones at once.</summary>
        private const float Softening = 75f;

        // Pain a wound keeps causing until it is treated. The damage and infection parts are C:U's.
        private const float RestingDamage = 15f;
        private const float RestingInfection = 0.1f;
        private const float RestingFracture = 10f;
        private const float RestingSplint = 5f;
        private const float RestingHeavyBleed = 12f;
        private const float RestingLightBleed = 5f;
        private const float RiseToRestingPerSecond = 0.6f;

        // Walking on a broken leg hurts, but stays below the pain drone and the heavy screen effect.
        private const float BrokenStepPainPerSecond = 2f;
        private const float BrokenStepPainLimit = 38f;

        private const float AdrenalinePerPain = 0.5f;
        private const float AdrenalineLossPerSecond = 1.5f;
        private const float LastStandAdrenalinePerSecond = 5f;
        private const float AdrenalineReliefShare = 0.3f;

        /// <summary>What an adrenaline shot still lets through.</summary>
        private const float HiddenShare = 0.1f;

        /// <summary>The shock comes first: adrenaline needs a few seconds to dull it.</summary>
        private const float AdrenalineOnsetPerSecond = 5f;

        private readonly PartState[] _parts = new PartState[Parts.Length];
        private float _adrenaline;
        private float _activeAdrenaline;
        private bool _primed;
        private readonly float[] _hidden = new float[Parts.Length];

        /// <summary>An adrenaline shot: almost nothing is felt, but the worst of every part is remembered.</summary>
        internal bool Hiding;

        /// <summary>Multiplies what is felt, besides Tarkov's painkiller. 1 is normal.</summary>
        internal float Dulling = 1f;

        /// <summary>0 to 100, after adrenaline and painkillers.</summary>
        internal float Felt { get; private set; }

        /// <summary>0 to 100.</summary>
        internal float Adrenaline => _activeAdrenaline;

        private struct PartState
        {
            internal float Pain;
            internal float Health;
            internal bool Destroyed;
            internal bool Fractured;
            internal bool Splinted;
            internal int Bleed;
        }

        internal void Reset()
        {
            Array.Clear(_parts, 0, _parts.Length);
            _adrenaline = 0f;
            _activeAdrenaline = 0f;
            _primed = false;
            Array.Clear(_hidden, 0, _hidden.Length);
            Hiding = false;
            Dulling = 1f;
            Felt = 0f;
        }

        /// <summary>Opioids take pain away from every part.</summary>
        internal void Ease(float amount)
        {
            for (int i = 0; i < _parts.Length; i++)
            {
                _parts[i].Pain = Mathf.Max(0f, _parts[i].Pain - amount);
            }
        }

        /// <summary>Pain without a wound. Never lifts the part above <paramref name="limit"/>.</summary>
        internal void Hurt(EBodyPart part, float amount, float limit)
        {
            int index = Array.IndexOf(Parts, part);
            if (index >= 0 && _parts[index].Pain < limit)
            {
                _parts[index].Pain = Mathf.Min(limit, _parts[index].Pain + amount);
            }
        }

        /// <summary>What was hidden comes back, and nothing in the blood dulls it any more.</summary>
        internal void Return(float share, float limit)
        {
            for (int i = 0; i < _parts.Length; i++)
            {
                _parts[i].Pain = Mathf.Max(_parts[i].Pain, Mathf.Min(limit, _hidden[i] * share));
                _hidden[i] = 0f;
            }

            _adrenaline = 0f;
            _activeAdrenaline = 0f;
        }

        internal void AddAdrenaline(float amount)
        {
            _adrenaline = Mathf.Clamp(_adrenaline + amount, 0f, 100f);
        }

        /// <summary>It does not fall below this. Felt only after its usual onset.</summary>
        internal void HoldAdrenaline(float least)
        {
            _adrenaline = Mathf.Max(_adrenaline, least);
        }

        /// <param name="numbed">A real painkiller is working.</param>
        internal void Update(IHealthController health, bool numbed, float infection, bool moving, float headache, float chestPain, float backPain, float deltaTime, bool adrenalineRising,
            CuSplints splints, CuConfig config)
        {
            float worst = 0f;
            float newPain = 0f;

            for (int i = 0; i < Parts.Length; i++)
            {
                EBodyPart part = Parts[i];
                PartState before = _parts[i];
                var now = new PartState
                {
                    Pain = before.Pain,
                    Health = health.GetBodyPartHealth(part).Normalized,
                    Destroyed = health.IsBodyPartDestroyed(part),
                    Fractured = EffectsManager.IsFractured(health, part),
                    Splinted = splints.On(part),
                    Bleed = EffectsManager.HasEffect<IHeavyBleeding>(health, part) ? 2 : EffectsManager.IsBleeding(health, part) ? 1 : 0
                };

                float resting = Resting(now, infection);
                if (part == EBodyPart.Head)
                {
                    resting = Mathf.Max(resting, headache);
                }
                else if (part == EBodyPart.Chest)
                {
                    resting = Mathf.Max(resting, chestPain);
                }
                else if (part == EBodyPart.Stomach)
                {
                    resting = Mathf.Max(resting, backPain);
                }

                if (!_primed)
                {
                    // Wounds you bring into the raid are old news.
                    now.Pain = resting;
                }
                else
                {
                    float hurt = NewInjury(before, now);
                    if (hurt > 0f)
                    {
                        float added = (100f - now.Pain) * (1f - Mathf.Exp(-hurt / Softening));
                        now.Pain += added;
                        newPain += added;
                    }

                    now.Pain = Mathf.MoveTowards(now.Pain, resting, (now.Pain > resting ? config.PainFadePerSecond.Value : RiseToRestingPerSecond) * deltaTime);

                    bool leg = part == EBodyPart.LeftLeg || part == EBodyPart.RightLeg;
                    if (leg && moving && !numbed && now.Fractured && now.Pain < BrokenStepPainLimit)
                    {
                        now.Pain = Mathf.MoveTowards(now.Pain, BrokenStepPainLimit, BrokenStepPainPerSecond * deltaTime);
                    }
                }

                _hidden[i] = Hiding ? Mathf.Max(_hidden[i], now.Pain) : 0f;
                _parts[i] = now;
                worst = Mathf.Max(worst, now.Pain);
            }

            _primed = true;
            _adrenaline = Mathf.Clamp(_adrenaline + newPain * AdrenalinePerPain + (adrenalineRising ? LastStandAdrenalinePerSecond : -AdrenalineLossPerSecond) * deltaTime, 0f,
                100f);
            _activeAdrenaline = Mathf.MoveTowards(_activeAdrenaline, _adrenaline, AdrenalineOnsetPerSecond * deltaTime);

            float felt = Mathf.Max(0f, worst - _activeAdrenaline * AdrenalineReliefShare);
            float through = (numbed ? 0.25f : 1f) * Dulling;
            Felt = Mathf.Clamp(felt * (Hiding ? Mathf.Min(through, HiddenShare) : through), 0f, 100f);
        }

        private static float NewInjury(PartState before, PartState now)
        {
            float hurt = Mathf.Max(0f, before.Health - now.Health) * DamagePain;
            if (now.Destroyed && !before.Destroyed)
            {
                hurt += DestroyedPain;
            }

            if (now.Fractured && !before.Fractured)
            {
                hurt += FracturePain;
            }

            if (now.Bleed > before.Bleed)
            {
                hurt += now.Bleed == 2 ? HeavyBleedPain : LightBleedPain;
            }

            return hurt;
        }

        private static float Resting(PartState now, float infection)
        {
            float pain = (1f - Mathf.Clamp01(now.Health)) * RestingDamage + infection * RestingInfection;
            if (now.Fractured)
            {
                pain += RestingFracture;
            }
            else if (now.Splinted)
            {
                pain += RestingSplint;
            }

            if (now.Bleed > 0)
            {
                pain += now.Bleed == 2 ? RestingHeavyBleed : RestingLightBleed;
            }

            return pain;
        }
    }
}
