using UnityEngine;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// What single drugs do on top of <see cref="CuDrugs"/>: adrenaline that hides pain and gives it back,
    /// Obdolbos' roll of the dice, SJ12's comedown, Zagustin clots, SJ6 addiction and ibuprofen's stomach.
    /// C:U has a twin only for the clot (its stroke) and for epinephrine; the other numbers are this mod's own.
    /// The hollow roll stands in for Tarkov's instant death. Nothing here kills by itself: every loss stops at a floor.
    /// </summary>
    internal sealed class CuStims
    {
        internal const string Adrenaline = "5c10c8fd86f7743d7d706df3";
        internal const string Obdolbos = "5ed5166ad380ab312177c100";
        internal const string Sj12 = "637b612fb7afa97bfc3d7005";
        internal const string Sj9 = "5fca13ca637ee0341a484f46";
        internal const string Sj6 = "5c0e531d86f7747fa23f4d42";
        internal const string Ibuprofen = "5af0548586f7743a532b7e99";

        private enum Roll
        {
            Boost,
            Bliss,
            Vomit,
            Shakes,
            Fever,
            PassOut,
            Hollow
        }

        // Just below what knocks you out by itself.
        private const float ReturnedPainLimit = 72f;
        private const float ReturnedPainShare = 0.9f;
        private const float CrashSeconds = 60f;

        // Shares of the Obdolbos rolls. The rest is bad, and the hollow roll takes its share from there.
        private const float GoodShare = 0.45f;

        private const float RollDelay = 8f;
        private const float BoostSeconds = 180f;
        private const float BadSeconds = 90f;

        // The times are Tarkov's: SJ9 cools for 300 seconds, SJ12 for 600 and then warms for 300. The degrees are its -7, -4
        // and +6, scaled down to a body that is freezing at 28.
        private const float Sj9Seconds = 300f;
        private const float Sj9Degrees = -2.8f;
        private const float Sj12Seconds = 600f;
        private const float Sj12Degrees = -1.6f;
        private const float ComedownSeconds = 300f;
        private const float ComedownDegrees = 2.4f;
        private const float DegreesPerSecond = 0.05f;
        private const float FeverLimit = 40.2f;

        private const float ThickAbove = 60f;
        private const float ClotChancePerPoint = 0.0001f;
        private const float StrokeSeconds = 120f;
        private const float StrokeBrainLoss = 12f;
        private const float StrokeBrainPerSecond = 0.05f;
        private const float StrokeBrainFloor = 35f;

        // The effect of one SJ6 lasts 240 seconds in Tarkov.
        private const float Sj6Seconds = 240f;
        private const float CravingSeconds = 60f;
        private const float WithdrawalPerHabit = 150f;
        private const int MostHabit = 4;
        private const float TiredFloor = 12f;

        private const float IbuprofenSeconds = 280f;
        private const float StomachPerSecond = 1f / 420f;

        private float _crash;
        private float _rollIn;
        private float _boost;
        private float _bliss;
        private float _bad;
        private bool _badFever;
        private float _sj12In;
        private float _comedown;
        private float _sj9;
        private bool _thick;
        private float _stroke;
        private bool _struck;
        private int _habit;
        private float _sinceSj6;
        private float _ibuprofen;
        private float _stomach;

        /// <summary>Set for one step when you must drop now. The owner clears it.</summary>
        internal float WantedKnockOut;

        /// <summary>Set when a clot reaches the brain. The owner shows the flash and clears it.</summary>
        internal bool WantedFlash;

        /// <summary>Set for one step by the hollow roll. The owner clears it.</summary>
        internal bool WantedHollow;

        /// <summary>Chance of the hollow roll, 0 to 0.5.</summary>
        internal float HollowChance;

        internal bool Crashing => _crash > 0f;

        /// <summary>0 nothing, 1 the good roll, 2 a bad one.</summary>
        internal int ObdolbosTier => _bad > 0f ? 2 : _boost > 0f || _bliss > 0f ? 1 : 0;

        /// <summary>0 nothing, 1 chills, 2 overheating.</summary>
        internal int Sj12Tier => _comedown > 0f ? 2 : _sj12In > 0f ? 1 : 0;

        /// <summary>Degrees the running SJ stims move the body by. With shared temperature Tarkov does it itself.</summary>
        internal float BodyHeat => (_sj9 > 0f ? Sj9Degrees : 0f) + (_sj12In > 0f ? Sj12Degrees : 0f)
                                   + (_comedown > 0f ? ComedownDegrees : 0f);

        /// <summary>0 nothing, 1 thick blood, 2 stroke.</summary>
        internal int ClotTier => _stroke > 0f ? 2 : _thick ? 1 : 0;

        /// <summary>0 nothing, 1 craving, 2 withdrawal.</summary>
        internal int Sj6Tier => _habit < 2 || _sinceSj6 < Sj6Seconds ? 0 : _sinceSj6 < Sj6Seconds + CravingSeconds ? 1 : 2;

        /// <summary>Multiplies pain on top of Tarkov's painkiller. Ibuprofen: half as much gets through.</summary>
        internal float Dulling => _ibuprofen > 0f ? 0.5f : 1f;

        internal float MoodOffset => (_bliss > 0f ? 25f : 0f) + (_boost > 0f ? 15f : 0f) - (_crash > 0f ? 15f : 0f)
                                     - (Sj6Tier == 2 ? 10f + 4f * _habit : Sj6Tier == 1 ? 5f : 0f);

        internal void Reset()
        {
            Ease();
            _ibuprofen = _stomach = _sinceSj6 = 0f;
            _habit = 0;
        }

        /// <summary>For a last stand: everything bad that is running stops.</summary>
        internal void Ease()
        {
            _crash = _rollIn = _boost = _bliss = _bad = _sj12In = _comedown = _sj9 = _stroke = 0f;
            _thick = _struck = false;
            _badFever = false;
            _habit = Mathf.Min(_habit, 1);
            WantedKnockOut = 0f;
            WantedFlash = false;
            WantedHollow = false;
        }

        /// <summary>Call once per finished use.</summary>
        internal void Take(string template, CuVitals v)
        {
            switch (template)
            {
                case Obdolbos:
                    _rollIn = RollDelay;
                    break;
                case Sj12:
                    _comedown = 0f;
                    _sj12In = Sj12Seconds;
                    break;
                case Sj9:
                    _sj9 = Sj9Seconds;
                    break;
                case Sj6:
                    _habit = Mathf.Min(MostHabit, _habit + 1);
                    _sinceSj6 = 0f;
                    break;
                case Ibuprofen:
                    TakeIbuprofen(v);
                    break;
            }
        }

        /// <summary>The antidote: one dose less to be hooked on. Below two there is no craving.</summary>
        internal void EaseSj6()
        {
            _habit = Mathf.Max(0, _habit - 1);
        }

        private void TakeIbuprofen(CuVitals v)
        {
            _ibuprofen = IbuprofenSeconds;
            _stomach += 1f;
            v.EasePain(10f);
            if (_stomach <= 1.3f)
            {
                Sicken(v, 6f);
                return;
            }

            Sicken(v, 14f);
            v.HurtPart(EBodyPart.Stomach, 35f, 45f);
            if (_stomach > 2.3f)
            {
                v.HurtInside(4f);
                v.Vomit.Start();
            }
        }

        /// <summary>The last adrenaline is gone: all the pain it hid comes back, and you are spent.</summary>
        internal void CrashAdrenaline(CuVitals v, int doses)
        {
            v.ReturnPain(ReturnedPainShare, ReturnedPainLimit);
            _crash = CrashSeconds;
            Tire(v, 10f + 10f * Mathf.Max(1, doses));
            v.WantedStaminaLoss += 1f;
        }

        internal void Step(CuVitals v, System.Action<float> knock, ref float shake)
        {
            _ibuprofen = Mathf.Max(0f, _ibuprofen - 1f);
            _stomach = Mathf.Max(0f, _stomach - StomachPerSecond);

            if (_crash > 0f)
            {
                _crash = Mathf.Max(0f, _crash - 1f);
                shake = Mathf.Max(shake, 0.5f);
            }

            StepObdolbos(v, ref shake);
            StepSj12(v);
            StepClot(v, knock, ref shake);
            StepSj6(v, ref shake);
        }

        private void StepObdolbos(CuVitals v, ref float shake)
        {
            if (_rollIn > 0f)
            {
                _rollIn -= 1f;
                if (_rollIn <= 0f)
                {
                    _rollIn = 0f;
                    Land(v, Pick(UnityEngine.Random.value));
                }
            }

            _bliss = Mathf.Max(0f, _bliss - 1f);
            if (_boost > 0f)
            {
                _boost = Mathf.Max(0f, _boost - 1f);
                v.EasePain(1f);
                v.Fatigue = Mathf.Min(100f, v.Fatigue + 0.15f);
                v.WantedStaminaGain += 0.03f;
            }

            if (_bad > 0f)
            {
                _bad = Mathf.Max(0f, _bad - 1f);
                shake = Mathf.Max(shake, 0.7f);
                if (_badFever)
                {
                    Warm(v, FeverLimit);
                }
            }
        }

        private Roll Pick(float value)
        {
            if (value < GoodShare)
            {
                return value < 0.25f ? Roll.Boost : Roll.Bliss;
            }

            float hollow = Mathf.Clamp(HollowChance, 0f, 1f - GoodShare);
            value -= GoodShare;
            if (value < hollow)
            {
                return Roll.Hollow;
            }

            // The others share what is left, 20 to 15 to 10 to 10.
            float bad = (value - hollow) / (1f - GoodShare - hollow) * 55f;
            return bad < 20f ? Roll.Vomit : bad < 35f ? Roll.Shakes : bad < 45f ? Roll.Fever : Roll.PassOut;
        }

        private void Land(CuVitals v, Roll roll)
        {
            _boost = _bliss = _bad = 0f;
            _badFever = false;
            switch (roll)
            {
                case Roll.Boost:
                    _boost = BoostSeconds;
                    v.Fatigue = Mathf.Min(100f, v.Fatigue + 40f);
                    v.WantedStaminaGain += 1f;
                    break;
                case Roll.Bliss:
                    _bliss = BoostSeconds;
                    break;
                case Roll.Vomit:
                    _bad = 30f;
                    Sicken(v, 25f);
                    v.Vomit.StartNow();
                    break;
                case Roll.Shakes:
                    _bad = BadSeconds;
                    v.Trauma = Mathf.Min(100f, v.Trauma + 15f);
                    v.WantedStaminaLoss += 0.5f;
                    break;
                case Roll.Fever:
                    _bad = BadSeconds;
                    _badFever = true;
                    break;
                case Roll.PassOut:
                    _bad = 30f;
                    WantedKnockOut = 15f;
                    break;
                case Roll.Hollow:
                    _bad = 5f;
                    WantedHollow = true;
                    break;
            }
        }

        private void StepSj12(CuVitals v)
        {
            _sj9 = Mathf.Max(0f, _sj9 - 1f);
            if (_sj12In > 0f)
            {
                _sj12In -= 1f;
                if (_sj12In <= 0f)
                {
                    _sj12In = 0f;
                    _comedown = ComedownSeconds;
                }
            }

            if (_comedown <= 0f)
            {
                return;
            }

            _comedown = Mathf.Max(0f, _comedown - 1f);
            v.Wetness = Mathf.Max(v.Wetness, Mathf.Min(40f, v.Wetness + 0.5f));
        }

        private void StepClot(CuVitals v, System.Action<float> knock, ref float shake)
        {
            float thickness = v.Clots.Thickness;
            _thick = thickness > ThickAbove;
            _struck &= _thick;
            if (_stroke > 0f)
            {
                _stroke = Mathf.Max(0f, _stroke - 1f);
                HurtBrain(v, StrokeBrainPerSecond);
                shake = Mathf.Max(shake, 0.5f);
                return;
            }

            // One stroke until the blood was thin again.
            if (!_thick || _struck || UnityEngine.Random.value >= (thickness - ThickAbove) * ClotChancePerPoint)
            {
                return;
            }

            _stroke = StrokeSeconds;
            _struck = true;
            HurtBrain(v, StrokeBrainLoss);
            v.HurtPart(EBodyPart.Head, 45f, 60f);
            knock(35f);
            WantedFlash = true;
        }

        private void StepSj6(CuVitals v, ref float shake)
        {
            if (_habit <= 0)
            {
                return;
            }

            _sinceSj6 += 1f;
            float withdrawal = _sinceSj6 - Sj6Seconds - CravingSeconds;
            if (_habit < 2)
            {
                // One dose is forgotten after ten minutes.
                _habit = _sinceSj6 > 600f ? 0 : 1;
                return;
            }

            if (withdrawal <= 0f)
            {
                return;
            }

            if (withdrawal > WithdrawalPerHabit * _habit)
            {
                _habit = 0;
                return;
            }

            Tire(v, 0.05f * _habit);
            shake = Mathf.Max(shake, 0.15f * _habit);
            if (UnityEngine.Random.value < 0.04f * _habit)
            {
                v.WantedStaminaLoss += 0.25f;
            }
        }

        private static void Warm(CuVitals v, float limit)
        {
            if (v.Temperature < limit)
            {
                v.WantedWarming += DegreesPerSecond;
            }
        }

        private static void Sicken(CuVitals v, float amount)
        {
            v.Nausea = Mathf.Min(100f, v.Nausea + amount);
        }

        /// <summary>Never so far that you drop on the spot.</summary>
        private static void Tire(CuVitals v, float amount)
        {
            if (v.Fatigue > TiredFloor)
            {
                v.Fatigue = Mathf.Max(TiredFloor, v.Fatigue - amount);
            }
        }

        private static void HurtBrain(CuVitals v, float amount)
        {
            float room = v.Blood.Brain - StrokeBrainFloor;
            if (room > 0f)
            {
                v.Blood.HurtBrain(Mathf.Min(amount, room));
            }
        }
    }
}
