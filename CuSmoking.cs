using UnityEngine;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// What the Smoker mod's cigarettes and cigars do to you: a buzz with its price, and too many in a row. C:U has nothing like it.
    /// </summary>
    internal sealed class CuSmoking
    {
        internal const int Lightheaded = 2;
        internal const int Poisoned = 3;

        // The first number of each row is without nicotine, then the buzz, lightheaded and poisoned.
        private static readonly float[] Moods = { 0f, 6f, 0f, -12f };
        private static readonly float[] TraumaFades = { 1f, 2f, 1f, 1f };
        private static readonly float[] TiredFactors = { 1f, 0.8f, 0.8f, 1f };
        private static readonly float[] StaminaFactors = { 1f, 0.9f, 0.75f, 0.6f };
        private static readonly float[] HeartGains = { 0f, 10f, 35f, 60f };
        private static readonly float[] OxygenLosses = { 0f, 3f, 6f, 10f };
        private static readonly float[] Shakes = { 0f, 0f, 0.25f, 0.5f };
        private static readonly float[] Blurs = { 0f, 0f, 0.12f, 0.35f };
        private static readonly float[] Sways = { 0f, 0f, 0.35f, 0.9f };
        private static readonly float[] Sicknesses = { 0f, 0f, 22f, 58f };

        /// <summary>A cigar counts as this many cigarettes: one is only a buzz, a cigarette after it is too much.</summary>
        private const float CigarAmount = 2.5f;

        private const float BuzzSeconds = 300f;
        private const float CigarBuzzSeconds = 600f;
        private const float AppetiteSeconds = 600f;
        private const float CigarAppetiteSeconds = 900f;
        private const float AppetiteDrain = 0.7f;

        // Smoker's cigarette burns for 5 minutes and its cigar for 10. Smoking one to the end and lighting the next
        // must still count as in a row, so nothing wears off until a little later.
        private const float HoldSeconds = 420f;
        private const float CigarHoldSeconds = 720f;
        private const float WearOffSeconds = 90f;

        private const float MostPastPoisoning = 2f;

        /// <summary>Tarkov's painkiller leaves a quarter of the pain. A cigarette only takes the edge off.</summary>
        private const float WeakRelief = 0.85f;

        private const float LowOxygen = 85f;
        private const float HurtOxygenLoss = 12f;
        private const float HurtAche = 28f;
        private const float HurtPain = 20f;
        private const float HurtPainLimit = 50f;

        private const float HeartPerSecond = 3f;
        private const float SicknessPerSecond = 0.6f;
        private const float FirstFaintAfter = 40f;
        private const float FaintChance = 0.5f;
        private const float FaintSeconds = 20f;

        private float _inARow;
        private float _hold;
        private float _buzz;
        private float _appetite;
        private float _hurts;
        private float _luck;
        private bool _poisoned;
        private float _faintIn;
        private float _vomitIn;

        /// <summary>0 none, 1 a buzz, 2 lightheaded, 3 nicotine poisoning.</summary>
        internal int Tier { get; private set; }

        /// <summary>Added to what you feel right now, not to the lasting mood.</summary>
        internal float MoodOffset { get; private set; }

        /// <summary>Added to the resting heart rate.</summary>
        internal float HeartGain { get; private set; }

        /// <summary>For the shader's blur, on the same scale as dirt in the eyes.</summary>
        internal float Blur { get; private set; }

        /// <summary>Degrees that the view drifts to each side.</summary>
        internal float Sway { get; private set; }

        internal float TraumaFade => TraumaFades[Tier];

        internal float TiredFactor => TiredFactors[Tier];

        /// <summary>This much of the stamina you get back is really yours.</summary>
        internal float StaminaFactor => StaminaFactors[Tier];

        internal float Shake => Shakes[Tier];

        /// <summary>Multiplies Tarkov's use of energy.</summary>
        internal float HungerFactor => _appetite > 0f ? AppetiteDrain : 1f;

        /// <summary>Taken off the most oxygen your blood can hold.</summary>
        internal float OxygenLoss => OxygenLosses[Tier] + (_hurts > 0f ? HurtOxygenLoss : 0f);

        /// <summary>Resting pain in the chest from smoking with hurt lungs.</summary>
        internal float ChestAche => _hurts > 0f ? HurtAche : 0f;

        /// <summary>Set for one step when you must drop now. The owner clears it.</summary>
        internal float WantedKnockOut;

        /// <summary>Set by the owner: the only painkiller in you came from a cigarette.</summary>
        internal bool OnlyRelief;

        internal float PainShare => OnlyRelief ? WeakRelief : 1f;

        internal void Reset()
        {
            _inARow = _hold = _buzz = _appetite = _hurts = _luck = _faintIn = _vomitIn = 0f;
            _poisoned = false;
            OnlyRelief = false;
            Tier = 0;
            MoodOffset = HeartGain = Blur = Sway = WantedKnockOut = 0f;
        }

        /// <summary>For a last stand: at most a buzz is left.</summary>
        internal void Ease()
        {
            _inARow = Mathf.Min(_inARow, 1f);
            _hurts = 0f;
            _poisoned = false;
            Tier = Mathf.Min(Tier, _buzz > 0f ? 1 : 0);
            WantedKnockOut = 0f;
        }

        /// <summary>Call once when one was lit.</summary>
        internal void Smoke(bool cigar, CuVitals v, CuConfig config)
        {
            if (_inARow <= 0f)
            {
                _luck = Random.value < 0.5f ? 0f : 1f;
            }

            float most = Mathf.Max(config.PoisonedAfter.Value, config.LightheadedAfter.Value) + 1f + MostPastPoisoning;
            _inARow = Mathf.Min(most, _inARow + (cigar ? CigarAmount : 1f));
            _hold = Mathf.Max(_hold, cigar ? CigarHoldSeconds : HoldSeconds);
            _buzz = Mathf.Max(_buzz, cigar ? CigarBuzzSeconds : BuzzSeconds);
            _appetite = Mathf.Max(_appetite, cigar ? CigarAppetiteSeconds : AppetiteSeconds);

            if (v.Bones.RibsBroken || v.Hemothorax || v.LungFailure || v.Blood.Oxygen < LowOxygen)
            {
                _hurts = Mathf.Max(_hurts, cigar ? CigarBuzzSeconds : BuzzSeconds);
                v.HurtChest(HurtPain, HurtPainLimit);
            }
        }

        /// <summary>Call every frame while alive in a raid and not dying.</summary>
        /// <param name="awake">False while unconscious or on the ground.</param>
        internal void Tick(CuVitals v, bool awake, CuConfig config, float dt)
        {
            _buzz = Mathf.Max(0f, _buzz - dt);
            _appetite = Mathf.Max(0f, _appetite - dt);
            _hurts = Mathf.Max(0f, _hurts - dt);
            _hold -= dt;
            if (_hold <= 0f)
            {
                _hold = 0f;
                _inARow = Mathf.Max(0f, _inARow - dt / WearOffSeconds);
            }

            Tier = TierNow(config);
            if (Sicknesses[Tier] > v.Nausea)
            {
                v.Nausea = Mathf.Min(Sicknesses[Tier], v.Nausea + SicknessPerSecond * dt);
            }

            TickPoison(v, awake, dt);
            MoodOffset = Mathf.MoveTowards(MoodOffset, Moods[Tier], dt);
            HeartGain = Mathf.MoveTowards(HeartGain, HeartGains[Tier], HeartPerSecond * dt);
            Blur = Mathf.MoveTowards(Blur, Blurs[Tier], dt * 0.05f);
            Sway = Mathf.MoveTowards(Sway, Sways[Tier], dt * 0.25f);
        }

        private int TierNow(CuConfig config)
        {
            float poisonedAfter = config.PoisonedAfter.Value;
            if (poisonedAfter > 0f && _inARow >= poisonedAfter + _luck)
            {
                return Poisoned;
            }

            float lightheadedAfter = config.LightheadedAfter.Value;
            if (lightheadedAfter > 0f && _inARow >= lightheadedAfter)
            {
                return Lightheaded;
            }

            return _buzz > 0f ? 1 : 0;
        }

        private void TickPoison(CuVitals v, bool awake, float dt)
        {
            if (Tier < Poisoned)
            {
                _poisoned = false;
                return;
            }

            if (!_poisoned)
            {
                _poisoned = true;
                _faintIn = FirstFaintAfter;
                _vomitIn = Random.Range(100f, 160f);
                v.Vomit.StartNow();
            }

            if (!awake)
            {
                return;
            }

            _vomitIn -= dt;
            if (_vomitIn <= 0f)
            {
                _vomitIn = Random.Range(100f, 160f);
                v.Vomit.Start();
            }

            _faintIn -= dt;
            if (_faintIn <= 0f)
            {
                _faintIn = Random.Range(120f, 180f);
                if (Random.value < FaintChance)
                {
                    WantedKnockOut = FaintSeconds;
                }
            }
        }
    }
}
