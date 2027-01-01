using UnityEngine;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// Consciousness, energy and sleep, following Body.HandleBody and Body.TakeANap in C:U.
    /// The worst single cause decides how awake you are; causes do not add up.
    /// </summary>
    internal sealed class CuConsciousness
    {
        private const float FallPerSecond = 12f;
        private const float RisePerSecond = 3f;
        private const float SleepLevel = 10f;
        private const float ConsciousAbove = 30f;
        private const float OutBelow = 20f;
        private const float EnergyLossPerSecond = 0.07f;

        /// <summary>
        /// C:U gains 0.4 energy per second out cold. Our nights are short, so hunger and thirst are sped up to match.
        /// </summary>
        private const float CuEnergyGainPerSecond = 0.4f;

        // The fast drain while you are out stops here: above every tier that hurts you. Tarkov's own drain goes on.
        private const float SleepHungerFloor = 25f;
        private const float SleepThirstFloor = 42f;
        private const float SleepDrainStep = 0.5f;

        private const float NapEnergy = 35f;
        private const float NapPain = 31f;
        private const float NapSickness = 80f;
        private const float ShockPain = 75f;
        private const float ShockSeconds = 30f;
        private const float ShockLimit = 0.66f;

        private const float SurgeryShockFadePerSecond = 0.0015f;
        private const float SurgeryNumbedShare = 0.5f;
        private const float OperatingTimeout = 1.5f;

        /// <summary>How good a place is to sleep in.</summary>
        internal enum Quality
        {
            Bad,
            Mediocre,
            Okay,
            Good
        }

        private float _painShock;
        private float _surgeryShock;
        private float _thisOperation;
        private float _operating;
        private float _badSleep;
        private float _goodSleep;
        private float _limpHold;
        private float _sleepDrain;
        private float _knockedOut;
        private bool _waking;

        /// <summary>100 is wide awake.</summary>
        internal float Level { get; private set; } = 100f;

        internal bool Sleeping { get; private set; }

        internal bool Conscious => Level > ConsciousAbove;

        /// <summary>Asleep, or still coming round from it. Being out for any other reason is not a nap.</summary>
        internal bool Napping => Sleeping || (_waking && !Conscious);

        /// <summary>The screen is black below this, as in C:U.</summary>
        internal bool Out => Level < OutBelow;

        internal bool BadSleep => _badSleep > 0f;

        /// <summary>0 to 1. C:U shows shock above 0.3 and knocks you out at 0.66.</summary>
        internal float PainShock => Mathf.Clamp01(_painShock + _surgeryShock);

        /// <summary>You stay limp a little longer than you are unconscious.</summary>
        internal bool Down => !Conscious || _limpHold > 0f;

        /// <summary>Set while dying: nothing wakes you.</summary>
        internal bool Held { get; set; }

        internal void Reset()
        {
            Level = 100f;
            Sleeping = false;
            _waking = false;
            _painShock = _surgeryShock = _thisOperation = _operating = _badSleep = _goodSleep = _limpHold = _knockedOut = 0f;
            Held = false;
        }

        internal bool CanNap(CuVitals v)
        {
            return Conscious && !Sleeping && v.Fatigue < NapEnergy && v.Pain < NapPain && v.Sickness < NapSickness;
        }

        internal void Nap()
        {
            Sleeping = true;
        }

        /// <summary>A blow to the head or a close blast takes consciousness away at once.</summary>
        internal void Knock(float amount)
        {
            if (amount <= 0f)
            {
                return;
            }

            Level = Mathf.Clamp(Level - amount, 0f, 100f);
        }

        /// <summary>
        /// Being cut and sewn wears you down apart from the pain you feel, so adrenaline does not help and it lasts
        /// for minutes. You never drop in the middle of an operation, only when it ends.
        /// </summary>
        /// <param name="shock">What the whole operation does to you with this kit.</param>
        /// <param name="share">Part of the operation done since the last call.</param>
        /// <param name="numbed">On painkillers.</param>
        internal void Operate(float shock, float share, bool numbed)
        {
            float added = shock * share * (numbed ? SurgeryNumbedShare : 1f);
            _surgeryShock += added;
            _thisOperation += added;
            _operating = OperatingTimeout;
        }

        internal void BeginOperation()
        {
            _thisOperation = 0f;
        }

        /// <param name="factor">What the sewing makes of this operation's shock: below 1 for clean work.</param>
        internal void EndOperation(float factor)
        {
            _operating = 0f;
            _surgeryShock = Mathf.Max(0f, _surgeryShock + _thisOperation * (factor - 1f));
            _thisOperation = 0f;
            CasualtiesUnescapedPlugin.LogSource?.LogInfo($"Casualties Unescaped: surgery over, shock {PainShock:0.00} of {ShockLimit:0.00} "
                                                         + $"(sewing made this one count {factor:0.00} times).");
        }

        internal void ForceOut()
        {
            Level = 0f;
            Sleeping = false;
            _waking = false;
        }

        /// <summary>Out for this many seconds, or longer if something else keeps you out.</summary>
        internal void KnockOut(float seconds)
        {
            ForceOut();
            _knockedOut = Mathf.Max(_knockedOut, seconds);
        }

        /// <summary>Call every frame while alive in a raid.</summary>
        /// <param name="stamina">0 to 1.</param>
        /// <param name="misery">0 to 1, one at C:U's lowest mood.</param>
        /// <param name="quality">How good this place is to sleep in.</param>
        internal void Tick(CuVitals v, float stamina, float misery, Quality quality, float dt, CuConfig config)
        {
            if (Held)
            {
                Level = 0f;
                Sleeping = false;
                _waking = false;
                _limpHold = 1f;
                _knockedOut = 0f;
                return;
            }

            _badSleep = Mathf.Max(0f, _badSleep - dt);
            _goodSleep = Mathf.Max(0f, _goodSleep - dt);

            TickEnergy(v, stamina, misery, quality, dt, config);
            if (Sleeping && ShouldWake(v, misery, quality))
            {
                Wake(quality);
            }

            float target = 100f;

            void Cap(float value)
            {
                if (value < target)
                {
                    target = value;
                }
            }

            // C:U lets a bad head wound or body temperature keep you out until it heals. Nothing heals by
            // itself in Tarkov, so these only make you groggy: otherwise you could never wake up to treat them.
            Cap(Mathf.Max(50f, (100f - v.HeadDamage) * 2.1f));
            Cap(150f - v.Sickness);
            Cap(Mathf.Clamp(v.Fatigue * 4.2f, 31f, 100f));
            Cap(Mathf.Max(31f, 100f * TemperatureShare(v.Temperature)));
            Cap(150f - v.Pain);
            Cap(v.Blood.Oxygen * 1.2f);
            float pressure = v.Blood.Pressure;
            Cap(pressure < 60f ? 0f : 30f + (pressure - 60f) * 1.4f);

            // In C:U a brain below 30 means a coma until someone treats it. Nothing here could, so you stay barely awake.
            Cap(Mathf.Max(35f, v.Blood.Brain));
            Cap(v.Drugs.ConsciousnessCap);
            Cap(v.Vomit.ConsciousnessCap);
            Cap(v.Skull.ConsciousnessCap);
            if (_badSleep > 0f)
            {
                Cap(70f);
            }

            if (Sleeping)
            {
                Cap(SleepLevel);
            }

            target = Mathf.Max(0f, target);
            float rate = Level > target ? FallPerSecond : RisePerSecond * (_goodSleep > 0f ? 3f : 1f);
            Level = Mathf.MoveTowards(Level, target, rate * dt);
            if (_knockedOut > 0f)
            {
                // The usual slow rise, timed so that you come round when the seconds are over.
                _knockedOut = Mathf.Max(0f, _knockedOut - dt);
                Level = Mathf.Min(Level, Mathf.Max(0f, ConsciousAbove - _knockedOut * RisePerSecond));
            }

            // Unbearable pain knocks you out after about 20 seconds. As in C:U the shock then drains at the
            // same speed, and only once the pain is back under the limit; until then you stay out.
            _painShock = Mathf.Clamp01(_painShock + (v.Pain > ShockPain ? dt : -dt) / ShockSeconds);
            _operating = Mathf.Max(0f, _operating - dt);
            _surgeryShock = Mathf.Max(0f, _surgeryShock - SurgeryShockFadePerSecond * dt);
            if (_operating <= 0f && _surgeryShock > 0f && _painShock + _surgeryShock > ShockLimit)
            {
                // It is spent now: about 20 seconds out, and waking up starts from zero.
                _painShock = 1f;
                _surgeryShock = 0f;
            }

            if (_painShock > ShockLimit)
            {
                Level = 0f;
                _waking = false;
            }

            _waking &= !Conscious;

            // C:U's shock: at least 20 when you drop, 10 lost per second once awake, up below 10.
            _limpHold = Conscious ? Mathf.Max(0f, _limpHold - dt) : 1f;
        }

        private void TickEnergy(CuVitals v, float stamina, float misery, Quality quality, float dt, CuConfig config)
        {
            if (!Conscious)
            {
                v.Fatigue = Mathf.Clamp(v.Fatigue + config.SleepEnergyPerSecond.Value * QualityFactor(quality) * dt, 0f, 100f);

                // Time passes faster for the body than for the raid.
                float hurry = Mathf.Max(0f, config.SleepEnergyPerSecond.Value / CuEnergyGainPerSecond - 1f);
                _sleepDrain += dt;
                if (_sleepDrain >= SleepDrainStep)
                {
                    float before = v.Hunger;
                    v.ChangeHunger(-CuVitals.EnergyDrainPerSecond * hurry * _sleepDrain, SleepHungerFloor);
                    v.Spend(before - v.Hunger);
                    v.ChangeThirst(-CuVitals.HydrationDrainPerSecond * hurry * _sleepDrain, SleepThirstFloor);
                    _sleepDrain = 0f;
                }

                return;
            }

            _sleepDrain = 0f;

            float loss = EnergyLossPerSecond * config.EnergyLossRate.Value * (2f - Mathf.Clamp01(stamina)) * (1f + v.Sickness * 0.02f) * (1f + Mathf.Clamp01(misery))
                         * (v.Drugs.Energized ? 0.55f : 1f) * v.Alcohol.TiredFactor * v.Smoking.TiredFactor;
            float energy = v.Fatigue - loss * dt;
            if (energy <= 0f)
            {
                energy = 0f;
                if (config.ForcedSleep.Value && !Sleeping)
                {
                    Sleeping = true;
                    Level = Mathf.Min(Level, SleepLevel);
                }
            }

            v.Fatigue = energy;
        }

        private static bool ShouldWake(CuVitals v, float misery, Quality quality)
        {
            float energy = v.Fatigue;
            float rested = quality == Quality.Bad ? 70f : quality == Quality.Mediocre ? 85f : 99f;
            return energy >= rested || (v.Pain > NapPain && energy > 1f) || (v.Sickness > 55f && energy > 40f) || v.Temperature < 30f
                   || (energy > 50f && (misery > 0.5f || v.Hunger < 35f || v.Thirst < 35f || v.Temperature > 40.5f));
        }

        private void Wake(Quality quality)
        {
            Sleeping = false;
            _waking = true;
            if (quality == Quality.Bad)
            {
                _badSleep = 150f;
            }
            else if (quality == Quality.Mediocre)
            {
                _badSleep = 60f;
            }
            else if (quality == Quality.Good)
            {
                _goodSleep = 10f;
            }
        }

        private static float QualityFactor(Quality quality)
        {
            switch (quality)
            {
                case Quality.Bad:
                    return 0.7f;
                case Quality.Mediocre:
                    return 0.85f;
                case Quality.Good:
                    return 1.25f;
                default:
                    return 1f;
            }
        }

        /// <summary>C:U's temperatureMovementCurve, read from its scene. It is straight between the keys.</summary>
        private static float TemperatureShare(float celsius)
        {
            if (celsius < 33f)
            {
                return celsius < 30f ? Mathf.Lerp(0.6f, 0.79f, Mathf.InverseLerp(20f, 30f, celsius)) : Mathf.Lerp(0.79f, 1f, Mathf.InverseLerp(30f, 33f, celsius));
            }

            return celsius < 45f ? Mathf.Lerp(1f, 0.5f, Mathf.InverseLerp(40.7f, 45f, celsius)) : Mathf.Lerp(0.5f, 0.27f, Mathf.InverseLerp(45f, 52f, celsius));
        }
    }
}
