using UnityEngine;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// Blood, pressure, oxygen, heart and brain, following Body.HandleCirculation in C:U. All values run in
    /// real seconds. Left out: what high pressure does, and heart strain from running and heat, because Tarkov
    /// has nothing that would treat or cause them the way C:U does.
    /// </summary>
    internal sealed class CuBlood
    {
        internal const float LightBleedPerSecond = 0.1f;
        internal const float HeavyBleedPerSecond = 0.4f;

        /// <summary>In all, not on top of the heavy bleed it belongs to. Half as much again.</summary>
        internal const float ArterialBleedPerSecond = 0.6f;

        private const float RegenPerSecond = 0.035f;
        private const float BrainRegenPerSecond = 0.003f;
        private const float BrainDyingPerSecond = 1.5f;
        private const float MaxStep = 0.05f;
        private const float ArrestRate = 20f;

        private float _vessel;
        private float _offset;
        private float _respiration;

        /// <summary>100 = five litres. Goes below zero, as in C:U.</summary>
        internal float Volume { get; private set; }

        internal float Pressure { get; private set; }

        internal float Oxygen { get; private set; }

        internal float Fibrillation { get; private set; }

        internal float HeartRate { get; private set; }

        /// <summary>C:U's brainHealth. Kept for the whole raid; heals 0.003 per second.</summary>
        internal float Brain { get; private set; }

        /// <summary>Volume lost per second right now.</summary>
        internal float Loss { get; set; }

        internal bool Rising { get; private set; }

        internal bool Arrested => HeartRate < ArrestRate;

        internal CuBlood()
        {
            Reset();
        }

        internal void Reset()
        {
            Volume = 100f;
            Pressure = 120f;
            Oxygen = 100f;
            Fibrillation = 0f;
            HeartRate = 70f;
            Brain = 100f;
            Loss = 0f;
            Rising = false;
            _vessel = 1f;
            _offset = 0f;
            _respiration = 100f;
        }

        private const float LeastOxygenBySmoke = 65f;

        /// <summary>Nicotine raises the pressure with the pulse. Without this the body would calm the heart down again at once.</summary>
        private const float PressurePerBeat = 0.6f;

        /// <param name="v">Pain, thirst, hunger, temperature and adrenaline.</param>
        /// <param name="stamina">0 to 1.</param>
        /// <param name="consciousness">0 to 100.</param>
        /// <param name="dying">True while <see cref="CuDying"/> drains the brain itself.</param>
        internal void Tick(CuVitals v, float stamina, float consciousness, bool dying, float dt)
        {
            // Long frames are split, so that a hitch cannot throw the heart off.
            for (int guard = 0; dt > 0f && guard < 40; guard++)
            {
                float step = Mathf.Min(dt, MaxStep);
                Step(v, stamina, consciousness, dying, step);
                dt -= step;
            }
        }

        private void Step(CuVitals v, float stamina, float consciousness, bool dying, float dt)
        {
            float tired = (1f - Mathf.Clamp01(stamina)) * 100f;
            float regen = RegenPerSecond * Mathf.Clamp01(v.Hunger * 0.01f);
            Volume = Mathf.Max(-100f, Mathf.MoveTowards(Volume - Loss * dt, 100f, regen * dt));

            float share = 0.5f + Volume / 200f;
            bool breathing = _respiration > 10f;
            Oxygen += dt * ((breathing ? _respiration * 0.01f : 0f) - 0.5f);
            float carried = share / 0.6f * 100f;
            if (share < 0.6f && Oxygen > carried)
            {
                Oxygen = Mathf.MoveTowards(Oxygen, carried, 0.75f * dt);
            }

            // Thick blood carries less.
            float thick = v.Clots.Thickness;
            float most = 100f - Mathf.Max(0f, thick - 40f) * 0.4f;
            most = Mathf.Min(most, v.Bones.MostOxygen(tired * 0.01f));
            most = Mathf.Min(most, v.LungMostOxygen);
            most = v.MostOxygenMasked(most, tired * 0.01f);
            if (v.Smoking.OxygenLoss > 0f)
            {
                // It comes off what you could have right now, but never takes you to the point where the heart fails.
                float reach = share < 0.6f ? Mathf.Min(most, carried) : most;
                most = Mathf.Min(most, Mathf.Max(Mathf.Min(reach, LeastOxygenBySmoke), reach - v.Smoking.OxygenLoss));
            }

            if (Oxygen > most)
            {
                Oxygen = Mathf.MoveTowards(Oxygen, most, 0.75f * dt);
            }

            Oxygen = Mathf.Clamp(Oxygen, 0f, 100f);

            float breath = Pressure < 20f ? 0f : 100f + tired * 0.4f + v.Adrenaline * 0.2f + v.Pain * 0.25f;
            breath -= Fibrillation * 0.35f + v.Drugs.BreathLoss + v.Alcohol.BreathLoss + v.BlowBreathLoss + v.Bones.BreathLoss + v.LungBreathLoss;
            _respiration = Mathf.Clamp(Mathf.MoveTowards(_respiration, breath, (breathing ? 8f : 1f) * dt), 0f, 100f);
            if (v.Clots.LungsFailed)
            {
                _respiration = 0f;
            }

            Rising = Oxygen < 60f || Pressure < 88f || thick > 80f;
            if (Fibrillation > 0f)
            {
                Fibrillation = Mathf.Clamp(Fibrillation + (Rising ? dt : -0.75f * dt), 0f, 100f);
            }
            else if (Oxygen < 50f || Pressure < 78f || thick > 95f)
            {
                Fibrillation = 0.1f;
            }

            if (Fibrillation >= 100f)
            {
                HeartRate = 0f;
            }

            float wanted = 120f - (100f - Volume) / 4f + tired * 0.2f + v.Adrenaline * 0.15f + v.Smoking.HeartGain * PressurePerBeat;
            TickHeart(v, tired, wanted, dt);

            if (Pressure > wanted + 10f)
            {
                _vessel += 0.0036f * dt;
            }
            else if (Pressure < wanted - 10f)
            {
                _vessel -= 0.0036f * dt;
            }
            else
            {
                _vessel = Mathf.MoveTowards(_vessel, 1f, 0.0036f * dt);
            }

            _vessel = Mathf.Clamp(_vessel, 0.85f, 1.15f);

            float beat = Mathf.Clamp(HeartRate, 0f, 215f) - 70f;
            beat /= beat > 0f ? 200f : 70f;
            float target = 120f * (1f + beat) * (1f + (share - 1f) * 1.1f) * (1f - Fibrillation / 260f) * (1f + thick / 200f) * Mathf.Lerp(0.85f, 1f, v.Thirst / 60f) / _vessel;
            Pressure = Mathf.Clamp(Mathf.Lerp(Pressure, target, 0.25f * dt), 0f, 250f);

            if (!dying)
            {
                TickBrain(v, consciousness, dt);
            }
        }

        private void TickHeart(CuVitals v, float tired, float wanted, float dt)
        {
            if (Arrested)
            {
                HeartRate = 0f;
                return;
            }

            if (Pressure < wanted - 5f)
            {
                _offset += 1.5f * dt;
            }
            else if (Pressure > wanted + 5f)
            {
                _offset -= 1.5f * dt;
            }

            _offset = Mathf.Clamp(_offset, -30f, 80f);
            float target = 70f + v.Pain + tired * 0.6f + v.Adrenaline * 0.35f + (v.Temperature - 37f) * 0.5f + _offset + Fibrillation - v.Clots.Thickness * 0.3f + v.Smoking.HeartGain;
            if (Fibrillation > 75f)
            {
                target += (Fibrillation - 75f) * 4f;
            }

            if (Fibrillation > 95f)
            {
                target += (Fibrillation - 95f) * 30f;
            }

            // Only fibrillation may stop the heart; a calm one never falls to arrest by itself.
            HeartRate = Mathf.Lerp(HeartRate, Mathf.Max(target, ArrestRate + 15f), 0.15f * dt);
        }

        private void TickBrain(CuVitals v, float consciousness, float dt)
        {
            float change = BrainRegenPerSecond;
            if (IsFailing(consciousness))
            {
                change -= BrainDyingPerSecond;
            }
            else if (Oxygen < 80f)
            {
                change -= (80f - Oxygen) / 600f;
            }

            if (v.Thirst > 175f)
            {
                change -= 0.05f;
            }

            Brain = Mathf.Clamp(Brain + change * dt, 0f, 100f);
        }

        /// <summary>C:U's brainDying: no pressure left and out cold.</summary>
        internal bool IsFailing(float consciousness)
        {
            return Pressure < 10f && consciousness < 5f;
        }

        internal void HurtBrain(float amount)
        {
            Brain = Mathf.Clamp(Brain - Mathf.Max(0f, amount), 0f, 100f);
        }

        /// <summary>0 to 100. Breathing stops at 10.</summary>
        internal float Respiration => _respiration;

        /// <summary>Drives the heart out of rhythm for as long as this is called, whatever calms it otherwise.</summary>
        internal void StrainHeart(float seconds)
        {
            Fibrillation = Mathf.Clamp(Fibrillation + 1.75f * seconds, 0f, 100f);
            if (Fibrillation >= 100f)
            {
                // The next step would calm it to just below 100 before looking, and the heart would never stop.
                HeartRate = 0f;
            }
        }

        internal void LoseBlood(float amount)
        {
            Volume = Mathf.Max(-100f, Volume - amount);
        }

        internal void SetBrain(float value)
        {
            Brain = Mathf.Clamp(value, 0f, 100f);
        }

        /// <summary>Tarkov called the player dead: the heart stops here too.</summary>
        internal void Arrest()
        {
            Fibrillation = 100f;
            HeartRate = 0f;
            Pressure = 0f;
        }

        /// <summary>C:U's TryLastStand, the part about circulation.</summary>
        internal void Revive(float brain)
        {
            Volume = Mathf.Max(Volume, 50f);
            Pressure = 135f;
            Oxygen = 100f;
            Fibrillation = 0f;
            HeartRate = 120f;
            Brain = Mathf.Clamp(brain, 0f, 100f);
            Loss = 0f;
            Rising = false;
            _vessel = 1f;
            _offset = 0f;
            _respiration = 100f;
        }
    }
}
