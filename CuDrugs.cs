using System;
using System.Collections.Generic;
using UnityEngine;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// What stims, painkillers and energy drinks do beyond Tarkov's own effects. Opioids follow C:U's
    /// Painkillers.cs, stimulants the timed steps in its Liquids.cs. Tarkov's many other stims and its
    /// ordinary pills have no twin in C:U; they only matter when you take too many.
    /// </summary>
    internal sealed class CuDrugs
    {
        private enum Kind
        {
            /// <summary>C:U's morphine. The amount is C:U's opiateAmount.</summary>
            Opioid,

            /// <summary>C:U's mid-grade stimulant. The amount is seconds.</summary>
            Stimulant,

            /// <summary>C:U's high-grade stimulant. The amount is seconds.</summary>
            StrongStimulant,

            /// <summary>C:U's epinephrine. The amount is seconds.</summary>
            Epinephrine,

            /// <summary>Healing stims: harmless until there are too many at once. The amount is seconds.</summary>
            Medicine,

            /// <summary>Ordinary painkillers. The amount is a load that wears off.</summary>
            Pills,

            /// <summary>Energy drinks. The amount is seconds.</summary>
            Caffeine,

            /// <summary>Halves everything here but opioids. The amount is sickness it takes away.</summary>
            Antidote,

            /// <summary>Helps against ordinary painkillers only. The amount is seconds of wearing off.</summary>
            Milk
        }

        /// <summary>By template id. An injector that is not listed counts as a stimulant.</summary>
        private static readonly Dictionary<string, (Kind Kind, float Amount)> Items =
            new Dictionary<string, (Kind, float)>
            {
                ["544fb3f34bdc2d03748b456a"] = (Kind.Opioid, 40f), // Morphine
                ["637b620db7afa97bfc3d7009"] = (Kind.Opioid, 28f), // Trimadol

                ["544fb37f4bdc2dee738b4567"] = (Kind.Pills, 25f), // Analgin
                [CuStims.Ibuprofen] = (Kind.Pills, 30f), // Ibuprofen

                [CuStims.Adrenaline] = (Kind.Epinephrine, 120f), // Adrenaline

                [CuStims.Obdolbos] = (Kind.StrongStimulant, 240f), // Obdolbos
                ["637b60c3b7afa97bfc3d7001"] = (Kind.StrongStimulant, 240f), // Obdolbos 2

                ["5c0e531286f7747fa54205c2"] = (Kind.Stimulant, 180f), // SJ1
                [CuStims.Sj6] = (Kind.Stimulant, 180f), // SJ6
                ["5fca13ca637ee0341a484f46"] = (Kind.Stimulant, 180f), // SJ9
                [CuStims.Sj12] = (Kind.Stimulant, 180f), // SJ12
                ["5ed5160a87bb8443d10680b5"] = (Kind.Stimulant, 180f), // Meldonin
                ["5ed51652f6c34d2cc26336a1"] = (Kind.Stimulant, 180f), // M.U.L.E.
                ["637b6179104668754b72f8f5"] = (Kind.Stimulant, 180f), // PNB
                ["66507eabf5ddb0818b085b68"] = (Kind.Stimulant, 180f), // 2A2-(b-TG)
                ["5ed515c8d380ab312177c0fa"] = (Kind.Stimulant, 180f), // 3-(b-TG)
                ["5ed515e03a40a50460332579"] = (Kind.Stimulant, 180f), // L1

                ["5c0e530286f7747fa1419862"] = (Kind.Medicine, 120f), // Propital
                ["5c0e534186f7747fa1419867"] = (Kind.Medicine, 120f), // eTG-change
                [Zagustin] = (Kind.Medicine, 120f),
                [CuClots.Ahf1M] = (Kind.Medicine, 120f), // AHF1-M
                [CuClots.Perfotoran] = (Kind.Medicine, 120f), // Perfotoran
                ["5fca138c2a7b221b2852a5c6"] = (Kind.Antidote, 25f), // xTG-12
                ["5ed515ece452db0eb56fc028"] = (Kind.Medicine, 120f), // P22

                ["5751496424597720a27126da"] = (Kind.Caffeine, 900f), // Hot Rod
                ["5751435d24597720a27126d1"] = (Kind.Caffeine, 900f), // Max Energy
                ["60b0f93284c20f0feb453da7"] = (Kind.Caffeine, 600f), // RatCola
                ["57514643245977207f2c2d09"] = (Kind.Caffeine, 300f), // TarCola

                ["575146b724597720a27126d5"] = (Kind.Milk, 180f) // Pack of milk
            };

        /// <summary>The one item in Tarkov that stops bleeding from the inside.</summary>
        internal const string Zagustin = "5c0e533786f7747fa23f4d47";

        // Overdose above these. The first three are C:U's.
        private const float StimulantLimit = 220f;
        private const float StrongLimit = 320f;
        private const float EpinephrineLimit = 240f;
        private const float MedicineLimit = 300f;
        private const float PillLimit = 75f;
        private const float PillBrainLimit = 110f;

        private const float PillsWearOffPerSecond = 0.08f;

        // One syringe out of a medkit: a quarter of the morphine item, so a few in a row are felt and one is not a problem.
        private const float KitOpioid = 10f;

        // One pill out of a medkit. Tarkov gives no painkiller effect for these, so the relief is ours.
        private const float KitPill = 10f;
        private const float KitPillSeconds = 40f;
        private const float KitPillReliefPerSecond = 1f;
        private const float ComedownSeconds = 30f;

        // C:U's naltrexone eases sickness slowly too. The numbers are this mod's own.
        private const float AntidoteReliefPerSecond = 1f;
        private const float MilkRelief = 5f;

        private float _opioid;
        private float _tolerance;
        private float _stimulant;
        private float _strong;
        private float _epinephrine;
        private float _medicine;
        private float _pills;
        private float _pillRelief;
        private float _strongPeak;
        private float _stimulantPeak;
        private float _caffeine;
        private float _antidoteRelief;
        private float _stepTimer;
        private float _overdoseTime;
        private int _epinephrineDoses;

        /// <summary>What single stims do besides this.</summary>
        internal readonly CuStims Stims = new CuStims();

        /// <summary>An adrenaline shot is working: pain waits until it is over.</summary>
        internal bool HidesPain => _epinephrine > 0f;

        /// <summary>C:U's actualOpiateReception. Above zero you are drugged, below zero in withdrawal.</summary>
        internal float Opioid { get; private set; }

        internal bool Stimulated => _stimulant > 0f || _strong > 0f || _epinephrine > 0f;

        /// <summary>C:U's onHardStimulants, which makes colours loud. Adrenaline does not count.</summary>
        internal bool HardStimulants => _stimulant > 0f || _strong > 0f;

        /// <summary>Overdose of anything that is not an opioid.</summary>
        internal bool Overdosed => _overdoseTime > 0f;

        internal bool Energized => _caffeine > 0f;

        /// <summary>Shaking hands: overdose, coming down, withdrawal. 0 to 1.</summary>
        internal float Shake { get; private set; }

        /// <summary>Added to mood while it lasts, as in C:U.</summary>
        internal float MoodOffset => (Opioid > 0f ? Opioid : Mathf.Max(Opioid * 1.66f, -80f)) + Stims.MoodOffset;

        internal float ConsciousnessCap => 100f - Mathf.Max(0f, Opioid * 0.7f);

        /// <summary>Taken off the breathing rate.</summary>
        internal float BreathLoss => Mathf.Max(0f, Opioid);

        internal void Reset()
        {
            _opioid = _tolerance = _stimulant = _strong = _epinephrine = _medicine = _pills = _pillRelief = 0f;
            _strongPeak = _stimulantPeak = _caffeine = _antidoteRelief = _stepTimer = _overdoseTime = 0f;
            _epinephrineDoses = 0;
            Stims.Reset();
            Opioid = 0f;
            Shake = 0f;
        }

        /// <summary>A last stand must not end in the same overdose a moment later.</summary>
        internal void Ease()
        {
            _opioid = Mathf.Min(_opioid, _tolerance + 20f);
            _tolerance = Mathf.Min(_tolerance, _opioid + 15f);
            _stimulant = Mathf.Min(_stimulant, StimulantLimit * 0.5f);
            _strong = Mathf.Min(_strong, StrongLimit * 0.5f);
            _epinephrine = Mathf.Min(_epinephrine, EpinephrineLimit * 0.5f);
            _medicine = Mathf.Min(_medicine, MedicineLimit * 0.5f);
            _pills = Mathf.Min(_pills, PillLimit * 0.5f);
            _strongPeak = Mathf.Min(_strongPeak, StrongLimit);
            _stimulantPeak = Mathf.Min(_stimulantPeak, StimulantLimit);
            Opioid = Mathf.Min(Opioid, 20f);
            _overdoseTime = 0f;
            Stims.Ease();
        }

        /// <summary>
        /// Call once when an item was used. <paramref name="share"/> is below 1 for a drink that was
        /// not finished. Items that do nothing here are ignored.
        /// </summary>
        internal void Take(string template, bool injector, float share, CuVitals v)
        {
            if (!Items.TryGetValue(template, out (Kind Kind, float Amount) item))
            {
                if (!injector)
                {
                    return;
                }

                item = (Kind.Stimulant, 180f);
            }

            float amount = item.Amount * Mathf.Clamp01(share);
            switch (item.Kind)
            {
                case Kind.Opioid:
                    _opioid += amount;
                    break;
                case Kind.Stimulant:
                    _stimulant += amount;
                    _stimulantPeak = Mathf.Max(_stimulantPeak, _stimulant);
                    break;
                case Kind.StrongStimulant:
                    _strong += amount;
                    _strongPeak = Mathf.Max(_strongPeak, _strong);
                    break;
                case Kind.Epinephrine:
                    _epinephrine += amount;
                    _epinephrineDoses++;
                    break;
                case Kind.Medicine:
                    _medicine += amount;
                    break;
                case Kind.Pills:
                    _pills += amount;
                    break;
                case Kind.Caffeine:
                    _caffeine += amount;
                    v.Fatigue = Mathf.Min(100f, v.Fatigue + amount / 30f);
                    v.Nausea = Mathf.Min(100f, v.Nausea + amount / 150f);
                    break;
                case Kind.Antidote:
                    TakeAntidote(amount);
                    return;
                case Kind.Milk:
                    DrinkMilk(amount, Mathf.Clamp01(share), v);
                    return;
            }

            if (template == Zagustin)
            {
                v.InternalBleeding *= 0.2f;
            }

            Stims.Take(template, v);
        }

        /// <summary>One injection or pill that a medkit's animation shows.</summary>
        internal void TakeFromKit(bool pill, float strength)
        {
            if (pill)
            {
                _pills += KitPill * strength;
                _pillRelief += KitPillSeconds * strength;
            }
            else
            {
                _opioid += KitOpioid * strength;
            }
        }

        /// <summary>
        /// Opioids are left alone. An overdose this ends is forgotten, so the comedown is the mild one.
        /// </summary>
        private void TakeAntidote(float relief)
        {
            _stimulant *= 0.5f;
            _strong *= 0.5f;
            _epinephrine *= 0.5f;
            _medicine *= 0.5f;
            _pills *= 0.5f;
            _caffeine *= 0.5f;
            _stimulantPeak = _stimulant;
            _strongPeak = _strong;
            _antidoteRelief += relief;
            Stims.EaseSj6();
        }

        /// <summary>Does nothing without painkillers in the blood.</summary>
        private void DrinkMilk(float seconds, float share, CuVitals v)
        {
            if (_pills <= 0f)
            {
                return;
            }

            _pills = Mathf.Max(0f, _pills - PillsWearOffPerSecond * seconds);
            v.Nausea = Mathf.Max(0f, v.Nausea - MilkRelief * share);
        }

        /// <summary>Call every frame while alive in a raid and not dying.</summary>
        /// <param name="knock">Takes consciousness away at once.</param>
        internal void Tick(CuVitals v, Action<float> knock, float dt)
        {
            TickOpioid(v, dt);
            _caffeine = Mathf.Max(0f, _caffeine - dt);
            _pills = Mathf.Max(0f, _pills - PillsWearOffPerSecond * dt);
            _overdoseTime = Mathf.Max(0f, _overdoseTime - dt);
            if (_pillRelief > 0f)
            {
                _pillRelief = Mathf.Max(0f, _pillRelief - dt);
                v.EasePain(KitPillReliefPerSecond * dt);
            }

            // C:U runs its drugs in steps of one second, with a chance per step for the nasty surprises.
            _stepTimer += dt;
            if (_stepTimer >= 1f)
            {
                _stepTimer = Mathf.Min(_stepTimer - 1f, 1f);
                float shake = 0f;
                StepStimulant(v, knock, ref shake);
                StepStrong(v, knock, ref shake);
                StepEpinephrine(v, ref shake);
                StepMedicine(v);
                StepPills(v);
                StepAntidote(v);
                v.Clots.Step(v);
                Stims.Step(v, knock, ref shake);
                if (Opioid < -25f)
                {
                    shake = Mathf.Max(shake, 0.5f);
                }

                Shake = shake;
            }
        }

        private void TickOpioid(CuVitals v, float dt)
        {
            if (_opioid <= 0f && _tolerance <= 0f && Mathf.Approximately(Opioid, 0f))
            {
                Opioid = 0f;
                return;
            }

            float reception = _opioid - _tolerance;
            Opioid = Mathf.MoveTowards(Opioid, reception, dt * 5f);

            float adapt = _tolerance < _opioid ? 0.08f : 0.04f;
            if (reception > 45f)
            {
                adapt += 0.022f;
            }
            else if (reception < -30f)
            {
                adapt += 0.025f;
            }

            _tolerance = Mathf.Max(0f, Mathf.MoveTowards(_tolerance, _opioid, adapt * dt));

            float decay = 0.059f;
            decay += _opioid > 100f ? 0.05f : 0f;
            decay += _opioid > 130f ? 0.07f : 0f;
            decay += _opioid > 160f ? 0.09f : 0f;
            decay += _opioid > 195f ? 0.11f : 0f;
            decay += _opioid > 235f ? 0.13f : 0f;
            decay += _opioid > 260f ? 0.15f : 0f;
            decay += _opioid > 300f ? 0.18f : 0f;
            _opioid = Mathf.Max(0f, _opioid - decay * dt);

            if (Opioid > 0f)
            {
                v.EasePain(Opioid * 0.3f * dt);
            }

            if (Opioid > 30f)
            {
                v.Fatigue = Mathf.Max(0f, v.Fatigue - Opioid * 0.0025f * dt);
            }

            if (Opioid < -16f)
            {
                v.Nausea = Mathf.Min(100f, v.Nausea + 0.09f * dt);
            }

            if (Opioid < -34f)
            {
                v.Blood.StrainHeart(dt);
            }
        }

        private void StepStimulant(CuVitals v, Action<float> knock, ref float shake)
        {
            if (_stimulant <= 0f)
            {
                return;
            }

            _stimulant = Mathf.Max(0f, _stimulant - 1f);
            v.AddAdrenaline(7f);
            v.Fatigue = Mathf.Min(100f, v.Fatigue + 0.1f);
            v.Nausea = Mathf.Min(100f, v.Nausea + 0.1f);
            v.HurtInside(0.06f);

            if (_stimulant > StimulantLimit)
            {
                Overdose();
                shake = Mathf.Max(shake, 0.7f);
                v.HurtInside(0.15f);
                v.Blood.HurtBrain(0.05f);
                v.HurtChest(4f, 60f);
                if (Chance(0.1f))
                {
                    v.WantedStaminaLoss += 0.35f;
                }

                if (Chance(0.02f))
                {
                    knock(80f);
                }
            }
            else if (_stimulant < ComedownSeconds)
            {
                shake = Mathf.Max(shake, 0.25f);
                if (Chance(0.1f))
                {
                    v.WantedStaminaLoss += 0.25f;
                }
            }

            if (_stimulant <= 0f)
            {
                Crash(v, _stimulantPeak > StimulantLimit);
                _stimulantPeak = 0f;
            }
        }

        private void StepStrong(CuVitals v, Action<float> knock, ref float shake)
        {
            if (_strong <= 0f)
            {
                return;
            }

            _strong = Mathf.Max(0f, _strong - 1f);
            v.AddAdrenaline(25f);
            if (_strong > StrongLimit)
            {
                Overdose();
                shake = 1f;
                if (Chance(0.05f))
                {
                    knock(50f);
                }

                if (Chance(0.05f))
                {
                    v.WantedCooling += 1f;
                }

                if (Chance(0.06f))
                {
                    v.WantedStaminaLoss += 0.5f;
                }
            }
            else if (_strong < ComedownSeconds)
            {
                shake = Mathf.Max(shake, 0.25f);
            }

            if (_strong <= 0f)
            {
                Crash(v, _strongPeak > StrongLimit);
                _strongPeak = 0f;
            }
        }

        private void StepEpinephrine(CuVitals v, ref float shake)
        {
            if (_epinephrine <= 0f)
            {
                return;
            }

            _epinephrine = Mathf.Max(0f, _epinephrine - 1f);
            v.AddAdrenaline(100f);
            if (_epinephrine > EpinephrineLimit)
            {
                Overdose();
                shake = 1f;
                v.Blood.StrainHeart(1f);
            }
            else if (_epinephrine <= 0f)
            {
                Stims.CrashAdrenaline(v, _epinephrineDoses);
                _epinephrineDoses = 0;
            }
        }

        private void StepMedicine(CuVitals v)
        {
            if (_medicine <= 0f)
            {
                return;
            }

            _medicine = Mathf.Max(0f, _medicine - 1f);
            if (_medicine > MedicineLimit)
            {
                Overdose();
                v.Nausea = Mathf.Min(100f, v.Nausea + 0.6f);
            }
        }

        /// <summary>Too many ordinary painkillers eat the stomach: sickness first, then blood. Sooner with alcohol.</summary>
        private void StepPills(CuVitals v)
        {
            float load = _pills * v.Alcohol.PillFactor;
            if (load <= PillLimit)
            {
                return;
            }

            Overdose();
            v.Nausea = Mathf.Min(100f, v.Nausea + 0.25f);
            v.HurtInside(0.15f);
            if (load > PillBrainLimit)
            {
                v.Blood.HurtBrain(0.03f);
            }
        }

        private void StepAntidote(CuVitals v)
        {
            if (_antidoteRelief <= 0f)
            {
                return;
            }

            float relief = Mathf.Min(_antidoteRelief, AntidoteReliefPerSecond);
            _antidoteRelief -= relief;
            v.Nausea = Mathf.Max(0f, v.Nausea - relief);
        }

        /// <summary>C:U takes 30 energy and makes you vomit after every dose. Here only an overdose does both.</summary>
        private static void Crash(CuVitals v, bool overdosed)
        {
            v.Fatigue = Mathf.Max(0f, v.Fatigue - (overdosed ? 30f : 10f));
            if (overdosed)
            {
                v.Vomit.Start();
            }
        }

        private void Overdose()
        {
            _overdoseTime = 3f;
        }

        private static bool Chance(float chance)
        {
            return UnityEngine.Random.value < chance;
        }
    }
}
