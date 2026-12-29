using System.Collections.Generic;
using UnityEngine;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// Drunkenness and the hangover after it
    /// </summary>
    internal sealed class CuAlcohol
    {
        /// <param name="Alcohol">Points of one full drink.</param>
        /// <param name="Strong">A second one of these may come back up.</param>
        private readonly record struct Drink(string Name, float Alcohol, float Sickness, bool Strong);

        private static readonly Drink Vodka = new Drink("Tarkovskaya vodka", 60f, 30f, true);

        private static readonly Dictionary<string, Drink> Drinks = new Dictionary<string, Drink>
        {
            ["62a09f32621468534a797acb"] = new Drink("Pevko beer", 30f, 8f, false),
            ["5d403f9186f7743cac3f229b"] = new Drink("Dan Jackiel whiskey", 50f, 20f, true),
            ["5d40407c86f774318526545a"] = Vodka,
            ["614451b71e5874611e2c7ae5"] = Vodka,
            ["5d1b376e86f774252519444e"] = new Drink("Fierce Hatchling moonshine", 80f, 35f, true)
        };

        internal const int Wasted = 3;
        internal const int Poisoned = 4;

        // The four stages: tipsy, drunk, wasted, alcohol poisoning. The first number of each row is being sober.
        private static readonly float[] Thresholds = { 10f, 35f, 70f, 130f };
        private static readonly float[] PainShares = { 1f, 0.85f, 0.7f, 0.55f, 0.55f };
        private static readonly float[] Moods = { 0f, 8f, 15f, 20f, 0f };
        private static readonly float[] TraumaFades = { 1f, 2f, 3f, 4f, 1f };
        private static readonly float[] BleedShares = { 1f, 1f, 1.1f, 1.2f, 1.3f };
        private static readonly float[] Blurs = { 0f, 0f, 0.25f, 0.35f, 0.45f };
        private static readonly float[] Sways = { 0f, 0.4f, 1.2f, 2.8f, 2.8f };

        private const float Most = 250f;
        private const float WearOffPerSecond = 6f / 60f;
        private const float KickInSeconds = 20f;

        /// <summary>C:U's cooling for each point of its sickness.</summary>
        private const float CoolingPerSickness = 2.5f / 70f;

        private const float AlreadyDrinking = 30f;
        private const float SecondDrinkVomits = 0.6f;

        private const float FirstPassOutAfter = 20f;
        private const float FirstPassOutSeconds = 30f;
        private const float NextPassOutSeconds = 20f;

        // One morphine and a vodka: about as bad as two morphine. Never as bad as three by itself.
        private const float BreathPerAlcohol = 0.6f;
        private const float MostBreathLoss = 45f;
        private const float FullOpioid = 20f;

        private const float PillsCount = 1.5f;

        /// <summary>Straining stops here, so that the heart is out of rhythm but does not stop because of this alone.</summary>
        private const float MostStrain = 45f;

        private const float HangoverFrom = 35f;
        private const float HangoverPerPoint = 5f;
        private const float ReturnsLonger = 1.25f;
        private const float LongestHangover = 900f;
        private const float WaterShortens = 150f;
        private const float SleepItOff = 5f;
        private const float Headache = 16f;

        /// <summary>Below the 31 pain that keeps you from sleeping it off.</summary>
        private const float DaylightHeadache = 28f;

        private const float HangoverMood = -10f;
        private const float HangoverTired = 1.5f;
        private const float HangoverThirst = 0.5f;
        private const float ThirstFloor = 20f;
        private const float ThirstStep = 4f;

        private const float TripAfter = 2f;
        private const float TripPerSecond = 0.09f;
        private const float TripPause = 20f;

        private const float SquintDark = 0.3f;
        private const float SquintBlink = 0.8f;
        private const float BlinkSeconds = 0.35f;

        private float _stomach;
        private float _absorb;
        private float _peak;
        private float _carried;
        private float _vomitIn;
        private bool _poisoned;
        private float _passOutIn;
        private bool _passedOut;
        private float _slept;
        private float _thirst;
        private float _sprinted;
        private float _tripPause;
        private bool _daylight;
        private float _squint;
        private float _blink;
        private float _nextBlink;

        /// <summary>Alcohol in the blood. One vodka is 60, and 6 wear off in a minute.</summary>
        internal float Level { get; private set; }

        /// <summary>0 sober, 1 tipsy, 2 drunk, 3 wasted, 4 alcohol poisoning.</summary>
        internal int Tier { get; private set; }

        /// <summary>Seconds of the hangover that are left. Zero while there is still alcohol in you.</summary>
        internal float Hangover { get; private set; }

        internal bool HungOver => Hangover > 0f;

        internal bool IsPoisoned => Tier >= Poisoned;

        /// <summary>Set for one step when you must drop now. The owner clears it.</summary>
        internal float WantedKnockOut;

        /// <summary>Added to what you feel right now, not to the lasting mood.</summary>
        internal float MoodOffset { get; private set; }

        /// <summary>Multiplies the pain you feel, but only without Tarkov's own painkiller.</summary>
        internal float PainShare => PainShares[Tier];

        internal float TraumaFade => TraumaFades[Tier];

        internal float BleedShare => BleedShares[Tier];

        /// <summary>Taken off the breathing rate, only together with an opioid.</summary>
        internal float BreathLoss { get; private set; }

        /// <summary>Ordinary painkillers count this much.</summary>
        internal float PillFactor => Tier > 0 ? PillsCount : 1f;

        internal float TiredFactor => HungOver ? HangoverTired : 1f;

        /// <summary>Resting pain in the head, 0 to 100.</summary>
        internal float HeadAche => !HungOver ? 0f : _daylight ? DaylightHeadache : Headache;

        /// <summary>For the shader's blur, on the same scale as dirt in the eyes.</summary>
        internal float Blur { get; private set; }

        /// <summary>Screen Effect - 0 to 1.</summary>
        internal float DoubleVision { get; private set; }

        /// <summary>Degrees that the view drifts to each side.</summary>
        internal float Sway { get; private set; }

        /// <summary>0 to 1: eyes narrowed against the daylight.</summary>
        internal float Squint => Mathf.Max(_squint * SquintDark, _blink > 0f ? SquintBlink * Mathf.Sin(Mathf.PI * _blink / BlinkSeconds) : 0f);

        internal void Reset()
        {
            Level = _stomach = _absorb = _peak = _carried = Hangover = 0f;
            _vomitIn = _passOutIn = _slept = _thirst = _sprinted = _tripPause = 0f;
            _squint = _blink = _nextBlink = 0f;
            _poisoned = _passedOut = _daylight = false;
            Tier = 0;
            MoodOffset = BreathLoss = Blur = DoubleVision = Sway = 0f;
            WantedKnockOut = 0f;
        }

        /// <summary>For a last stand: you are at most tipsy, and whatever was running stops.</summary>
        internal void Ease()
        {
            Level = Mathf.Min(Level, HangoverFrom - 5f);
            Tier = TierOf(Level);
            _stomach = _carried = Hangover = _vomitIn = _passOutIn = 0f;
            _poisoned = _passedOut = false;
            WantedKnockOut = 0f;
        }

        /// <summary>Call once when a drink was used. False when it is no alcohol.</summary>
        /// <param name="share">Part of a whole item that was consumed.</param>
        internal bool Take(string template, float share, CuVitals v)
        {
            if (template == null || !Drinks.TryGetValue(template, out Drink drink))
            {
                return false;
            }

            share = Mathf.Clamp01(share);
            bool again = drink.Strong && share > 0.3f && Level + _stomach >= AlreadyDrinking;
            float added = Mathf.Min(drink.Alcohol * share, Mathf.Max(0f, Most - Level - _stomach));
            _stomach += added;
            _absorb = Mathf.Max(_stomach > added ? _absorb : 0f, _stomach / KickInSeconds);
            float sickness = drink.Sickness * share;
            v.Nausea = Mathf.Min(100f, v.Nausea + sickness);
            v.WantedCooling += sickness * CoolingPerSickness;

            if (again && Random.value < SecondDrinkVomits)
            {
                _vomitIn = Random.Range(15f, 40f);
            }

            return true;
        }

        /// <summary>Water shortens a hangover, or the one that is put off.</summary>
        internal void DrinkWater(float share)
        {
            float less = WaterShortens * Mathf.Clamp01(share);
            Hangover = Mathf.Max(0f, Hangover - less);
            _carried = Mathf.Max(0f, _carried - less);
        }

        /// <summary>Call every frame while alive in a raid and not dying.</summary>
        /// <param name="awake">False while unconscious or on the ground.</param>
        /// <param name="sleeping">Real sleep, not a knockout.</param>
        /// <param name="daylight">Outside by day.</param>
        internal void Tick(CuVitals v, bool awake, bool sleeping, bool daylight, float dt)
        {
            _daylight = daylight;
            if (_stomach > 0f)
            {
                float moved = Mathf.Min(_stomach, _absorb * dt);
                _stomach -= moved;
                Level = Mathf.Min(Most, Level + moved);
            }
            else
            {
                Level = Mathf.Max(0f, Level - WearOffPerSecond * dt);
            }

            Tier = TierOf(Level);
            TickHangover(v, sleeping, dt);
            TickMixing(v, dt);
            TickStomach(v, dt);
            TickPoison(v, awake, dt);
            Show(awake, dt);
        }

        /// <summary>True when your legs give way now. Call every frame.</summary>
        internal bool Trips(bool sprinting, float dt)
        {
            _tripPause = Mathf.Max(0f, _tripPause - dt);
            _sprinted = sprinting && Tier >= Wasted ? _sprinted + dt : 0f;
            if (_sprinted < TripAfter || _tripPause > 0f || Random.value >= TripPerSecond * dt)
            {
                return false;
            }

            _sprinted = 0f;
            _tripPause = TripPause;
            return true;
        }

        private static int TierOf(float level)
        {
            int tier = 0;
            while (tier < Thresholds.Length && level >= Thresholds[tier])
            {
                tier++;
            }

            return tier;
        }

        private void TickHangover(CuVitals v, bool sleeping, float dt)
        {
            if (Tier > 0 || _stomach > 0f)
            {
                // Hair of the dog: it goes away for now.
                _carried += Hangover;
                Hangover = 0f;
                _peak = Mathf.Max(_peak, Level);
                _slept = 0f;
                return;
            }

            if (_peak > 0f)
            {
                float seconds = _peak >= HangoverFrom || _carried > 0f ? _peak * HangoverPerPoint : 0f;
                Hangover = Mathf.Min(LongestHangover, seconds + _carried * ReturnsLonger);
                _peak = _carried = 0f;
            }

            if (!HungOver)
            {
                _slept = _thirst = 0f;
                return;
            }

            Hangover = Mathf.Max(0f, Hangover - dt);
            _slept = sleeping ? _slept + dt : 0f;
            if (_slept >= SleepItOff)
            {
                Hangover = 0f;
                return;
            }

            _thirst += dt;
            if (_thirst >= ThirstStep)
            {
                v.ChangeThirst(-CuVitals.HydrationDrainPerSecond * HangoverThirst * _thirst, ThirstFloor);
                _thirst = 0f;
            }
        }

        private void TickMixing(CuVitals v, float dt)
        {
            float opioid = Mathf.Clamp01(v.Drugs.Opioid / FullOpioid);
            BreathLoss = Tier > 0 ? Mathf.Min(MostBreathLoss, Level * BreathPerAlcohol) * opioid : 0f;
            if (Tier >= Wasted && v.Drugs.Stimulated && v.Blood.Fibrillation < MostStrain)
            {
                v.Blood.StrainHeart(dt);
            }
        }

        private void TickStomach(CuVitals v, float dt)
        {
            if (_vomitIn <= 0f)
            {
                return;
            }

            _vomitIn -= dt;
            if (_vomitIn <= 0f)
            {
                _vomitIn = 0f;
                v.Vomit.Start();
            }
        }

        private void TickPoison(CuVitals v, bool awake, float dt)
        {
            if (Tier < Poisoned)
            {
                _poisoned = _passedOut = false;
                return;
            }

            if (!_poisoned)
            {
                _poisoned = true;
                _passOutIn = FirstPassOutAfter;
                v.Vomit.StartNow();
            }

            if (!awake)
            {
                return;
            }

            _passOutIn -= dt;
            if (_passOutIn <= 0f)
            {
                WantedKnockOut = _passedOut ? NextPassOutSeconds : FirstPassOutSeconds;
                _passedOut = true;
                _passOutIn = Random.Range(120f, 180f);
            }
        }

        private void Show(bool awake, float dt)
        {
            MoodOffset = Mathf.MoveTowards(MoodOffset, HungOver ? HangoverMood : Moods[Tier], dt);
            Blur = Mathf.MoveTowards(Blur, Blurs[Tier], dt * 0.05f);
            Sway = Mathf.MoveTowards(Sway, Sways[Tier], dt * 0.25f);
            float apart = Tier >= Wasted ? Mathf.Lerp(0.5f, 1f, Mathf.InverseLerp(70f, 130f, Level)) : 0f;
            DoubleVision = Mathf.MoveTowards(DoubleVision, apart, dt * 0.1f);

            bool squints = HungOver && _daylight && awake;
            _squint = Mathf.MoveTowards(_squint, squints ? 1f : 0f, dt);
            _blink = Mathf.Max(0f, _blink - dt);
            _nextBlink -= dt;
            if (squints && _nextBlink <= 0f)
            {
                _blink = BlinkSeconds;
                _nextBlink = Random.Range(4f, 9f);
            }
        }
    }
}
