using BepInEx.Configuration;
using CasualtiesUnescaped.Effects;
using UnityEngine;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// Where the body temperature used for the cold/heat chains comes from.
    /// </summary>
    internal enum CuTemperatureSource
    {
        /// <summary>Shared native temperature when Winter Outbreak is loaded, built-in model otherwise.</summary>
        Auto,
        Simulated,
        Native
    }

    /// <summary>
    /// All tunables live here. The effect catalog owns the per-moodle rates;
    /// this file owns the survival model that decides which moodle is active.
    /// </summary>
    internal sealed class CuConfig
    {
        private const string GeneralSection = "General";
        private const string TemperatureSection = "Temperature";
        private const string SurvivalSection = "Survival";
        private const string MindSection = "Mind";
        private const string WoundsSection = "Wounds";
        private const string SensesSection = "Senses";
        private const string MusicSection = "Soundtrack";
        private const string SleepSection = "Sleep";
        private const string BloodSection = "Blood";
        private const string DyingSection = "Dying";
        private const string BrainSection = "Brain Damage";
        private const string VomitSection = "Vomit";
        private const string RegrowthSection = "Neuron Regeneration";
        private const string FallSection = "Falling";

        internal readonly ConfigEntry<bool> Enabled;
        internal readonly ConfigEntry<CuSeverityMode> SeverityAnimations;

        internal readonly ConfigEntry<float> StartTemperature;
        internal readonly ConfigEntry<float> SummerTemperature;
        internal readonly ConfigEntry<float> AutumnTemperature;
        internal readonly ConfigEntry<float> LateAutumnTemperature;
        internal readonly ConfigEntry<float> WinterTemperature;
        internal readonly ConfigEntry<float> EarlySpringTemperature;
        internal readonly ConfigEntry<float> SpringTemperature;
        internal readonly ConfigEntry<float> WeatherTemperature;
        internal readonly ConfigEntry<float> IndoorTemperature;
        internal readonly ConfigEntry<float> GearWarmthCelsius;
        internal readonly ConfigEntry<float> ComfortLowCelsius;
        internal readonly ConfigEntry<float> ComfortHighCelsius;
        internal readonly ConfigEntry<float> ColdPerDegree;
        internal readonly ConfigEntry<float> HeatPerDegree;
        internal readonly ConfigEntry<float> ColdBuildupMinutes;
        internal readonly ConfigEntry<float> HeatBuildupMinutes;
        internal readonly ConfigEntry<float> TemperatureDriftPerSecond;
        internal readonly ConfigEntry<string> TemperatureSource;
        internal readonly ConfigEntry<float> SweatPerSecond;
        internal readonly ConfigEntry<float> SweatLimit;
        internal readonly ConfigEntry<float> SprintHeatPerSecond;
        internal readonly ConfigEntry<float> AdrenalineHeatPerSecond;
        internal readonly ConfigEntry<float> EffortHeatLimit;
        internal readonly ConfigEntry<float> WetChillCelsius;
        internal readonly ConfigEntry<float> WetnessCoolingCelsius;
        internal readonly ConfigEntry<float> DrinkCooling;
        internal readonly ConfigEntry<float> NativeEvaporationCoolingPerSecond;

        internal readonly ConfigEntry<float> Energy;
        internal readonly ConfigEntry<float> StartWetness;
        internal readonly ConfigEntry<float> WetnessDryPerSecond;
        internal readonly ConfigEntry<float> RainPerSecond;
        internal readonly ConfigEntry<float> ExertionPerSecond;
        internal readonly ConfigEntry<float> ExertionRecoveryPerSecond;

        internal readonly ConfigEntry<float> TraumaPerDamage;
        internal readonly ConfigEntry<float> TraumaRecoveryPerSecond;

        internal readonly ConfigEntry<float> StartMood;
        internal readonly ConfigEntry<float> MoodRate;
        internal readonly ConfigEntry<bool> IconBackgrounds;
        internal readonly ConfigEntry<bool> Unchipped;
        internal readonly ConfigEntry<bool> MoodleHud;
        internal readonly ConfigEntry<float> MoodleHudScale;
        internal readonly ConfigEntry<CuMoodleStyle> MoodleHudStyle;
        internal readonly ConfigEntry<float> NativeDrain;
        internal readonly ConfigEntry<float> WeightPerFood;
        internal readonly ConfigEntry<float> WeightBurn;
        internal readonly ConfigEntry<bool> PlainFoodAndDrink;
        internal readonly ConfigEntry<float> Weight;
        internal readonly ConfigEntry<float> DespairMood;
        internal readonly ConfigEntry<float> HearingNoise;
        internal readonly ConfigEntry<float> CloseKillRange;
        internal readonly ConfigEntry<float> CloseKillDelay;
        internal readonly ConfigEntry<bool> AlmostHome;
        internal readonly ConfigEntry<float> MedkitPainkillers;
        internal readonly ConfigEntry<float> ComfortFood;
        internal readonly ConfigEntry<float> CannedFoodSickness;
        internal readonly ConfigEntry<float> MaskBreathing;
        internal readonly ConfigEntry<bool> Drunkenness;
        internal readonly ConfigEntry<bool> SmokerSupport;
        internal readonly ConfigEntry<float> LightheadedAfter;
        internal readonly ConfigEntry<float> PoisonedAfter;
        internal readonly ConfigEntry<float> BodyMoodLoss;
        internal readonly ConfigEntry<float> BodyNausea;
        internal readonly ConfigEntry<float> BodySensitivityMultiplier;
        internal readonly ConfigEntry<float> NauseaRecoveryPerSecond;

        internal readonly ConfigEntry<float> ScreenEffectStrength;
        internal readonly ConfigEntry<float> LowMoodStart;
        internal readonly ConfigEntry<float> LowMoodDelays;
        internal readonly ConfigEntry<float> LowMoodRefusals;

        internal readonly ConfigEntry<bool> ForcedSleep;
        internal readonly ConfigEntry<bool> LimpBody;
        internal readonly ConfigEntry<float> EnergyLossRate;
        internal readonly ConfigEntry<float> SleepEnergyPerSecond;
        internal readonly ConfigEntry<KeyCode> SleepKey;

        internal readonly ConfigEntry<float> BloodLossSpeed;
        internal readonly ConfigEntry<float> BleedingDamage;

        internal readonly ConfigEntry<bool> DyingEnabled;
        internal readonly ConfigEntry<float> LastStandTruce;
        internal readonly ConfigEntry<bool> UnconsciousProtection;
        internal readonly ConfigEntry<float> FocusedEnemies;
        internal readonly ConfigEntry<float> FocusedCooldown;
        internal readonly ConfigEntry<float> HeadshotSurvival;

        internal readonly ConfigEntry<bool> BrainFits;
        internal readonly ConfigEntry<float> BrainFitRate;
        internal readonly ConfigEntry<bool> BrainTrigger;
        internal readonly ConfigEntry<bool> BrainFumble;
        internal readonly ConfigEntry<bool> BrainPhantomShots;
        internal readonly ConfigEntry<float> BrainVision;
        internal readonly ConfigEntry<bool> ScrambleGameText;

        internal readonly ConfigEntry<bool> VomitDragView;
        internal readonly ConfigEntry<float> VomitPause;
        internal readonly ConfigEntry<bool> VisibleVomit;

        internal readonly ConfigEntry<bool> SurgeryMinigame;
        internal readonly ConfigEntry<bool> SplintMinigame;
        internal readonly ConfigEntry<float> SplintMinutes;
        internal readonly ConfigEntry<float> SurgeryHandShake;
        internal readonly ConfigEntry<float> SurgeryMouseSpeed;
        internal readonly ConfigEntry<bool> GlassEnabled;
        internal readonly ConfigEntry<float> GlassChance;
        internal readonly ConfigEntry<float> ArmorTrauma;
        internal readonly ConfigEntry<bool> WireEnabled;
        internal readonly ConfigEntry<float> WireChance;
        internal readonly ConfigEntry<float> EyeLossChance;
        internal readonly ConfigEntry<float> ArterialChance;
        internal readonly ConfigEntry<float> RibsChance;
        internal readonly ConfigEntry<float> SpineChance;
        internal readonly ConfigEntry<float> PoisonedBrain;
        internal readonly ConfigEntry<float> HeatstrokeBrain;
        internal readonly ConfigEntry<float> BrainBleedChance;
        internal readonly ConfigEntry<float> HollowChance;
        internal readonly ConfigEntry<float> HollowMinutes;
        internal readonly ConfigEntry<float> LensDirt;
        internal readonly ConfigEntry<float> EyeDebris;
        internal readonly ConfigEntry<float> LensDirtSeconds;
        internal readonly ConfigEntry<bool> HealthScreenValues;

        internal readonly ConfigEntry<bool> RegrowthEnabled;
        internal readonly ConfigEntry<bool> RegrowthFirstSound;
        internal readonly ConfigEntry<float> MindwipeVolume;
        internal readonly ConfigEntry<float> BlindRange;

        internal readonly ConfigEntry<bool> FallLimp;
        internal readonly ConfigEntry<float> FallSpeed;
        internal readonly ConfigEntry<float> FallDamage;

        internal readonly ConfigEntry<bool> MusicEnabled;
        internal readonly ConfigEntry<float> MusicVolume;

        internal readonly ConfigEntry<float> ConcussionSeconds;
        internal readonly ConfigEntry<float> StartInfection;
        internal readonly ConfigEntry<float> PainFadePerSecond;
        internal readonly ConfigEntry<float> InfectionPerBleedPerSecond;
        internal readonly ConfigEntry<float> FreshWoundInfectionChance;
        internal readonly ConfigEntry<float> InfectionRecoveryPerSecond;

        internal readonly ConfigEntry<float> HearingRecoveryPerSecond;
        internal readonly ConfigEntry<float> GunshotHearingDamage;
        internal readonly ConfigEntry<float> IndoorNoiseMultiplier;
        internal readonly ConfigEntry<float> GunshotHearingRadius;
        internal readonly ConfigEntry<float> ExplosionHearingDamage;
        internal readonly ConfigEntry<float> ExplosionHearingRadius;
        internal readonly ConfigEntry<float> ExplosionTrauma;
        internal readonly ConfigEntry<float> HeadsetProtection;

        internal CuConfig(ConfigFile config)
        {
            Enabled = config.Bind(GeneralSection, "Enabled", true, "Enables the Casualties Unescaped vitals layer. Registered effects are cleared when disabled.");

            SeverityAnimations = config.Bind(GeneralSection, "Severity Animations", CuSeverityMode.All,
                "EFTEffectManager's animations on Tarkov's own HUD icons, only while Own Moodle HUD is off. "
                + "All: yellow beam for worrying tiers and red beam for the worst ones. CriticalOnly: red only. "
                + "Our own row flashes like C:U and ignores this. Off also stops bad moodles from bringing up the body figure.");

            StartTemperature = BindFloat(config, TemperatureSection, "Start Temperature", 36.8f, "Body temperature in Celsius when a raid starts.", 20f, 45f);
            // Harsher since 1.1.2. New names, so that the milder saved values are not kept.
            SummerTemperature = BindFloat(config, TemperatureSection, "Summer Average", 28f,
                "Average outdoor temperature of a summer day in Celsius. Afternoons are up to 7 degrees warmer, nights colder. "
                + "Plain SPT 5.0 always has autumn, Seasons Restored brings the others back.", -40f, 60f);
            AutumnTemperature = BindFloat(config, TemperatureSection, "Autumn Temperature", 12f, "The same for autumn.", -40f, 60f);
            LateAutumnTemperature = BindFloat(config, TemperatureSection, "Late Autumn Average", 2f, "The same for late autumn.", -40f, 60f);
            WinterTemperature = BindFloat(config, TemperatureSection, "Winter Average", -17f, "The same for winter.", -40f, 60f);
            EarlySpringTemperature = BindFloat(config, TemperatureSection, "Early Spring Average", 2f, "The same for early spring.", -40f, 60f);
            SpringTemperature = BindFloat(config, TemperatureSection, "Spring Temperature", 14f, "The same for spring.", -40f, 60f);
            WeatherTemperature = BindFloat(config, TemperatureSection, "Weather Strength", 1f,
                "How much sun, clouds, rain, fog, wind and snowstorms change the temperature. 0: only season and hour count.", 0f, 3f);
            IndoorTemperature = BindFloat(config, TemperatureSection, "Indoor Temperature", 20f, "Room temperature in Celsius. A third of the cold or heat outside still gets in.",
                -40f, 60f);
            GearWarmthCelsius = BindFloat(config, TemperatureSection, "Gear Warmth Celsius", 12f,
                "How much warmer the air feels in full, dry gear. Half of it once the air is too hot.", 0f, 40f);
            ComfortLowCelsius = BindFloat(config, TemperatureSection, "Comfort Low Celsius", 10f, "Air that feels colder than this starts to cool your body.", -40f, 60f);
            ComfortHighCelsius = BindFloat(config, TemperatureSection, "Comfort High Celsius", 28f, "Air that feels warmer than this starts to heat your body.", -40f, 60f);
            ColdPerDegree = BindFloat(config, TemperatureSection, "Cold Per Degree", 0.3f, "Body temperature you lose in the end for each degree the air feels too cold.", 0f, 1f);
            HeatPerDegree = BindFloat(config, TemperatureSection, "Heat Per Degree", 0.4f, "Body temperature you gain in the end for each degree the air feels too hot.", 0f, 1f);
            ColdBuildupMinutes = BindFloat(config, TemperatureSection, "Minutes Until Cold", 28f,
                "Minutes until air that feels 18 degrees too cold has fully got to you. Milder cold is slower.", 1f, 240f);
            HeatBuildupMinutes = BindFloat(config, TemperatureSection, "Minutes Until Hot", 12f, "The same for heat.", 1f, 240f);
            TemperatureDriftPerSecond = BindFloat(config, TemperatureSection, "Drift Per Second", 0.02f,
                "How fast body temperature follows effort, wetness and drugs, in Celsius per second. Air has its own, slow buildup.", 0.001f, 1f);
            TemperatureSource = config.Bind(TemperatureSection, "Temperature Source", "Auto",
                new ConfigDescription(
                    "Auto shares EFT's native body temperature when Winter Outbreak is installed, and uses the built-in "
                    + "model otherwise. Native means other mods can warm/cool you and see your sweat.", new AcceptableValueList<string>("Auto", "Simulated", "Native")));
            SweatPerSecond = BindFloat(config, TemperatureSection, "Sweat Per Second", 1.2f, "Wetness gained per second by sweating, which starts at a body temperature of 37.5.",
                0f, 20f);
            SweatLimit = BindFloat(config, TemperatureSection, "Sweat Limit", 40f, "Sweat cannot make you wetter than this.", 0f, 100f);
            SprintHeatPerSecond = BindFloat(config, TemperatureSection, "Sprint Heat Per Second", 0.04f,
                "Body temperature added per second while sprinting. 0.04: as in C:U. Sweat and air take it away again.", 0f, 0.5f);
            AdrenalineHeatPerSecond = BindFloat(config, TemperatureSection, "Adrenaline Heat Per Second", 0.03f,
                "Body temperature added per second at full adrenaline or a heart rate of 200. The heart counts from 120 on. " + "Not in C:U. 0 turns it off.", 0f, 0.5f);
            EffortHeatLimit = BindFloat(config, TemperatureSection, "Effort Heat Limit", 3f,
                "Running, adrenaline and a racing heart together never warm you by more than this, and never past 39.9 C.", 0f, 5f);
            WetChillCelsius = BindFloat(config, TemperatureSection, "Wet Chill Celsius", 10f, "How much colder the air feels when fully soaked, in the built-in model.", 0f, 40f);
            WetnessCoolingCelsius = BindFloat(config, TemperatureSection, "Wetness Cooling Celsius", 1.2f, "How much the built-in temperature target drops when fully soaked.", 0f,
                10f);
            DrinkCooling = BindFloat(config, TemperatureSection, "Drink Cooling Celsius", 0.3f,
                "How much a whole drink cools your body, wearing off over about 5 minutes. Cans cool 1.7 times as much. 0 turns it off.", 0f, 2f);
            NativeEvaporationCoolingPerSecond = BindFloat(config, TemperatureSection, "Native Evaporation Cooling Per Second", 0.004f,
                "Body temperature removed per second while soaked when using shared temperature.", 0f, 1f);

            Energy = BindFloat(config, SleepSection, "Energy", 100f,
                "How rested you are, kept between raids. 100 = rested, below 35 you can sleep, at 0 you drop. "
                + "A raid never starts below 10, so that you can still find a place to sleep.", 0f, 100f);
            StartWetness = BindFloat(config, SurvivalSection, "Start Wetness", 0f, "Wetness at raid start. 0 = dry, 100 = drenched.", 0f, 100f);
            WetnessDryPerSecond = BindFloat(config, SurvivalSection, "Skin Drying Per Second", 0.2f,
                "How fast wetness dries off per second, 1.75 times as fast above 75. 0.2: as in C:U.", 0f, 5f);
            RainPerSecond = BindFloat(config, SurvivalSection, "Rain Wetness Per Second", 1f,
                "Wetness gained per second in the heaviest rain without a roof above you, less in weaker rain. "
                + "Weak rain also stops at a lower wetness. 1: as in C:U. 0 turns it off.", 0f, 20f);
            ExertionPerSecond = BindFloat(config, SurvivalSection, "Exertion Per Second", 4f, "How fast exertion rises toward the strain implied by missing stamina, per second.",
                0f, 50f);
            ExertionRecoveryPerSecond = BindFloat(config, SurvivalSection, "Exertion Recovery Per Second", 1.5f,
                "How fast exertion falls back down as stamina returns, per second.", 0f, 20f);

            TraumaPerDamage = BindFloat(config, MindSection, "Trauma From Damage", 0f,
                "Trauma gained per point of damage taken. C:U adds none: there it builds slowly while pain is above 50.", 0f, 10f);
            TraumaRecoveryPerSecond = BindFloat(config, MindSection, "Trauma Recovery Per Second", 0.05f, "Trauma lost per second when nothing is hitting you.", 0f, 1f);

            StartMood = BindFloat(config, MindSection, "Start Mood", 5f, "Mood at raid start on C:U's scale: -100 is misery, 0 is neutral, 100 is bliss.", -100f, 100f);
            MoodRate = BindFloat(config, MindSection, "Mood Rate", 1f, "How fast hunger, pain, sickness and the like wear mood down. 1 = as in C:U.", 0f, 20f);
            IconBackgrounds = config.Bind(GeneralSection, "Icon Backgrounds", true,
                "Coloured backgrounds behind HUD effect icons: black to red circles are bad, green squares are good.");
            LowMoodDelays = BindFloat(config, MindSection, "Low Mood Delays", 1f,
                "From Depressed on, opening the inventory, reloading, healing from a quick slot and the first step take a moment. 2 = twice as long. 0 turns it off.", 0f, 3f);
            LowMoodRefusals = BindFloat(config, MindSection, "Low Mood Refusals", 1f,
                "From Depressed on, you sometimes refuse to do those things and say so, which bots can hear. The second try always works. 2 = twice as often. 0 turns it off.", 0f, 3f);
            Unchipped = config.Bind(GeneralSection, "Unchipped", false,
                "Hides the effects that your PMC could not feel, like a brain bleed, an infection or low blood pressure, from the effects row and the health screen. "
                + "They still do everything they do. The same switch is on the screen where you choose between PMC and SCAV.");
            MoodleHud = config.Bind(GeneralSection, "Own Moodle HUD", true,
                "Shows every effect in a row at the bottom centre of the raid screen, with C:U's tooltips. Hides Tarkov's own "
                + "effect icons there; the inventory and health screens keep theirs. Off: Tarkov's icons come back.");
            HealthScreenValues = config.Bind(GeneralSection, "Health Screen Values", true,
                "In a raid, the temperature and blood pressure on the inventory's health screen are this mod's. Off: Tarkov's own.");
            MoodleHudScale = BindFloat(config, GeneralSection, "Moodle HUD Scale", 1f, "Size of that row. 1 = icons 44 pixels high on a 1080p screen.", 0.5f, 2.5f);
            MoodleHudStyle = config.Bind(GeneralSection, "Moodle HUD Style", CuMoodleStyle.Tarkov,
                "The border around each icon of that row. Tarkov: square, with the thin grey line of its item grids. CasualtiesUnknown: the white circle of C:U.");
            NativeDrain = BindFloat(config, SurvivalSection, "Food and Water Drain", 0.6f,
                "Multiplies how fast Tarkov itself uses up energy and hydration. 1 = plain Tarkov, about 26 and 31 minutes for "
                + "100 points. Food, stims, injuries and the extra costs of moodles are not changed.", 0.1f, 1.5f);
            WeightPerFood = BindFloat(config, SurvivalSection, "Weight Per Food", 0.1f,
                "Weight gained per point of food you eat past full. A meal that fits adds nothing, unless you are underweight. " + "C:U's meals are around 0.1.", 0f, 5f);
            PlainFoodAndDrink = config.Bind(SurvivalSection, "Plain Food and Drink", true,
                "Drinks give no energy and food gives no water. What they cost stays: croutons still make you thirsty. " + "Off: Tarkov's own numbers.");
            // Was "Weight Rate", which burned by the clock. A new name, so that its saved 0.15 is not kept.
            WeightBurn = BindFloat(config, SurvivalSection, "Weight Burn", 0.3f,
                "Weight lost for the energy your body uses, more when hungry. Extra weight burns twice as fast, but only down "
                + "to normal. Below normal you only get thinner while hungry, under half your energy.", 0f, 5f);
            Weight = BindFloat(config, SurvivalSection, "Weight", 0f, "Your weight, kept between raids. 0 is normal, above 15 is chubby, below -15 is slim.", -80f, 100f);
            AlmostHome = config.Bind(MindSection, "Almost Home", true, "Coming close to an extract that you can use lifts your mood, once per raid.");
            ComfortFood = BindFloat(config, MindSection, "Comfort Food", 1f,
                "How much sweets, juice, soda, iced tea and milk lift your mood, on top of what all food does. 0 turns it off.", 0f, 3f);
            CannedFoodSickness = BindFloat(config, SurvivalSection, "Canned Food Sickness", 16f,
                "Sickness from a whole can of cold meat or fish. You feel queasy from 10 and nauseous from 30. 0 turns it off.", 0f, 50f);
            MaskBreathing = BindFloat(config, SurvivalSection, "Mask Breathing", 1f,
                "How much gas masks and respirators lower your oxygen, most when out of breath. Other face covers barely count. " + "0 turns it off.", 0f, 2f);
            Drunkenness = config.Bind(MindSection, "Drunkenness", true,
                "Beer, whiskey, vodka and moonshine make you drunk, and strong drinks leave you with a hangover. " + "Off: they only do what they do in plain Tarkov.");
            SmokerSupport = config.Bind(MindSection, "Smoking", true,
                "Only with the Smoker mod. Cigarettes and cigars lift your mood and hold back hunger, cost you some air and stamina, and too many in a row make you sick. "
                + "Off: they only do what Smoker makes them do.");
            LightheadedAfter = BindFloat(config, MindSection, "Lightheaded After", 3f,
                "Cigarettes in a row until you feel lightheaded. A cigar counts as two and a half. 0 turns it off.", 0f, 30f);
            PoisonedAfter = BindFloat(config, MindSection, "Nicotine Poisoning After", 7f,
                "Cigarettes in a row until nicotine poisoning, or one more with some luck. 0 turns it off.", 0f, 30f);
            MedkitPainkillers = BindFloat(config, MindSection, "Medkit Painkillers", 1f,
                "How strong the injections and pills are that you see while healing with the AI-2, IFAK, Salewa, Grizzly and "
                + "car first aid kit. They ease pain and add up to an overdose. 0 turns them off.", 0f, 3f);
            CloseKillRange = BindFloat(config, MindSection, "Close Kill Range", 10f,
                "Killing someone within this many metres affects your mood, for the first 3 in a raid. 0 turns it off.", 0f, 50f);
            CloseKillDelay = BindFloat(config, MindSection, "Close Kill Delay", 8f, "Seconds until a close kill sinks in.", 0f, 120f);
            FocusedEnemies = BindFloat(config, MindSection, "Focused Enemies", 4f,
                "From this many bots hunting you at the same time on, you are FOCUSED: adrenaline dulls your pain, your stamina comes back fast and you cannot get too tired to go on. A bot counts while you are its target and it saw you itself "
                + "in the last 20 seconds. 0 turns it off.", 0f, 20f);
            FocusedCooldown = BindFloat(config, MindSection, "Focused Cooldown Minutes", 10f,
                "Once FOCUSED is over, it cannot come back for this many minutes. A new raid starts fresh. 0 = no wait.", 0f, 60f);
            BodyMoodLoss = BindFloat(config, MindSection, "First Body Mood Drop", 3.5f, "Mood lost at the first close kill. 3.5 = as in C:U.", 0f, 100f);
            BodyNausea = BindFloat(config, MindSection, "First Body Sickness", 6f, "Sickness added at the first close kill. Feeds the sickness chain.", 0f, 50f);
            BodySensitivityMultiplier = BindFloat(config, MindSection, "Body Sensitivity Multiplier", 0.9f,
                "Each close kill affects you this much compared to the one before. 0.9 = 10% less every time.", 0f, 1f);
            NauseaRecoveryPerSecond = BindFloat(config, MindSection, "Sickness Recovery Per Second", 0.06f, "Sickness lost per second.", 0f, 5f);

            ScreenEffectStrength = BindFloat(config, "Screen Effects", "Strength", 1f,
                "Strength of the pain, low mood, cold, heat, sickness, drug and brain damage screen effects. 0 turns them off.", 0f, 1f);
            LowMoodStart = BindFloat(config, "Screen Effects", "Low Mood Start", -40f,
                "The low mood screen effect begins below this mood and grows to full strength at -100. 0: right away, as in C:U.", -95f, 0f);

            LensDirt = BindFloat(config, "Screen Effects", "Lens Dirt", 1f,
                "Dirt on the lens after an explosion you can see nearby. How near depends on the explosive. 0 turns it off.", 0f, 1f);
            LensDirtSeconds = BindFloat(config, "Screen Effects", "Lens Dirt Seconds", 16f,
                "How long the closest blast stays on the lens, the second half of it fading. Farther ones go sooner.", 2f, 120f);

            ForcedSleep = config.Bind(SleepSection, "Forced Sleep", true, "Out of energy means you fall asleep on the spot. Off: you only get very drowsy.");
            LimpBody = config.Bind(SleepSection, "Limp Body", true, "Your body goes limp when you pass out. Off: you lie down instead.");
            EnergyLossRate = BindFloat(config, SleepSection, "Energy Loss Rate", 0.5f,
                "How fast you get tired. 1 is C:U's own speed, empty in 12 to 24 minutes. 0 turns tiredness off.", 0f, 5f);
            SleepEnergyPerSecond = BindFloat(config, SleepSection, "Sleep Energy Per Second", 4f,
                "Energy regained per second while asleep or unconscious. 4: a full night takes about 25 seconds. C:U uses 0.4.", 0.4f, 50f);
            SleepKey = config.Bind(SleepSection, "Sleep Key", KeyCode.J, "Go to sleep where you are. Works below 35 energy, when you are not in much pain or very sick.");

            BloodLossSpeed = BindFloat(config, BloodSection, "Blood Loss Speed", 1f,
                "How fast bleeding empties you. 1: a heavy bleed takes 0.4% of your blood per second and a light one 0.1%. "
                + "0 turns blood loss off and gives bleeding its normal damage back.", 0f, 5f);
            BleedingDamage = BindFloat(config, BloodSection, "Bleeding HP Damage", 0f,
                "Share of Tarkov's own bleeding damage to body parts that stays. 0: only blood loss kills. 1: as in the plain game.", 0f, 1f);

            DyingEnabled = config.Bind(DyingSection, "Enabled", true, "Deadly damage leaves you dying for up to 19 seconds instead of killing at once. Off: you die at once.");
            HeadshotSurvival = BindFloat(config, DyingSection, "Headshot Survival Chance", 0.52f,
                "Chance that the wound of a deadly head hit lets you wake up again. On top of it a bullet takes 10 to 85 brain "
                + "health, and you need more than 30 left. Together about 42% for the first one in a raid. " + "Otherwise you are dying. 0: always dying.", 0f, 1f);
            LastStandTruce = BindFloat(config, DyingSection, "Last Stand Truce", 4f,
                "Bots ignore you while you are dying, during a last stand, and for this many seconds after you are back on your feet. " + "0: they never do.", 0f, 30f);
            UnconsciousProtection = config.Bind(DyingSection, "Unconscious Protection", true,
                "While you are knocked out nothing can hurt you and bots ignore you, until you are back on your feet and for the Last Stand Truce after that. "
                + "Wounds you already have go on bleeding. Sleeping does not count.");

            BrainFits = config.Bind(BrainSection, "Enabled", true,
                "A damaged brain makes you do and see things: flashes, a mirrored view with reversed walking, legs that stop, "
                + "the inventory opening, random voice lines, a jump, weak arms, ringing ears, fumbling the weapon, phantom shots. " + "Also dulls your hearing a little.");
            BrainFitRate = BindFloat(config, BrainSection, "Frequency", 1f, "How often the fits are rolled. 1 is C:U's own pace, every 30 seconds below 95 brain health. 0: never.",
                0f, 10f);
            BrainTrigger = config.Bind(BrainSection, "Random Trigger Presses", true,
                "Below 75 brain health your finger may pull the trigger by itself: one shot, or a very short burst on automatic. "
                + "Only with a weapon ready in your hands, never while reloading, healing, in the inventory or in a menu.");
            BrainFumble = config.Bind(BrainSection, "Random Weapon Handling", true,
                "Below 85 brain health your hands may reload once or pull the charging handle for no reason. "
                + "Only with a weapon ready in your hands, never while reloading, healing, in the inventory or in a menu.");
            BrainPhantomShots = config.Bind(BrainSection, "Phantom Gunfire", true,
                "Below 80 brain health you may hear a shot that nobody fired, with the bullet passing your head " + "or hitting the ground next to you. Does no damage.");
            BrainVision = BindFloat(config, BrainSection, "Vision", 1f,
                "Strength of the lasting double vision, wrong colours and moving stains of a damaged brain. 1: as in C:U. 0: none.", 0f, 1f);
            PoisonedBrain = BindFloat(config, BrainSection, "Sepsis And Alcohol Damage", 1f,
                "Multiplies the brain health lost to sepsis and alcohol poisoning. 1: per minute, about 1 in severe sepsis, 4 in septic shock "
                + "and 2.5 with alcohol poisoning. 0 turns it off.", 0f, 5f);
            HeatstrokeBrain = BindFloat(config, BrainSection, "Heatstroke Damage", 1f,
                "Multiplies the brain health lost to a heatstroke. 1: 6 per minute when it begins at 41.5 degrees, 30 per minute from 42 on, as in C:U. 0 turns it off.", 0f, 5f);
            BrainBleedChance = BindFloat(config, BrainSection, "Brain Bleed Chance", 1f,
                "Multiplies the chance that a hard blow to the head starts a bleed in the skull, which shows a minute or more later. "
                + "1: about 10% for a rifle round on the helmet. Zagustin or AHF1-M stop it. 0 turns it off.", 0f, 5f);
            ScrambleGameText = config.Bind(BrainSection, "Scramble Game Text", true,
                "In a raid, garbles Tarkov's own tooltips, item names, labels and menus, more the worse your brain is. "
                + "Settings, the console, error messages and what you type stay readable.");

            VomitDragView = config.Bind(VomitSection, "Drag View", true,
                "In the five seconds before you vomit the view is dragged to the ground, slowly at first. Your mouse still works, but slower. "
                + "You can walk, but not sprint, jump, shoot or aim.");
            VomitPause = BindFloat(config, VomitSection, "Minimum Pause", 90f,
                "Seconds between the end of one vomit and the start of the next, food or blood. Up to a third more is added at random, " + "at most 30 seconds.", 0f, 600f);
            VisibleVomit = config.Bind(VomitSection, "Visible Vomit", true,
                "Shows what comes out, and leaves a puddle on the ground until the raid ends. At most 30, the oldest goes first.");

            RegrowthEnabled = config.Bind(RegrowthSection, "Enabled", true,
                "Propital or eTG-change on a damaged brain (below 100) heals 10 brain health, but makes you vomit and leaves you "
                + "with rapid neuron regeneration sickness for 20 minutes. Another one in that time knocks you out for about "
                + "20 seconds and costs you both eyes until the raid ends.");
            RegrowthFirstSound = config.Bind(RegrowthSection, "Mindwipe Sound On First Dose", true,
                "Plays C:U's mindwipe sound on the first dose too. C:U itself plays it only on the second.");
            MindwipeVolume = BindFloat(config, RegrowthSection, "Mindwipe Volume", 0.4f, "Volume of that sound, on top of the volume of all sounds.", 0f, 1f);
            BlindRange = BindFloat(config, RegrowthSection, "Blind Sight Range", 15f,
                "Without eyes the view fades with distance and is black from this many metres on. Beyond half of it there is no "
                + "colour. 15: as in C:U, one of its blocks being a metre.", 2f, 60f);

            FallLimp = config.Bind(FallSection, "Enabled", true,
                "Falling too fast makes your body go limp in the air. What it hits then hurts you by force, part by part, instead of "
                + "Tarkov's own fall damage. Off: plain Tarkov falls.");
            FallSpeed = BindFloat(config, FallSection, "Limp Fall Speed", 10.5f,
                "You go limp when falling faster than this, in metres per second. 8.5 is a drop of about 3.7 metres, 10.5 of 5.6 and "
                + "14 of 10. Slower falls stay Tarkov's own, which hurt from 3 metres on.", 6f, 40f);
            FallDamage = BindFloat(config, FallSection, "Damage", 1f, "Multiplies the health lost in a limp fall. 1: C:U's share of each part. 0: no damage, wounds or knockout.",
                0f, 5f);

            MusicEnabled = config.Bind(MusicSection, "Enabled", true, "Plays C:U's tracks for pain, despair, dying and running out of breath, and its small cues.");
            MusicVolume = BindFloat(config, MusicSection, "Volume", 0.5f, "Volume of all of this mod's sounds.", 0f, 1f);
            DespairMood = BindFloat(config, MusicSection, "Despair Mood", -81.5f, "The despair track plays at or below this mood. Miserable starts at -75.", -100f, 0f);
            HearingNoise = BindFloat(config, MusicSection, "Hearing Noise", 1f, "Volume of the rushing noise while your hearing is damaged. 0 turns it off.", 0f, 1f);

            // Was "Surgery Minigame", off by default. A new name, so that its saved "false" is not kept.
            SurgeryMinigame = config.Bind(WoundsSection, "Sewing Minigame", true,
                "Sew the wound yourself while a surgery kit is in use: hold the left mouse button and follow the dots. Clean work "
                + "hurts less, torn stitches can bleed and get infected. The right mouse button closes it, and the operation goes on "
                + "as usual. You can walk meanwhile, but not look around.");
            SurgeryHandShake = BindFloat(config, WoundsSection, "Surgery Hand Shake", 1f, "How much pain shakes your hand in the sewing and splint minigames. 0 is a steady hand.", 0f, 3f);
            SurgeryMouseSpeed = BindFloat(config, WoundsSection, "Surgery Mouse Speed", 1f, "How far your hand moves with the mouse in the sewing and splint minigames.", 0.1f, 5f);
            SplintMinigame = config.Bind(WoundsSection, "Splint Minigame", true,
                "Strap a splint on yourself: pull each strap through its buckle and let go in the green. Good work mends up to a fifth faster, "
                + "bad work up to a fifth slower. The right mouse button leaves it as it is. Only for splints, not for medkits.");
            SplintMinutes = BindFloat(config, WoundsSection, "Splint Healing Minutes", 10f,
                "How long a fracture takes to mend once it is splinted. Until then half of its penalties stay, but walking no longer hurts. "
                + "Surgery kits and medkits still fix it at once. 0: splints do too, as in plain Tarkov.", 0f, 60f);
            GlassEnabled = config.Bind(WoundsSection, "Broken Glass", true,
                "Broken glass can cut you: pieces left in a window frame you go through, and shards you lie on, crawl over or fall onto.");
            GlassChance = BindFloat(config, WoundsSection, "Broken Glass Chance", 1f,
                "Multiplies the chance of a cut. 1: about 45% for bare skin at a brisk walk through a broken window. Armour keeps most of it away.", 0f, 3f);
            WireEnabled = config.Bind(WoundsSection, "Barbed Wire", true,
                "Moving through barbed wire hurts, can make you bleed and can tear a light bleed on an arm or leg into a heavy one, on top of Tarkov's own small damage and slowdown.");
            WireChance = BindFloat(config, WoundsSection, "Barbed Wire Chance", 1f,
                "Multiplies the chance of a bleed. 1: up to 42% for each second and a half of moving inside it, less when slow. " + "Armour keeps most of it away.", 0f, 3f);
            EyeLossChance = BindFloat(config, WoundsSection, "Eye Loss Chance", 1f,
                "Multiplies the chance that broken glass which cuts your head also takes an eye, until the raid ends. "
                + "1: 20% of those cuts with nothing over your eyes, much less with glasses, goggles or a visor. 0 turns it off.", 0f, 5f);
            ArterialChance = BindFloat(config, WoundsSection, "Arterial Bleed Chance", 1f,
                "Multiplies the chance that a new heavy bleed on an arm or leg is a torn artery, which drains half as much again. "
                + "1: 10 to 35% from bullets, fragments and blades, 8% from anything else. 0 turns it off.", 0f, 5f);
            RibsChance = BindFloat(config, WoundsSection, "Broken Ribs Chance", 1f,
                "Multiplies the chance to break ribs: hard hits to the chest, bad falls, and armour hits while blunt trauma is at its " + "worst (30% each at 1). 0 turns it off.",
                0f, 3f);
            SpineChance = BindFloat(config, WoundsSection, "Broken Spine Chance", 1f,
                "Multiplies the chance to break your spine: mostly bad falls, rarely heavy hits and blasts to the body. " + "0 turns it off.", 0f, 3f);
            // The key keeps its old name so saved values survive; players see "Blunt Trauma" in the settings window.
            ArmorTrauma = BindFloat(config, WoundsSection, "Armor Trauma", 1f,
                "How hard a bullet still hits you when your armour or helmet stops it: pain, lost breath, bruises, ringing ears. " + "It never takes health. 0 turns it off.", 0f,
                3f, new ConfigurationManagerAttributes
                {
                    DispName = "Blunt Trauma"
                });
            HollowChance = BindFloat(config, WoundsSection, "Obdolbos Mindwipe Chance", 0.33f,
                "Chance that Obdolbos wipes your mind. It replaces Tarkov's instant death: you pass out and wake up hollow and "
                + "brain damaged, with item icons swapped and text unreadable. 0 turns it off, without bringing the death back.", 0f, 0.5f);
            HollowMinutes = BindFloat(config, WoundsSection, "Mindwipe Duration Minutes", 0f,
                "How long you stay hollow. 0: until the raid ends, as in C:U. With a time, you come back slowly near its end.", 0f, 60f);
            ConcussionSeconds = BindFloat(config, WoundsSection, "Concussion Knockout Seconds", 30f,
                "How long you are out when your head gets so badly hurt that you are concussed (80% damage or more). Happens once, "
                + "and again after the head was healed and hurt anew, or with another solid hit to it once you were awake for a minute. " + "0: you only get groggy.", 0f, 120f);
            StartInfection = BindFloat(config, WoundsSection, "Start Infection", 0f, "Infection at raid start. 0 = clean, 100 = life-threatening.", 0f, 100f);
            PainFadePerSecond = BindFloat(config, WoundsSection, "Pain Fade Per Second", 0.7f, "How fast fresh pain fades toward what your open wounds still cause. C:U uses 1.",
                0.01f, 10f);
            InfectionPerBleedPerSecond = BindFloat(config, WoundsSection, "Infection Per Bleed Per Second", 0.03f, "Infection gained per second for each untreated bleed.", 0f, 1f);
            FreshWoundInfectionChance = BindFloat(config, WoundsSection, "Fresh Wound Infection Chance", 0.35f,
                "Chance that a fresh wound, left by a treated heavy bleed, gets infected. The infection then grows until the wound "
                + "closes, 2.5 times as fast as from an open bleed, unless you use Vaseline, Golden Star or Augmentin. 0 turns it off.", 0f, 1f);
            InfectionRecoveryPerSecond = BindFloat(config, WoundsSection, "Infection Recovery Per Second", 0.01f,
                "Infection lost per second when there are no open bleeds or infected fresh wounds.", 0f, 1f);

            HearingRecoveryPerSecond = BindFloat(config, SensesSection, "Hearing Recovery Per Second", 0.15f,
                "Hearing damage lost per second. 0.15 clears a full bar in roughly eleven minutes.", 0f, 5f);
            GunshotHearingDamage = BindFloat(config, SensesSection, "Hearing Loss Per Shot", 0.3f,
                "Hearing damage from one rifle shot of your own. Bigger rounds do more, pistols and suppressors less. " + "Above 20 each shot adds five times less, as in C:U.", 0f,
                50f);
            IndoorNoiseMultiplier = BindFloat(config, SensesSection, "Indoor Shot Multiplier", 1.5f, "Gunshot hearing damage multiplier while you are indoors.", 1f, 10f);
            GunshotHearingRadius = BindFloat(config, SensesSection, "Gunshot Hearing Radius", 30f,
                "Gunshots from other players/bots further away than this (in metres) do not hurt your hearing.", 0f, 200f);
            ExplosionHearingDamage = BindFloat(config, SensesSection, "Hearing Loss From Explosion", 35f, "Hearing damage from an explosion at point-blank range.", 0f, 100f);
            ExplosionHearingRadius = BindFloat(config, SensesSection, "Explosion Hearing Radius", 18f, "Explosions further away than this (in metres) do not hurt your hearing.",
                0f, 200f);
            EyeDebris = BindFloat(config, SensesSection, "Eye Debris", 1f,
                "How much dirt a close explosion throws in your eyes. Eyewear, face shields and gas masks keep most of it out, " + "water rinses it out. 0 turns it off.", 0f, 1f);
            HeadsetProtection = BindFloat(config, SensesSection, "Headset Protection", 0.8f, "Share of the hearing damage that a headset in the earpiece slot keeps away.", 0f, 1f);
            ExplosionTrauma = BindFloat(config, SensesSection, "Explosion Trauma", 8f, "Trauma added by an explosion at point-blank range.", 0f, 100f);
        }

        internal CuTemperatureSource TemperatureSourceValue
        {
            get
            {
                switch (TemperatureSource.Value)
                {
                    case "Native":
                        return CuTemperatureSource.Native;
                    case "Simulated":
                        return CuTemperatureSource.Simulated;
                    default:
                        return CuTemperatureSource.Auto;
                }
            }
        }

        private static ConfigEntry<float> BindFloat(ConfigFile config, string section, string key, float value, string description, float min, float max, params object[] tags)
        {
            return config.Bind(section, key, value, new ConfigDescription(description, new AcceptableValueRange<float>(min, max), tags));
        }
    }

    /// <summary>Read by the F12 settings window, which looks for this class and field name.</summary>
    internal sealed class ConfigurationManagerAttributes
    {
        /// <summary>The name shown instead of the key.</summary>
        public string DispName;
    }
}
