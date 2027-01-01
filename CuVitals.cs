using System;
using EFT;
using EFT.HealthSystem;
using EFT.InventoryLogic;
using CasualtiesUnescaped.Patches;
using EFTEffectManager;
using UnityEngine;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// The baseline survival model. Everything here is intentionally simple:
    /// values drift over time, health-derived values are read straight from EFT,
    /// and <see cref="CuVitalsSystem"/> turns them into moodle tiers.
    /// </summary>
    internal sealed class CuVitals
    {
        private static readonly EBodyPart[] Limbs =
        {
            EBodyPart.Head, EBodyPart.Chest, EBodyPart.Stomach, EBodyPart.LeftArm, EBodyPart.RightArm, EBodyPart.LeftLeg, EBodyPart.RightLeg
        };

        internal const float SevereSepsisFrom = 93f;
        internal const float SepticShockFrom = 97f;
        private const float SevereSepsisBrainPerSecond = 0.017f;
        private const float SepticShockBrainPerSecond = 0.067f;
        private const float AlcoholBrainPerSecond = 0.042f;

        // C:U, Body.HandleBodyTemperature and HandleLiquid: each second a share of the difference to the air is lost,
        // sweat starts at 37.5 degrees with 20 points for each degree, and each point of wetness takes 0.001 degrees.
        private const float HeatLossShare = 0.003f;
        private const float ColdLossPerDegree = 0.001f;
        private const float SweatFrom = 37.5f;
        private const float SweatPerDegree = 20f;
        private const float CoolingPerWetness = 0.001f;
        private const float WaterPerSecond = 15f;
        private const float SoakedAbove = 75f;
        private const float SoakedDrying = 1.75f;

        // C:U gives neither the heart nor adrenaline any heat. These are ours.
        private const float FastHeart = 120f;
        private const float RacingHeart = 200f;
        private const float MostHeatPerSecond = 0.05f;
        private const float HottestByEffort = 39.9f;
        private const float CoolestAfterEffort = 36.6f;

        // Air works on you slowly, a warm place helps much faster.
        private const float AirBuildupDegrees = 18f;
        private const float AirBuildupLeast = 0.4f;
        private const float AirRecoveryPerSecond = 0.012f;
        private const float GearShareInHeat = 0.5f;

        // Heat leaves more room for effort, and sweat dries badly in it.
        private const float EffortRoomPerHotDegree = 0.25f;
        private const float NoEvaporationAt = 14f;
        private const float LeastEvaporation = 0.25f;

        // From the heatstroke tier on you stop sweating and heat up by yourself, until you are properly cooled.
        private const float HeatstrokeFrom = 41.5f;
        private const float HeatstrokeUntil = 39.5f;
        private const float HeatstrokeHeat = 1.5f;
        private const float HeatstrokeAir = 8f;

        // C:U takes 0.5 brain health a second above 42 degrees. Here it already begins with the heatstroke, slowly.
        private const float HeatBrainFullFrom = 42f;
        private const float HeatBrainPerSecond = 0.5f;
        private const float HeatBrainLeast = 0.1f;

        /// <summary>A stim works faster than the weather: SJ9 is through in about a minute.</summary>
        private const float StimDriftPerSecond = 0.03f;

        private const float DryThirst = 15f;

        // A drink wears off slowly. At most this much at once, so that drinking alone never makes you cold.
        private const float DrinkFadePerSecond = 0.001f;
        private const float MostDrinkCooling = 1.1f;
        private const float CannedShare = 1.7f;

        private static readonly System.Collections.Generic.HashSet<string> Cans = new System.Collections.Generic.HashSet<string>
        {
            "57514643245977207f2c2d09", // TarCola
            "60b0f93284c20f0feb453da7", // RatCola
            "5751496424597720a27126da", // Hot Rod
            "5751435d24597720a27126d1", // Max Energy
            "575062b524597720a31c09a1", // Ice Green tea
            "60098b1705871270cd5352a1" // Emergency Water Ration
        };

        /// <summary>Meat and fish straight from the can.</summary>
        private static readonly System.Collections.Generic.HashSet<string> ColdMeals = new System.Collections.Generic.HashSet<string>
        {
            "5673de654bdc2d180f8b456d", // Pacific saury
            "57347d9c245977448b40fa85", // Herring
            "57347d5f245977448b40fa81", // Humpback salmon
            "5bc9c29cd4351e003562b8a3", // Sprats
            "57347da92459774491567cf5", // Beef stew, large
            "57347d7224597744596b4e72", // Beef stew, small
            "6a3532423ec9d7082a05d430", // GigaBeef
            "69774bb0a247161ff1068335" // Duck pate
        };

        // Share of the breath a face cover takes: gas masks all, half masks less, a piece of cloth next to nothing.
        private const string OpsCoreRespirator = "689b404db49f27df1c0873f6";
        private const string Respirator = "59e7715586f7742ee5789605";
        private const float HalfMaskShare = 0.6f;

        // Helmets with a respirator built in, and the masks made to train your lungs.
        private static readonly System.Collections.Generic.HashSet<string> OtherBreathers = new System.Collections.Generic.HashSet<string>
        {
            "5b4329f05acfc47a86086aa1",
            "68a9a92b838d65bcb3050176",
            "68a9a85c3e1ee5a70504c12e",
            "6a670ae11ab6ac490a0b9a99", // Ronin
            "68bee0ee79c8186398098e6b",
            "68bee0fac89ccaee060c81d4",
            "68bee1066b0736bebc012adb",
            "68bee20bede5c8489f08e1b1",
            "68bee21213febe37b20e7e11" // Work Peak training masks
        };

        private const float ClothShare = 0.15f;
        private const float MaskOxygenAtRest = 3f;
        private const float MaskOxygenTired = 13f;

        // A mask makes ribs or thick blood worse, but does not kill you by itself.
        private const float LeastOxygenByMask = 70f;

        /// <summary>A raid never starts more tired than this.</summary>
        private const float LeastStartEnergy = 10f;

        private static readonly EBodyPart[] Extremities = { EBodyPart.LeftArm, EBodyPart.RightArm, EBodyPart.LeftLeg, EBodyPart.RightLeg };

        /// <summary>Moving slower than this (metres per second) counts as resting.</summary>
        private const float RestSpeed = 0.15f;

        /// <summary>C:U: 7.2 a minute times 0.7, while an antiseptic works.</summary>
        private const float DisinfectPerSecond = 0.084f;

        /// <summary>Antibiotics work from the inside, more than twice as fast as a balm.</summary>
        private const float AntibioticPerSecond = 0.2f;

        /// <summary>C:U's Hollow: mood and trauma go to nothing this fast.</summary>
        private const float HollowPerSecond = 5f;

        private const float MostExtraFood = 25f;
        private const float MostExtraWater = 150f;

        /// <summary>The game's own drain, 3.8 energy and 3.2 hydration a minute, in points per second.</summary>
        internal const float EnergyDrainPerSecond = 3.8f / 60f;

        internal const float HydrationDrainPerSecond = 3.2f / 60f;

        /// <summary>C:U's BaseHungerRate: one point of hunger every 23 seconds.</summary>
        private const float CuSecondsPerHunger = 23f;

        // The game's own bars are the truth. Only what goes past full is kept here.
        private ActiveHealthController _health;
        private float _energy = 100f;
        private float _hydration = 100f;
        private float _extraFood;
        private float _extraWater;
        private float _quietFood;
        private float _quietWater;
        private bool _barsFailed;

        // Last tick's native values, used to notice eating and drinking without the food hook. Negative = not read yet.
        private float _lastEnergy = -1f;
        private Vector3 _lastPosition;
        private bool _hasLastPosition;
        private bool _hasWounds;
        private float _stillTime;

        internal float Temperature;

        /// <summary>Lasting mood, -100 to 100. <see cref="Mood"/> is what you feel right now.</summary>
        internal float Happiness;

        /// <summary>C:U's total happiness, -100 to 100: lasting mood minus everything that is wrong with you.</summary>
        internal float Mood;

        /// <summary>0 is normal. Kept between raids.</summary>
        internal float Weight;

        internal float Adrenaline => _pain.Adrenaline;

        // Food and drink since the last tick, uncut. Negative when something makes you thirsty.
        private float _eaten;

        // Energy the body itself used since the last tick, in Tarkov's points.
        private float _used;

        // Energy and hydration from anything that is not food: stims, buffs, other mods.
        private float _restoredEnergy;

        internal float Trauma;

        /// <summary>Tarkov's energy in percent, plus what you ate past full. 0 to 125.</summary>
        internal float Hunger => _energy + _extraFood;

        /// <summary>Tarkov's hydration in percent, plus what you drank past full. 0 to 250.</summary>
        internal float Thirst => _hydration + _extraWater;

        /// <summary>
        /// Hunger and thirst as the number on Tarkov's screens, for the moodles. The maximum can be above 100: at 110,
        /// 80 percent is 88 points, which looks almost full. With a maximum below 100 it stays the percentage.
        /// </summary>
        internal float ShownHunger => Hunger * (_health == null ? 1f : Mathf.Max(1f, _health.Energy.Maximum * 0.01f));

        internal float ShownThirst => Thirst * (_health == null ? 1f : Mathf.Max(1f, _health.Hydration.Maximum * 0.01f));

        /// <summary>What you ate past full, in Tarkov's own points.</summary>
        internal float ExtraEnergy => _health == null ? 0f : _extraFood * _health.Energy.Maximum * 0.01f;

        /// <summary>What you drank past full, in Tarkov's own points.</summary>
        internal float ExtraHydration => _health == null ? 0f : _extraWater * _health.Hydration.Maximum * 0.01f;

        /// <summary>C:U's energy: 100 = rested, 0 = you drop. Only <see cref="CuConsciousness"/> changes it.</summary>
        internal float Fatigue;

        internal float Wetness;
        internal float Infection;
        internal float Exertion;

        /// <summary>What is left of the leg stamina bar right now, 0 to 1.</summary>
        internal float Stamina = 1f;

        internal float HearingDamage;

        /// <summary>Sickness from what you have seen or overeaten.</summary>
        internal float Nausea;

        /// <summary>Drives the sickness chain and its screen effect. A wounded stomach adds a little.</summary>
        internal float Sickness => Mathf.Clamp(Nausea + Mathf.Max(0f, StomachDamage * 0.3f - 10f), 0f, 100f);

        /// <summary>
        /// 0 to 1, one at C:U's lowest mood. The screen effects, energy loss and waking all read mood from here.
        /// </summary>
        internal float Misery => Mathf.Clamp01(-Mood / 100f);

        /// <summary>1 = every body hits hard. Shrinks with each body, as in C:U.</summary>
        internal float Sensitivity = 1f;

        private readonly CuPain _pain = new CuPain();

        // Derived from the health controller each tick.
        internal float Pain;
        internal int BleedingTier;
        internal bool HeavyBleeding;
        internal float StomachDamage;
        internal float ChestDamage;
        internal float HeadDamage;
        internal bool Amputated;
        internal bool FracturedBone;
        internal bool Concussed;
        internal bool Hemothorax;
        internal bool LungFailure;

        /// <summary>Blood, pressure, oxygen, heart and brain. Ticked every frame by <see cref="CuVitalsSystem"/>.</summary>
        internal readonly CuBlood Blood = new CuBlood();

        internal readonly CuDrugs Drugs = new CuDrugs();

        internal readonly CuExposure Exposure = new CuExposure();

        internal readonly CuClimate Climate = new CuClimate();

        // Degrees that cold or hot air has added to the body so far.
        private float _airShift;
        private bool _heatstroke;

        // 0 to 1 times the setting, how much the face cover is in the way of breathing.
        private float _maskLoad;

        // Degrees that drinks still take off.
        private float _drinkCooling;

        /// <summary>Degrees the body is warmer from running, a racing heart and adrenaline.</summary>
        internal float EffortHeat;

        internal readonly CuClots Clots = new CuClots();

        internal readonly CuVomit Vomit = new CuVomit();

        internal readonly CuComfort Comfort = new CuComfort();

        internal readonly CuAlcohol Alcohol = new CuAlcohol();

        /// <summary>Cigarettes and cigars of the Smoker mod.</summary>
        internal readonly CuSmoking Smoking = new CuSmoking();

        /// <summary>Rapid neuron regeneration sickness, and the eyes it may cost.</summary>
        internal readonly CuRegrowth Regrowth = new CuRegrowth();

        /// <summary>Broken ribs and spine.</summary>
        internal readonly CuSkeleton Bones = new CuSkeleton();

        internal readonly CuArteries Arteries = new CuArteries();

        internal readonly CuSplints Splints = new CuSplints();

        internal readonly CuHeadTrauma Skull = new CuHeadTrauma();

        /// <summary>0 to 100, as in C:U. Fades by itself, very slowly.</summary>
        internal float InternalBleeding;

        // C:U's hemothorax: internal bleeding above 5 runs into the lungs, without it they slowly clear.
        // It shows from 40 on, C:U calls it critical from 70 on. Coughing it all up is ours.
        private const float LungsFillAbove = 5f;
        private const float LungsFillShare = 0.0088f;
        private const float LungsClearPerSecond = 0.036f;
        private const float HemothoraxFrom = 40f;
        private const float HemothoraxUntil = 25f;
        private const float ThrownUpBlood = 35f;
        internal const float LungsOverflow = 70f;

        /// <summary>Blood in the lungs, 0 to 100.</summary>
        internal float LungBlood { get; private set; }

        /// <summary>Taken off the breathing rate by blood in the lungs.</summary>
        internal float LungBreathLoss => LungBlood * 0.5f;

        /// <summary>The most oxygen you can hold with blood in the lungs.</summary>
        internal float LungMostOxygen => 100f - LungBlood * 0.3f;

        internal void ThrowUpLungBlood()
        {
            LungBlood = Mathf.Max(0f, LungBlood - ThrownUpBlood);
        }

        /// <summary>A last stand or a teammate brings you back: half of it stays, as in C:U.</summary>
        internal void EaseLungs()
        {
            LungBlood *= 0.5f;
        }

        private void UpdateLungs(float deltaTime)
        {
            float change = InternalBleeding > LungsFillAbove ? Mathf.Min(InternalBleeding, MostInternalLoss) * LungsFillShare : -LungsClearPerSecond;
            LungBlood = Mathf.Clamp(LungBlood + change * deltaTime, 0f, 100f);
            Hemothorax = LungBlood > (Hemothorax ? HemothoraxUntil : HemothoraxFrom);
        }

        /// <summary>C:U: more internal bleeding than this lasts longer, but is not faster.</summary>
        private const float MostInternalLoss = 25f;

        /// <summary>Share of the stamina bar to take away, and degrees to cool down. The owner applies both.</summary>
        internal float WantedStaminaLoss;

        internal float WantedCooling;

        internal float WantedWarming;

        internal float WantedStaminaGain;

        internal readonly CuFreshWounds FreshWounds = new CuFreshWounds(Limbs);

        /// <summary>Seconds a balm still fights the infection.</summary>
        internal float Disinfected;

        /// <summary>Seconds that antibiotics still work.</summary>
        internal float Antibiotic;

        /// <summary>Nothing moves you any more.</summary>
        internal bool Hollow;

        /// <summary>From blows that armour stopped: pain that stays in the head and chest, and breath knocked out of you.</summary>
        internal float HeadAche;

        internal float ChestAche;
        internal float BlowBreathLoss;

        /// <summary>Body temperature is Tarkov's own, shared with other mods.</summary>
        internal bool NativeTemperature => _nativeTemperature;

        internal void CoolByDrink(string template, float degrees)
        {
            degrees *= Cans.Contains(template) ? CannedShare : 1f;
            if (_nativeTemperature)
            {
                // Tarkov's own temperature belongs to another mod, which brings it back by itself.
                WantedCooling += degrees;
                return;
            }

            _drinkCooling = Mathf.Min(Mathf.Max(MostDrinkCooling, _drinkCooling), _drinkCooling + degrees);
        }

        internal void EatCold(string template, float sickness)
        {
            if (sickness > 0f && ColdMeals.Contains(template))
            {
                Nausea = Mathf.Clamp(Nausea + sickness, 0f, 100f);
            }
        }

        /// <summary>The most oxygen you can hold with what covers your face.</summary>
        /// <param name="most">Without it.</param>
        /// <param name="tired">0 to 1, one with no stamina left.</param>
        internal float MostOxygenMasked(float most, float tired)
        {
            float loss = _maskLoad * (MaskOxygenAtRest + MaskOxygenTired * tired);
            return most - Mathf.Clamp(loss, 0f, Mathf.Max(0f, most - LeastOxygenByMask));
        }

        private float MaskShare(Player player)
        {
            string helmet = player.Equipment?.GetSlot(EquipmentSlot.Headwear)?.ContainedItem?.StringTemplateId;
            float share = helmet != null && OtherBreathers.Contains(helmet) ? HalfMaskShare : 0f;
            string face = player.Equipment?.GetSlot(EquipmentSlot.FaceCover)?.ContainedItem?.StringTemplateId;
            if (face == null)
            {
                return share;
            }

            return Mathf.Max(share,
                CuEyeDebris.IsGasMask(face) ? 1f : face == OpsCoreRespirator || face == Respirator || OtherBreathers.Contains(face) ? HalfMaskShare : ClothShare);
        }

        internal void AddAdrenaline(float amount)
        {
            _pain.AddAdrenaline(amount);
        }

        /// <summary>
        /// C:U's FOCUSED, which comes with its last fights: adrenaline stays up, stamina keeps coming back, and nobody
        /// gets too tired to go on. The price is a racing heart, and the pain that returns once the adrenaline fades.
        /// </summary>
        internal void Focus(float deltaTime)
        {
            _pain.HoldAdrenaline(FocusAdrenaline);
            Fatigue = Mathf.Max(Fatigue, FocusEnergy);
            WantedStaminaGain += FocusStaminaPerSecond * deltaTime;
        }

        internal void EasePain(float amount)
        {
            _pain.Ease(amount);
        }

        internal void HurtPart(EBodyPart part, float amount, float limit)
        {
            _pain.Hurt(part, amount, limit);
        }

        internal void HurtChest(float amount, float limit)
        {
            _pain.Hurt(EBodyPart.Chest, amount, limit);
        }

        internal void ReturnPain(float share, float limit)
        {
            _pain.Return(share, limit);
        }

        /// <summary>C:U's antiseptic: a little at once, then the infection shrinks for a while instead of growing.</summary>
        internal void Disinfect(float amount, float seconds)
        {
            Infection = Mathf.Max(0f, Infection - amount);
            Disinfected = Mathf.Max(Disinfected, seconds);
        }

        internal void TakeAntibiotic(float amount, float seconds)
        {
            Infection = Mathf.Max(0f, Infection - amount);
            Antibiotic = Mathf.Max(Antibiotic, seconds);
        }

        internal void HurtInside(float amount)
        {
            InternalBleeding = Mathf.Clamp(InternalBleeding + amount, 0f, 100f);
        }

        // The first two are C:U's. There the stamina is full again at once.
        private const float FocusAdrenaline = 60f;
        private const float FocusEnergy = 15f;
        private const float FocusStaminaPerSecond = 0.2f;

        /// <summary>True while a last stand keeps the adrenaline rising.</summary>
        internal bool AdrenalineRising;

        // True while this mod itself changes the game's energy and hydration.
        private bool _ownChange;

        private bool _nativeTemperature;

        /// <summary>C:U's isDying: left alone, this will kill you. C:U counts any loss above 0.134, which internal
        /// bleeding or two light bleeds reach too. Here only a heavy or arterial bleed counts, until blood runs low.</summary>
        internal bool Dying => (HeavyBleeding && BleedSpeed > 0.02f) || (BleedSpeed > 0.02f && Blood.Volume < 40f) || LungFailure || Clots.Embolism || Hunger < 10f || Thirst < 10f
                               || (Thirst > 175f && Blood.Brain < 50f) || Infection > 95f || Temperature > 41f || Temperature < 29f || Blood.Pressure < 80f || Blood.Oxygen < 65f
                               || (Blood.Fibrillation > 1f && Blood.Rising);

        /// <summary>C:U's isCriticallyDying: moments left.</summary>
        internal bool CriticallyDying => (BleedSpeed > 0.02f && Blood.Volume < 30f) || Blood.Pressure < 70f || Blood.Oxygen < 50f || Blood.Fibrillation > 60f || Infection > 98f
                                         || Temperature > 41.5f || Temperature < 27f;

        internal void Reset(CuConfig config)
        {
            Temperature = config.StartTemperature.Value;
            Happiness = config.StartMood.Value;
            Mood = Happiness;
            Weight = config.Weight.Value;
            _eaten = 0f;
            _used = 0f;
            _restoredEnergy = 0f;
            Trauma = 0f;
            _health = null;
            _energy = 100f;
            _hydration = 100f;
            _extraFood = 0f;
            _extraWater = 0f;
            _quietFood = 0f;
            _quietWater = 0f;
            Fatigue = Mathf.Max(LeastStartEnergy, config.Energy.Value);
            Wetness = config.StartWetness.Value;
            Infection = config.StartInfection.Value;
            Exertion = 0f;
            Stamina = 1f;
            HearingDamage = 0f;
            Nausea = 0f;
            Sensitivity = 1f;
            _pain.Reset();
            Pain = 0f;
            BleedingTier = 0;
            HeavyBleeding = false;
            StomachDamage = 0f;
            ChestDamage = 0f;
            HeadDamage = 0f;
            Amputated = false;
            FracturedBone = false;
            Concussed = false;
            Hemothorax = false;
            LungFailure = false;
            Blood.Reset();
            Drugs.Reset();
            Exposure.Reset();
            Climate.Reset();
            _maskLoad = 0f;
            _drinkCooling = 0f;
            _airShift = 0f;
            _heatstroke = false;
            EffortHeat = 0f;
            Clots.Reset();
            Vomit.Reset();
            Comfort.Reset();
            Alcohol.Reset();
            Smoking.Reset();
            SmokerHook.Reset();
            Regrowth.Reset();
            Bones.Heal();
            Arteries.Reset();
            FreshWounds.Reset();
            Splints.Reset();
            Skull.Reset();
            InternalBleeding = 0f;
            LungBlood = 0f;
            WantedStaminaLoss = 0f;
            WantedCooling = 0f;
            WantedWarming = 0f;
            WantedStaminaGain = 0f;
            Disinfected = 0f;
            Antibiotic = 0f;
            Hollow = false;
            HeadAche = 0f;
            ChestAche = 0f;
            BlowBreathLoss = 0f;
            AdrenalineRising = false;
            _ownChange = false;
            _lastEnergy = -1f;
            _hasLastPosition = false;
            _hasWounds = false;
            _stillTime = 0f;
        }

        internal void Update(Player player, ActiveHealthController health, float deltaTime, CuConfig config, bool useNativeTemperature)
        {
            _nativeTemperature = useNativeTemperature;
            UpdateSurvival(health, deltaTime, config);
            UpdateStillness(player, deltaTime);
            UpdateWetness(player, deltaTime, config);
            UpdateExertion(player, deltaTime, config);
            _maskLoad = MaskShare(player) * config.MaskBreathing.Value;

            if (useNativeTemperature)
            {
                UpdateSharedTemperature(player, health, deltaTime, config);
            }
            else
            {
                UpdateSimulatedTemperature(player, deltaTime, config);
            }

            UpdateMind(player, deltaTime, config);
            UpdateWounds(health, deltaTime, config);
        }

        /// <summary>Call every frame before anything reads or changes hunger and thirst.</summary>
        internal void ReadBars(ActiveHealthController health)
        {
            _health = health;
            RefreshBars();

            // What you had past full is used up first, however the bar went down.
            if (_extraFood > 0f && _energy < 100f)
            {
                float moved = Mathf.Min(_extraFood, 100f - _energy);
                _extraFood -= moved;
                WriteBar(true, moved);
            }

            if (_extraWater > 0f && _hydration < 100f)
            {
                float moved = Mathf.Min(_extraWater, 100f - _hydration);
                _extraWater -= moved;
                WriteBar(false, moved);
            }
        }

        private void RefreshBars()
        {
            ValueStruct energy = _health.Energy;
            ValueStruct hydration = _health.Hydration;
            _energy = Percent(energy);
            _hydration = Percent(hydration);
        }

        private static float Percent(ValueStruct value)
        {
            return value.Maximum > 0f ? Mathf.Clamp01(value.Current / value.Maximum) * 100f : 100f;
        }

        /// <summary>Changes hunger by changing Tarkov's energy. A loss never goes below the floor.</summary>
        internal void ChangeHunger(float amount, float floor = 0f)
        {
            ChangeBar(true, amount, floor, ref _extraFood, MostExtraFood);
        }

        /// <summary>Changes thirst by changing Tarkov's hydration. A loss never goes below the floor.</summary>
        internal void ChangeThirst(float amount, float floor = 0f)
        {
            ChangeBar(false, amount, floor, ref _extraWater, MostExtraWater);
        }

        private void ChangeBar(bool food, float amount, float floor, ref float extra, float mostExtra)
        {
            float bar = food ? _energy : _hydration;
            if (amount > 0f)
            {
                float fits = Mathf.Min(amount, 100f - bar);
                extra = Mathf.Min(mostExtra, extra + amount - fits);
                WriteBar(food, fits);
                return;
            }

            float loss = -amount;
            float fromExtra = Mathf.Min(extra, loss);
            extra -= fromExtra;
            WriteBar(food, -Mathf.Min(loss - fromExtra, Mathf.Max(0f, bar - floor)));
        }

        private void WriteBar(bool food, float percent)
        {
            if (_health == null || percent == 0f)
            {
                return;
            }

            _ownChange = true;
            try
            {
                ValueStruct before = food ? _health.Energy : _health.Hydration;
                float points = percent * before.Maximum * 0.01f;
                if (food)
                {
                    _health.ChangeEnergy(points);
                    if (_lastEnergy >= 0f)
                    {
                        _lastEnergy += _health.Energy.Current - before.Current;
                    }
                }
                else
                {
                    _health.ChangeHydration(points);
                }

                RefreshBars();
            }
            catch (System.Exception exception)
            {
                if (!_barsFailed)
                {
                    _barsFailed = true;
                    CasualtiesUnescapedPlugin.LogSource?.LogError($"Casualties Unescaped: changing energy or hydration failed: {exception}");
                }
            }
            finally
            {
                _ownChange = false;
            }
        }

        /// <summary>Tarkov's own drain comes once a minute in one step. That must not sound like losing a meal.</summary>
        internal void OnDrained(float points, bool energy)
        {
            if (_ownChange || _health == null)
            {
                return;
            }

            float maximum = energy ? _health.Energy.Maximum : _health.Hydration.Maximum;
            float current = energy ? _health.Energy.Current : _health.Hydration.Current;
            float loss = maximum > 0f ? Mathf.Min(points, current) / maximum * 100f : 0f;
            if (energy)
            {
                _quietFood += loss;
                _used += Mathf.Max(0f, Mathf.Min(points, current));
            }
            else
            {
                _quietWater += loss;
            }
        }

        /// <summary>Hunger and thirst lost since the last call that should make no sound.</summary>
        internal void TakeQuietLoss(out float food, out float water)
        {
            food = _quietFood;
            water = _quietWater;
            _quietFood = 0f;
            _quietWater = 0f;
        }

        /// <summary>
        /// What Tarkov could not fit into its bars when a meal ended. As in C:U you can go past full, but food
        /// beyond 125 makes you sick, and too much water is dangerous.
        /// </summary>
        internal void Overeat(float energy, float hydration)
        {
            if (_health == null)
            {
                return;
            }

            if (energy > 0.01f && _energy >= BarFull)
            {
                float food = energy * 100f / Mathf.Max(1f, _health.Energy.Maximum);
                float excess = Mathf.Max(0f, Hunger + food - 100f - MostExtraFood);
                ChangeHunger(food);
                Nausea = Mathf.Clamp(Nausea + excess * 1.2f, 0f, 100f);
                Happiness = Mathf.Clamp(Happiness - excess * 0.1f, -100f, 100f);
            }

            if (hydration > 0.01f && _hydration >= BarFull)
            {
                ChangeThirst(hydration * 100f / Mathf.Max(1f, _health.Hydration.Maximum));
            }
        }

        // A little below 100: something may drain the bar while you are still eating.
        private const float BarFull = 98f;

        /// <summary>A last stand gives back half of what is missing.</summary>
        internal void RefillHalf()
        {
            ChangeHunger((100f - Hunger) * 0.5f);
            ChangeThirst((100f - Thirst) * 0.5f);
        }

        /// <summary>
        /// What a meal does besides filling Tarkov's bars. The amounts come uncut from the food hook, or from any
        /// rise in the bars while that hook is not working.
        /// </summary>
        private void UpdateSurvival(IHealthController health, float deltaTime, CuConfig config)
        {
            // Always read, so the last value stays current.
            float energyGain = Gain(health.Energy.Current, ref _lastEnergy);
            if (!FoodHook.Working)
            {
                // The game's bars rise from stims too, and those are already in the restored part.
                _eaten = Mathf.Max(0f, energyGain - _restoredEnergy);
            }

            float food = _eaten;
            _eaten = 0f;
            _restoredEnergy = 0f;

            if (food > 0f)
            {
                Happiness = Mathf.Clamp(Happiness + food * 0.1f, -100f, 100f);
                GainWeight(food * config.WeightPerFood.Value);
            }

            // C:U: too much water leaves the body faster than normal.
            if (_extraWater > 0f)
            {
                float faster = Thirst > 175f ? 1.5f : 1f;
                _extraWater = Mathf.Max(0f, _extraWater - HydrationDrainPerSecond * faster * deltaTime);
            }

            // Weight follows the energy used, not the clock: a broken stomach uses up food five times as fast, and by
            // the clock two meals that were long gone again still made you fatter. With nothing left to use, or
            // nothing to read it from, the normal drain counts.
            float used = _used;
            _used = 0f;
            if (Hunger <= 0f || !FoodHook.Working)
            {
                used = EnergyDrainPerSecond * config.NativeDrain.Value * deltaTime;
            }

            // C:U's burn per second, over the hunger that C:U uses per second.
            float burn = ((1f - Hunger * 0.01f) * 0.015f + 0.003f) * CuSecondsPerHunger;
            LoseWeight(burn * config.WeightBurn.Value * used);
        }

        // Counting every meal in full made people fat who only ate back what they had used: a meal weighed more than
        // the energy in it burned, unless you stayed nearly starved. Now a meal that fits is simply used up.
        private const float OverfullFrom = 95f;
        private const float HungryBelow = 50f;
        private const float StarvedAt = 20f;
        private const float ExtraWeightBurn = 2f;

        /// <summary>Only what goes past full makes you fat. What fits helps when you are underweight, up to normal.</summary>
        private void GainWeight(float amount)
        {
            float past = amount * Mathf.InverseLerp(OverfullFrom, 100f, Hunger);
            if (Weight < 0f)
            {
                Weight = Mathf.Min(0f, Weight + amount - past);
            }

            Weight = Mathf.Min(100f, Weight + past);
        }

        /// <summary>Extra weight goes with any energy you use, down to normal. Below that only hunger makes you thin.</summary>
        private void LoseWeight(float amount)
        {
            if (Weight > 0f)
            {
                Weight = Mathf.Max(0f, Weight - amount * ExtraWeightBurn);
                return;
            }

            Weight = Mathf.Max(-80f, Weight - amount * Mathf.InverseLerp(HungryBelow, StarvedAt, Hunger));
        }

        /// <summary>Energy the body used outside Tarkov's own hunger, such as the extra while asleep.</summary>
        internal void Spend(float percent)
        {
            _used += Mathf.Max(0f, percent) * (_health == null ? 1f : _health.Energy.Maximum * 0.01f);
        }

        /// <summary>Energy from food. May be negative: a cancelled item given back.</summary>
        internal void Nourish(float energy)
        {
            _eaten += energy;
        }

        /// <summary>Energy that is not food: it fills Tarkov's bar, but adds no weight or mood.</summary>
        internal void Restore(float energy)
        {
            if (!_ownChange)
            {
                _restoredEnergy += energy;
            }
        }

        /// <summary>C:U's TryLastStand, everything that is neither blood nor a body part.</summary>
        internal void ReviveLastStand(ActiveHealthController health)
        {
            Weight = Mathf.Lerp(Weight, 0f, 0.15f);
            Nausea *= 0.7f;
            Infection *= 0.05f;
            FreshWounds.Clean();
            InternalBleeding *= 0.05f;
            EaseLungs();
            Drugs.Ease();
            Clots.Reset();
            Bones.Heal();
            Skull.Reset();
            Vomit.Stop();
            Comfort.End();
            Alcohol.Ease();
            Smoking.Ease();
            Happiness = 10f;
            Mood = 10f;
            Fatigue = 100f;
            Exertion = 0f;
            Stamina = 1f;
            Pain = 0f;
            _pain.Reset();
            if (_nativeTemperature)
            {
                health.ChangeTemperature(37f - health.Temperature.Current);
            }

            Temperature = 37f;
            EffortHeat = 0f;
            _airShift = 0f;
            _heatstroke = false;
        }

        /// <summary>How much a native value went up since the last tick. Falling values count as zero.</summary>
        private static float Gain(float current, ref float last)
        {
            float gain = last < 0f ? 0f : Mathf.Max(0f, current - last);
            last = current;
            return gain;
        }

        /// <summary>Notices whether you are moving, for the pain of walking on a broken leg.</summary>
        private void UpdateStillness(Player player, float deltaTime)
        {
            Vector3 position = player.Position;
            bool still = _hasLastPosition && Vector3.Distance(position, _lastPosition) <= RestSpeed * deltaTime;
            _lastPosition = position;
            _hasLastPosition = true;
            _stillTime = still ? _stillTime + deltaTime : 0f;
        }

        private void UpdateWetness(Player player, float deltaTime, CuConfig config)
        {
            Exposure.Look(player);

            // As in C:U all of these only raise it up to their own limit, and drying never stops.
            // Sweat alone makes you wet, never soaked.
            if (!_heatstroke && Thirst > DryThirst)
            {
                Wet(Mathf.Min((Temperature - SweatFrom) * SweatPerDegree, config.SweatLimit.Value), config.SweatPerSecond.Value * deltaTime);
            }

            // C:U: up to the strength of the rain. There always one a second, here heavy rain is also faster.
            float rain = Exposure.Rain;
            Wet(rain * 100f, config.RainPerSecond.Value * (0.4f + 0.6f * rain) * deltaTime);

            float water = Exposure.Water;
            Wet(water * 100f, WaterPerSecond * water * deltaTime);

            float drying = config.WetnessDryPerSecond.Value * (Wetness > SoakedAbove ? SoakedDrying : 1f);
            Wetness = Mathf.Clamp(Wetness - drying * deltaTime, 0f, 100f);
        }

        private void Wet(float limit, float amount)
        {
            if (Wetness < limit)
            {
                Wetness = Mathf.Min(limit, Wetness + amount);
            }
        }

        /// <summary>
        /// C:U's balance: running adds 0.04 degrees a second, the air and wet skin take it away again. The hotter,
        /// the more sweat, so running alone levels off near 39. Returns degrees gained per second.
        /// <paramref name="cold"/> and <paramref name="hot"/> are how many degrees too cold or hot the air feels.
        /// </summary>
        private float UpdateEffortHeat(Player player, float insulation, float cold, float hot, float deltaTime, CuConfig config)
        {
            float excitement = Mathf.Max(Mathf.Clamp01(Adrenaline * 0.01f), Mathf.InverseLerp(FastHeart, RacingHeart, Blood.HeartRate));
            float gain = (player.IsSprintEnabled ? config.SprintHeatPerSecond.Value : 0f) + excitement * config.AdrenalineHeatPerSecond.Value;
            gain = Mathf.Min(gain, Mathf.Max(MostHeatPerSecond, config.SprintHeatPerSecond.Value));

            // Effort alone must not cook you. Effort in the heat can.
            float hottest = HottestByEffort + hot * EffortRoomPerHotDegree;
            float room = Mathf.Clamp(hottest - (Temperature - EffortHeat), 0f, config.EffortHeatLimit.Value);
            if (EffortHeat < room)
            {
                EffortHeat = Mathf.Min(room, EffortHeat + gain * deltaTime);
            }

            float evaporation = Mathf.Max(LeastEvaporation, 1f - hot / NoEvaporationAt);
            float loss = EffortHeat * HeatLossShare / (1f + insulation) + Wetness * CoolingPerWetness * evaporation + cold * ColdLossPerDegree;
            EffortHeat = Mathf.Max(0f, EffortHeat - loss * deltaTime);
            return gain;
        }

        /// <summary>
        /// Exertion follows actual stamina: sprinting, jumping, vaulting and heavy
        /// gear drain the bar, and the chain fades as it refills. Low hand stamina
        /// (aiming, holding breath, melee) contributes too, but at a lower weight.
        /// </summary>
        private void UpdateExertion(Player player, float deltaTime, CuConfig config)
        {
            float stamina = 1f;
            float hands = 1f;
            if (player.Physical != null)
            {
                stamina = EffectsManager.GetStaminaFraction(player);
                hands = Mathf.Clamp01(player.Physical.HandsStamina.NormalValue);
            }

            Stamina = player.Physical == null || EffectsManager.GetMaxStamina(player) <= 0f ? 1f : stamina;

            float target = Mathf.Max(1f - stamina, (1f - hands) * 0.7f) * 100f;
            float rate = target > Exertion ? config.ExertionPerSecond.Value : config.ExertionRecoveryPerSecond.Value;
            Exertion = Mathf.MoveTowards(Exertion, target, rate * deltaTime);
        }

        /// <summary>
        /// Built-in model. The body holds its normal temperature while the air, as felt
        /// through your gear, stays in the comfort range. What falls outside that range builds up over many minutes.
        /// Being wet weakens insulation, makes the air feel colder and cools you a bit. Effort comes on top, at once.
        /// </summary>
        private void UpdateSimulatedTemperature(Player player, float deltaTime, CuConfig config)
        {
            Climate.Look(player, Exposure, config);
            float insulation = GearInsulation(player) * (1f - Mathf.Clamp01(Wetness / 150f));
            float gear = insulation * config.GearWarmthCelsius.Value;
            float felt = Climate.Feels + Weight * 0.05f - config.WetChillCelsius.Value * (Wetness / 100f);
            float cold = Mathf.Max(0f, config.ComfortLowCelsius.Value - (felt + gear));
            float hot = Mathf.Max(0f, felt + gear * GearShareInHeat - config.ComfortHighCelsius.Value);
            UpdateAirShift(cold, hot, deltaTime, config);

            _drinkCooling = Mathf.Max(0f, _drinkCooling - DrinkFadePerSecond * deltaTime);
            float target = config.StartTemperature.Value + _airShift - _drinkCooling - config.WetnessCoolingCelsius.Value * (Wetness / 100f);
            float gain = UpdateEffortHeat(player, insulation, cold, hot, deltaTime, config);
            target += EffortHeat;
            float stim = Drugs.Stims.BodyHeat;
            target += stim;
            float rate = config.TemperatureDriftPerSecond.Value + (stim != 0f ? StimDriftPerSecond : 0f) + (target > Temperature ? gain : 0f);
            Temperature = Mathf.MoveTowards(Temperature, target, rate * deltaTime);
        }

        /// <summary>The slow part: how far cold or heat has got into you.</summary>
        private void UpdateAirShift(float cold, float hot, float deltaTime, CuConfig config)
        {
            _heatstroke = Temperature >= HeatstrokeFrom || (_heatstroke && Temperature > HeatstrokeUntil);
            float limit = hot * config.HeatPerDegree.Value - cold * config.ColdPerDegree.Value;
            if (_heatstroke && hot > HeatstrokeAir)
            {
                limit += HeatstrokeHeat;
            }

            // Toward normal is quick. Away from it, the pace grows with how bad the air is, up to a limit.
            bool worse = limit * _airShift >= 0f && Mathf.Abs(limit) > Mathf.Abs(_airShift);
            float rate = AirRecoveryPerSecond;
            if (worse)
            {
                float minutes = limit < 0f ? config.ColdBuildupMinutes.Value : config.HeatBuildupMinutes.Value;
                float pace = Mathf.Lerp(AirBuildupLeast, 1f, Mathf.Max(cold, hot) / AirBuildupDegrees);
                rate = Mathf.Abs(limit) * pace / (minutes * 60f);
            }

            // Never through zero in one step: the other side is slow again.
            float goal = limit * _airShift < 0f ? 0f : limit;
            _airShift = Mathf.MoveTowards(_airShift, goal, rate * deltaTime);
        }

        /// <summary>
        /// Shared model: EFT's native body temperature is the source of truth, so
        /// Winter Outbreak (or any other mod) drives the cold chain. Sweat and
        /// evaporation are written back through ChangeTemperature so they see it.
        /// </summary>
        private void UpdateSharedTemperature(Player player, ActiveHealthController health, float deltaTime, CuConfig config)
        {
            Temperature = health.Temperature.Current;

            // What effort added goes away again, but never below a normal temperature.
            float before = EffortHeat;
            float insulation = GearInsulation(player) * (1f - Mathf.Clamp01(Wetness / 150f));
            UpdateEffortHeat(player, insulation, 0f, 0f, deltaTime, config);
            float change = EffortHeat - before;
            if (change < 0f)
            {
                change = -Mathf.Min(-change, Mathf.Max(0f, Temperature - CoolestAfterEffort));
            }

            if (Wetness > 0f)
            {
                change -= config.NativeEvaporationCoolingPerSecond.Value * (Wetness / 100f) * deltaTime;
            }

            if (!Mathf.Approximately(change, 0f))
            {
                health.ChangeTemperature(change);
            }
        }

        /// <summary>C:U's mood: slow wear on the lasting value, then what is wrong right now on top.</summary>
        private void UpdateMind(Player player, float deltaTime, CuConfig config)
        {
            float sickness = Sickness;
            float moodBefore = Mood;
            Comfort.Tick(deltaTime);
            float wear = Mathf.Clamp01(sickness * 0.01f) * 0.05f + Mathf.Clamp01(0.65f - Hunger * 0.01f) * 0.065f + Mathf.Clamp01(0.65f - Thirst * 0.01f) * 0.065f
                         + (Pain > 50f ? Pain * 0.001f : 0f) + (Happiness > -50f ? BleedSpeed * 0.12f : 0f) + (Temperature < 33.5f || Temperature > 40f ? 0.03f : 0f)
                         - (Hunger > 101f ? Hunger * 0.0001f : 0f);
            Happiness -= wear * config.MoodRate.Value * deltaTime;
            Happiness = Mathf.Clamp(Mathf.MoveTowards(Happiness, 0f, 0.01f * deltaTime), -100f, 100f);

            Nausea = Mathf.Max(0f, Nausea - config.NauseaRecoveryPerSecond.Value * deltaTime);
            Trauma = Pain > 50f
                ? Mathf.Min(100f, Trauma + Pain * 0.0034f * deltaTime)
                : Mathf.Max(0f, Trauma - config.TraumaRecoveryPerSecond.Value * Mathf.Max(Alcohol.TraumaFade, Smoking.TraumaFade) * deltaTime);

            Mood = Mathf.Clamp(
                Happiness - (Happiness < -50f ? BleedSpeed * 15f : 0f) - Pain * 0.1f - sickness * 0.1f - (1f - Mathf.Clamp01(Hunger * 0.01f + 0.6f)) * 18f
                - (1f - Mathf.Clamp01(Thirst * 0.01f + 0.6f)) * 18f - HearingDamage * 0.2f - Trauma * 0.525f - Wetness * 0.05f + Drugs.MoodOffset + Alcohol.MoodOffset + Smoking.MoodOffset
                - (100f - Mathf.Min(Blood.Volume, 100f)) * 0.2f, -100f, 100f);
            if (Hollow)
            {
                Comfort.End();
                float step = HollowPerSecond * deltaTime;
                Happiness = Mathf.MoveTowards(Happiness, 0f, step);
                Trauma = Mathf.MoveTowards(Trauma, 0f, step);
                Mood = Mathf.MoveTowards(moodBefore, 0f, step);
            }
        }

        /// <summary>C:U's totalBleedSpeed: blood lost per second.</summary>
        private float BleedSpeed => Blood.Loss;

        private void UpdateWounds(IHealthController health, float deltaTime, CuConfig config)
        {
            Arteries.Tick(health, this, config);
            BleedingTier = BleedingTierFor(health);
            InternalBleeding = Mathf.Max(0f, InternalBleeding - 0.045f * deltaTime);
            Splints.Tick(health, config.SplintMinutes.Value, deltaTime);
            bool broken = AnyBroken(health, Extremities);
            if (broken && !FracturedBone && _hasWounds)
            {
                HurtInside(10f);
            }

            _hasWounds = true;
            UpdateLungs(deltaTime);
            Blood.Loss = (BloodLossFor(health) + Mathf.Min(InternalBleeding, MostInternalLoss) * 0.0057f) * config.BloodLossSpeed.Value * Alcohol.BleedShare;
            // C:U: thirst hurts in the chest, water poisoning in the head.
            _pain.Hiding = Drugs.HidesPain;

            // Tarkov gives strong drinks its own painkiller. Both together would count twice.
            bool numbed = SmokerHook.HasRealPainkiller(health, out Smoking.OnlyRelief);
            _pain.Dulling = Drugs.Stims.Dulling * (numbed ? 1f : Alcohol.PainShare * Smoking.PainShare);
            _pain.Update(health, numbed, Infection, _stillTime <= 0f, Mathf.Max(HeadAche, Alcohol.HeadAche, Skull.HeadAche, Thirst > 175f ? 50f : 0f),
                Mathf.Max(ChestAche, Bones.ChestAche, Smoking.ChestAche, LungBlood * 0.25f, Thirst < 30f ? 25f : 0f), Bones.BackAche, deltaTime, AdrenalineRising, Splints, config);
            Pain = _pain.Felt;

            StomachDamage = DamagePercent(health, EBodyPart.Stomach);
            ChestDamage = DamagePercent(health, EBodyPart.Chest);
            HeadDamage = DamagePercent(health, EBodyPart.Head);
            Amputated = AnyDestroyed(health, Extremities);
            FracturedBone = broken;

            // CU's Concussed is "low head vitality"; lung failure follows the same idea.
            Concussed = HeadDamage >= 80f;
            LungFailure = ChestDamage >= 85f;

            HearingDamage = Mathf.Max(0f, HearingDamage - config.HearingRecoveryPerSecond.Value * deltaTime);

            int bleeds = CountBleedingLimbs(health);
            Disinfected = Mathf.Max(0f, Disinfected - deltaTime);
            Antibiotic = Mathf.Max(0f, Antibiotic - deltaTime);
            FreshWounds.Tick(health, Antibiotic > 0f || Disinfected > 0f, config.FreshWoundInfectionChance.Value);
            float sources = bleeds + FreshWounds.Infected * CuFreshWounds.InfectionShare;
            float infectionDelta = Antibiotic > 0f ? -AntibioticPerSecond :
                Disinfected > 0f ? -DisinfectPerSecond :
                sources > 0f ? config.InfectionPerBleedPerSecond.Value * sources : -config.InfectionRecoveryPerSecond.Value;
            Infection = Mathf.Clamp(Infection + infectionDelta * deltaTime, 0f, 100f);

            float poison = Infection >= SepticShockFrom ? SepticShockBrainPerSecond : Infection >= SevereSepsisFrom ? SevereSepsisBrainPerSecond : 0f;
            poison += Alcohol.IsPoisoned ? AlcoholBrainPerSecond : 0f;
            if (poison > 0f)
            {
                Blood.HurtBrain(poison * config.PoisonedBrain.Value * deltaTime);
            }

            if (Temperature >= HeatstrokeFrom)
            {
                float cooking = Mathf.Lerp(HeatBrainLeast, HeatBrainPerSecond, Mathf.InverseLerp(HeatstrokeFrom, HeatBrainFullFrom, Temperature));
                Blood.HurtBrain(cooking * config.HeatstrokeBrain.Value * deltaTime);
            }
        }

        /// <summary>Adds a noise impulse (gunshot, explosion) to the hearing and mind state.</summary>
        internal void AddNoise(float hearing, float trauma)
        {
            if (hearing > 0f)
            {
                HearingDamage = Mathf.Clamp(HearingDamage + hearing, 0f, 100f);
            }

            if (trauma > 0f)
            {
                Trauma = Mathf.Clamp(Trauma + trauma, 0f, 100f);
            }
        }

        /// <summary>A close kill sinks in: mood drops and the stomach turns, a little less each time.</summary>
        internal void FeelKill(CuConfig config)
        {
            Happiness = Mathf.Clamp(Happiness - config.BodyMoodLoss.Value * Sensitivity, -100f, 100f);
            Nausea = Mathf.Clamp(Nausea + config.BodyNausea.Value * Sensitivity, 0f, 100f);
            Sensitivity *= config.BodySensitivityMultiplier.Value;
        }

        /// <summary>Adds a hit to the mental state. Called by the plugin through <see cref="EffectsManager.OnHit"/>.</summary>
        internal void RegisterHit(float damage, CuConfig config)
        {
            if (damage <= 0f)
            {
                return;
            }

            Trauma = Mathf.Clamp(Trauma + damage * config.TraumaPerDamage.Value, 0f, 100f);
        }

        /// <summary>Blood lost per second through every open bleed. A treated one is gone from the list at once.</summary>
        private float BloodLossFor(IHealthController health)
        {
            HeavyBleeding = Arteries.Count > 0;
            float loss = Arteries.Count * (CuBlood.ArterialBleedPerSecond - CuBlood.HeavyBleedPerSecond);
            foreach (EBodyPart part in Limbs)
            {
                if (EffectsManager.HasEffect<IHeavyBleeding>(health, part))
                {
                    loss += CuBlood.HeavyBleedPerSecond;
                    HeavyBleeding = true;
                }

                if (EffectsManager.HasEffect<ILightBleeding>(health, part))
                {
                    loss += CuBlood.LightBleedPerSecond;
                }
            }

            return loss;
        }

        private static float DamagePercent(IHealthController health, EBodyPart part)
        {
            return Mathf.Clamp01(1f - health.GetBodyPartHealth(part).Normalized) * 100f;
        }

        private static bool AnyDestroyed(IHealthController health, EBodyPart[] parts)
        {
            foreach (EBodyPart part in parts)
            {
                if (health.IsBodyPartDestroyed(part))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool AnyBroken(IHealthController health, EBodyPart[] parts)
        {
            foreach (EBodyPart part in parts)
            {
                if (health.IsBodyPartBroken(part))
                {
                    return true;
                }
            }

            return false;
        }

        private static int CountBleedingLimbs(IHealthController health)
        {
            int count = 0;
            foreach (EBodyPart part in Limbs)
            {
                if (EffectsManager.IsBleeding(health, part))
                {
                    count++;
                }
            }

            return count;
        }

        /// <summary>A torn artery has a moodle of its own.</summary>
        private int BleedingTierFor(IHealthController health)
        {
            int score = 0;
            foreach (EBodyPart part in Limbs)
            {
                if (Arteries.Torn(part))
                {
                    continue;
                }

                if (EffectsManager.HasEffect<IHeavyBleeding>(health, part))
                {
                    // One heavy bleed already reads as "Heavy bleeding"; two are catastrophic.
                    score += 3;
                }
                else if (EffectsManager.IsBleeding(health, part))
                {
                    score++;
                }
            }

            return Mathf.Clamp(score, 0, 4);
        }

        /// <summary>0..1 insulation score. 1 = every counted slot is worn.</summary>
        private static float GearInsulation(Player player)
        {
            InventoryEquipment equipment = player.Equipment;
            if (equipment == null)
            {
                return 0f;
            }

            float score = 0f;
            score += Worn(equipment, EquipmentSlot.ArmorVest) ? 0.28f : 0f;
            score += Worn(equipment, EquipmentSlot.TacticalVest) ? 0.20f : 0f;
            score += Worn(equipment, EquipmentSlot.Headwear) ? 0.14f : 0f;
            score += Worn(equipment, EquipmentSlot.Backpack) ? 0.10f : 0f;
            score += Worn(equipment, EquipmentSlot.FaceCover) ? 0.10f : 0f;
            score += Worn(equipment, EquipmentSlot.Earpiece) ? 0.05f : 0f;
            score += Worn(equipment, EquipmentSlot.Eyewear) ? 0.03f : 0f;

            const float fullScore = 0.28f + 0.20f + 0.14f + 0.10f + 0.10f + 0.05f + 0.03f;
            return Mathf.Clamp01(score / fullScore);
        }

        internal static bool Worn(InventoryEquipment equipment, EquipmentSlot slot)
        {
            return equipment.GetSlot(slot)?.ContainedItem != null;
        }
    }
}
