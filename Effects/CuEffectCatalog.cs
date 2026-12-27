using System;
using System.Collections.Generic;
using System.IO;
using EFT.HealthSystem;
using EFTEffectManager;
using UnityEngine;

namespace CasualtiesUnescaped.Effects
{
    /// <summary>
    /// Vitals tiers in severity order. Index 0 is the first (mildest) tier,
    /// so <see cref="CuVitalsSystem"/> can map a value straight onto the array.
    /// </summary>
    internal static class CuGroups
    {
        internal static readonly Type[] Cold =
        {
            typeof(CuChilly), typeof(CuCold), typeof(CuHypothermia), typeof(CuFreezingToDeath)
        };

        internal static readonly Type[] Heat =
        {
            typeof(CuWarm), typeof(CuHot), typeof(CuHyperthermia), typeof(CuHeatstroke)
        };

        internal static readonly Type[] Trauma =
        {
            typeof(CuAnxious), typeof(CuScared), typeof(CuTraumatized), typeof(CuShellShocked)
        };

        internal static readonly Type[] Depression =
        {
            typeof(CuFeelingDown), typeof(CuGloomy), typeof(CuDepressed), typeof(CuMiserable)
        };

        internal static readonly Type[] Happiness =
        {
            typeof(CuSatisfied), typeof(CuExcited), typeof(CuHappy), typeof(CuGleeful)
        };

        internal static readonly Type[] Hunger =
        {
            typeof(CuPeckish), typeof(CuHungry), typeof(CuVeryHungry), typeof(CuStarving)
        };

        internal static readonly Type[] Thirst =
        {
            typeof(CuThirsty), typeof(CuDehydrated), typeof(CuParched), typeof(CuDesiccated)
        };

        internal static readonly Type[] Fatigue =
        {
            typeof(CuDrowsy), typeof(CuTired), typeof(CuVeryTired), typeof(CuHalfAsleep)
        };

        internal static readonly Type[] Wetness =
        {
            typeof(CuDamp), typeof(CuWet), typeof(CuSoaked), typeof(CuWaterLogged)
        };

        internal static readonly Type[] Pain =
        {
            typeof(CuDiscomfort), typeof(CuPain), typeof(CuSeverePain), typeof(CuAgony)
        };

        internal static readonly Type[] Bleeding =
        {
            typeof(CuMinorBleeding), typeof(CuBleeding), typeof(CuHeavyBleeding), typeof(CuCatastrophicBleeding)
        };

        internal static readonly Type[] Infection =
        {
            typeof(CuInfection), typeof(CuPainfulInfection), typeof(CuSevereInfection), typeof(CuLifeThreateningInfection)
        };

        internal static readonly Type[] Sepsis =
        {
            typeof(CuSepsis), typeof(CuSevereSepsis), typeof(CuSepticShock)
        };

        internal static readonly Type[] Exertion =
        {
            typeof(CuSlightlyExerted), typeof(CuExerted), typeof(CuHighlyExerted), typeof(CuTotallyExhausted)
        };

        internal static readonly Type[] Sickness =
        {
            typeof(CuQueasy), typeof(CuNauseous), typeof(CuSick), typeof(CuGrosslySick)
        };

        internal static readonly Type[] Hearing =
        {
            typeof(CuImpairedHearing), typeof(CuHearingLoss), typeof(CuSevereHearingLoss)
        };

        internal static readonly Type[] Overfed = { typeof(CuFull), typeof(CuStuffed) };

        internal static readonly Type[] Overhydrated =
        {
            typeof(CuWellHydrated), typeof(CuOverhydrated), typeof(CuWaterIntoxication)
        };

        internal static readonly Type[] Underweight =
        {
            typeof(CuSlim), typeof(CuUnderweight), typeof(CuVeryUnderweight), typeof(CuEmaciated)
        };

        internal static readonly Type[] Overweight =
        {
            typeof(CuChubby), typeof(CuOverweight), typeof(CuVeryOverweight), typeof(CuObese)
        };

        internal static readonly Type[] Adrenaline = { typeof(CuAdrenaline), typeof(CuAdrenalineRush) };

        // Single-state groups: SetGroup treats level 1 as "present".
        internal static readonly Type[] Amputation = { typeof(CuAmputated) };
        internal static readonly Type[] Fracture = { typeof(CuFracturedBone) };
        internal static readonly Type[] Concussion = { typeof(CuConcussed) };
        internal static readonly Type[] Hemothorax = { typeof(CuHemothorax) };
        internal static readonly Type[] LungFailure = { typeof(CuLungFailure) };

        internal static readonly Type[] Consciousness =
        {
            typeof(CuConfused), typeof(CuVeryConfused), typeof(CuFainting), typeof(CuIncapacitated), typeof(CuUnconscious)
        };

        internal static readonly Type[] Asleep = { typeof(CuAsleep) };
        internal static readonly Type[] BadSleep = { typeof(CuBadSleep) };

        internal static readonly Type[] Hypotension =
        {
            typeof(CuMildHypotension), typeof(CuHypotension), typeof(CuSevereHypotension), typeof(CuCirculatoryCollapse)
        };

        internal static readonly Type[] Hypoxemia =
        {
            typeof(CuMildHypoxemia), typeof(CuHypoxemia), typeof(CuSevereHypoxemia), typeof(CuCriticalHypoxemia)
        };

        internal static readonly Type[] BrainDamage =
        {
            typeof(CuCognitiveImpairment), typeof(CuNeurologicalDamage), typeof(CuNeuroDeterioration), typeof(CuComatose)
        };

        internal static readonly Type[] Arrhythmia =
        {
            typeof(CuArrhythmia), typeof(CuVentricularTachycardia), typeof(CuVentricularFibrillation)
        };

        internal static readonly Type[] CardiacArrest =
        {
            typeof(CuCardiacArrest)
        };

        internal static readonly Type[] LastStand =
        {
            typeof(CuLastStand)
        };

        internal static readonly Type[] Opioid =
        {
            typeof(CuOpiated), typeof(CuDrugged), typeof(CuHighlyDrugged), typeof(CuOpioidOverdose)
        };

        internal static readonly Type[] Withdrawal =
        {
            typeof(CuOpioidCraving), typeof(CuWithdrawal), typeof(CuSevereWithdrawal), typeof(CuDyingOfWithdrawal)
        };

        internal static readonly Type[] Stimulated =
        {
            typeof(CuStimulated)
        };

        internal static readonly Type[] DrugOverdose =
        {
            typeof(CuDrugOverdose)
        };

        internal static readonly Type[] Energized =
        {
            typeof(CuEnergized)
        };

        internal static readonly Type[] InternalBleeding =
        {
            typeof(CuInternalBleeding), typeof(CuInternalBleeding2), typeof(CuInternalBleeding3), typeof(CuInternalBleeding4)
        };

        internal static readonly Type[] Shock =
        {
            typeof(CuShock)
        };

        internal static readonly Type[] Tachycardia =
        {
            typeof(CuTachycardia), typeof(CuTachycardia2), typeof(CuTachycardia3)
        };

        internal static readonly Type[] Bradycardia =
        {
            typeof(CuBradycardia), typeof(CuBradycardia2)
        };

        internal static readonly Type[] Breathing =
        {
            typeof(CuMildHypoventilation), typeof(CuHypoventilation), typeof(CuRespiratoryArrest)
        };

        internal static readonly Type[] Vomiting =
        {
            typeof(CuVomiting)
        };

        internal static readonly Type[] NeuronSickness = { typeof(CuNeuronSickness) };
        internal static readonly Type[] Blind = { typeof(CuHalfBlind), typeof(CuBlind) };
        internal static readonly Type[] Ribs = { typeof(CuBrokenRibs) };
        internal static readonly Type[] Spine = { typeof(CuBrokenSpine) };
        internal static readonly Type[] BrainBleed = { typeof(CuSplittingHeadache), typeof(CuBrainBleed) };

        /// <summary>On the limb itself, unlike all the others.</summary>
        internal static readonly Type[] Arterial = { typeof(CuArterialBleeding) };
        internal static readonly Type[] AdrenalineCrash = { typeof(CuAdrenalineCrash) };
        internal static readonly Type[] Obdolbos = { typeof(CuObdolbosGood), typeof(CuObdolbosBad) };
        internal static readonly Type[] Hollow = { typeof(CuHollow) };
        internal static readonly Type[] Sj12 = { typeof(CuSj12Chills), typeof(CuSj12Overheating) };
        internal static readonly Type[] Clotting = { typeof(CuThickBlood), typeof(CuStroke) };
        internal static readonly Type[] Embolism = { typeof(CuPulmonaryEmbolism) };
        internal static readonly Type[] Sj6 = { typeof(CuSj6Craving), typeof(CuSj6Withdrawal) };
        internal static readonly Type[] EyeDebris = { typeof(CuEyeDebris1), typeof(CuEyeDebris2), typeof(CuEyeDebris3) };
        internal static readonly Type[] ArmorTrauma = { typeof(CuArmorTrauma1), typeof(CuArmorTrauma2), typeof(CuArmorTrauma3) };
        internal static readonly Type[] AlmostHome = { typeof(CuAlmostHome) };
        internal static readonly Type[] ComfortFood = { typeof(CuComfortFood) };
        internal static readonly Type[] Hangover = { typeof(CuHangover) };

        internal static readonly Type[] Drunkenness =
        {
            typeof(CuTipsy), typeof(CuDrunk), typeof(CuWasted), typeof(CuAlcoholPoisoning)
        };

        /// <summary>Every tier group, used for cleanup when a raid ends.</summary>
        internal static readonly Type[][] All =
        {
            Cold, Heat, Trauma, Depression, Happiness, Hunger,
            Thirst, Fatigue, Wetness, Pain, Bleeding, Infection, Sepsis, Exertion,
            Overfed, Overhydrated, Underweight, Overweight, Adrenaline,
            Sickness, Hearing, Amputation, Fracture, Concussion, Hemothorax, LungFailure,
            Consciousness, Asleep, BadSleep,
            Hypotension, Hypoxemia, BrainDamage, Arrhythmia, CardiacArrest, LastStand,
            Opioid, Withdrawal, Stimulated, DrugOverdose, Energized, InternalBleeding,
            Shock, Tachycardia, Bradycardia, Breathing, Vomiting, NeuronSickness, Blind,
            AdrenalineCrash, Obdolbos, Hollow, Sj12, Clotting, Embolism, Sj6,
            EyeDebris, ArmorTrauma, AlmostHome, ComfortFood, Drunkenness, Hangover,
            Ribs, Spine, Arterial, BrainBleed
        };
    }

    internal sealed class CuEffectInfo
    {
        internal string DisplayName;
        internal string IconFile;
        internal string Description;
        internal Color Color;
        internal float HealthPerSecond;
        internal float EnergyPerSecond;
        internal float HydrationPerSecond;
        internal Type NetworkType;
    }

    /// <summary>
    /// Single source of truth for the CU status effect catalog: display text, icon,
    /// colors and the health/energy/hydration rates EFTEffectManager applies for us.
    /// </summary>
    internal static class CuEffectCatalog
    {
        private const string IconFolder = "Resources/Icons/";

        /// <summary>Drawn in Tarkov's own style, with its own background and frame.</summary>
        internal const string ArterialIcon = "arterialbleed.png";

        private static readonly Color ColdColor = new Color(0.55f, 0.80f, 1.00f);
        private static readonly Color HeatColor = new Color(1.00f, 0.62f, 0.32f);
        private static readonly Color TraumaColor = new Color(0.82f, 0.60f, 0.95f);
        private static readonly Color DepressionColor = new Color(0.62f, 0.70f, 0.90f);
        private static readonly Color HappinessColor = new Color(1.00f, 0.85f, 0.42f);
        private static readonly Color HungerColor = new Color(0.92f, 0.74f, 0.42f);
        private static readonly Color ThirstColor = new Color(0.48f, 0.80f, 1.00f);
        private static readonly Color FatigueColor = new Color(0.78f, 0.78f, 0.88f);
        private static readonly Color WetColor = new Color(0.52f, 0.76f, 0.92f);
        private static readonly Color PainColor = new Color(1.00f, 0.52f, 0.52f);
        private static readonly Color BleedingColor = new Color(0.92f, 0.28f, 0.28f);
        private static readonly Color InfectionColor = new Color(0.62f, 0.90f, 0.46f);
        private static readonly Color SepsisColor = new Color(0.88f, 0.32f, 0.30f);
        private static readonly Color ExertionColor = new Color(0.95f, 0.70f, 0.48f);
        private static readonly Color SicknessColor = new Color(0.72f, 0.86f, 0.42f);
        private static readonly Color HearingColor = new Color(0.72f, 0.68f, 0.98f);
        private static readonly Color InjuryColor = new Color(0.90f, 0.55f, 0.35f);
        private static readonly Color MindColor = new Color(0.70f, 0.74f, 0.98f);
        private static readonly Color CriticalColor = new Color(0.92f, 0.28f, 0.28f);

        private static readonly Color BloodColor = new Color(0.98f, 0.72f, 0.30f);
        private static readonly Color OxygenColor = new Color(0.45f, 0.66f, 1.00f);
        private static readonly Color BrainColor = new Color(0.95f, 0.55f, 0.62f);
        private static readonly Color OpioidColor = new Color(0.62f, 0.84f, 0.95f);
        private static readonly Color StimulantColor = new Color(0.98f, 0.92f, 0.55f);
        private static readonly Color AlcoholColor = new Color(0.90f, 0.72f, 0.35f);
        private static readonly Color LastStandColor = new Color(1.00f, 1.00f, 1.00f);

        private static readonly Dictionary<Type, CuEffectInfo> Catalog = new Dictionary<Type, CuEffectInfo>();

        static CuEffectCatalog()
        {
            AddMetabolism();
            AddDrugs();
            AddCirculation();

            Add<CuChilly, NetworkEffects.CuChilly>("Chilly", "cold.png",
                "A little cold for comfort.", ColdColor, energy: 0.05f);
            Add<CuCold, NetworkEffects.CuCold>("Cold", "cold.png",
                "Unpleasantly cold. Your body is slowing down.", ColdColor, energy: 0.10f);
            Add<CuHypothermia, NetworkEffects.CuHypothermia>("Hypothermia", "cold.png",
                "Dangerously low temperature. Your entire body is slowly shutting down.",
                ColdColor, health: 0.10f, energy: 0.18f);
            Add<CuFreezingToDeath, NetworkEffects.CuFreezingToDeath>("Freezing to death", "cold.png",
                "You feel like you're burning up, but you're so tired...",
                ColdColor, health: 0.60f, energy: 0.25f);

            Add<CuWarm, NetworkEffects.CuWarm>("Warm", "hot.png",
                "A little warm for comfort.", HeatColor, hydration: 0.05f);
            Add<CuHot, NetworkEffects.CuHot>("Hot", "hot.png",
                "Unpleasantly hot. Thirst increased.", HeatColor, hydration: 0.12f);
            Add<CuHyperthermia, NetworkEffects.CuHyperthermia>("Hyperthermia", "hot.png",
                "Dangerously hot. You're struggling to go on in the heat.",
                HeatColor, health: 0.08f, hydration: 0.24f);
            Add<CuHeatstroke, NetworkEffects.CuHeatstroke>("Heatstroke", "hot.png",
                "Cells are starting to die from the intense heat.",
                HeatColor, health: 0.80f, hydration: 0.40f);

            Add<CuAnxious, NetworkEffects.CuAnxious>("Anxious", "trauma.png",
                "Something bad has happened, and your brain does NOT want it again.",
                TraumaColor);
            Add<CuScared, NetworkEffects.CuScared>("Scared", "trauma.png",
                "Recent events have left you uneasy and scarred. You feel shaky.", TraumaColor);
            Add<CuTraumatized, NetworkEffects.CuTraumatized>("Traumatized", "trauma.png",
                "You feel panicked and horrified. You want OUT of here.", TraumaColor);
            Add<CuShellShocked, NetworkEffects.CuShellShocked>("Shell shocked", "trauma.png",
                "Horrified. Helpless. Hopeless. You can't muster a single word.", TraumaColor);

            Add<CuFeelingDown, NetworkEffects.CuFeelingDown>("Feeling down", "depression.png",
                "Starting to realize the gravity of your situation.", DepressionColor);
            Add<CuGloomy, NetworkEffects.CuGloomy>("Gloomy", "depression.png",
                "Lacking the motivation to go on, struggling with emotions.", DepressionColor);
            Add<CuDepressed, NetworkEffects.CuDepressed>("Depressed", "depression.png",
                "Barely willing to do anything. Your mind, ravaged by desperation.", DepressionColor);
            Add<CuMiserable, NetworkEffects.CuMiserable>("Miserable", "depression.png",
                "How does it feel, knowing you're not coming back up..?", DepressionColor);

            Add<CuSatisfied, NetworkEffects.CuSatisfied>("Satisfied", "happy.png",
                "Content with your current predicament.", HappinessColor);
            Add<CuExcited, NetworkEffects.CuExcited>("Excited", "happy.png",
                "Looking forward to what's around the corner.", HappinessColor);
            Add<CuHappy, NetworkEffects.CuHappy>("Happy", "happy.png",
                "You've found peace in this strange land.", HappinessColor);
            Add<CuGleeful, NetworkEffects.CuGleeful>("Gleeful", "happy.png",
                "You're at the top of the world. Nothing can stop you!", HappinessColor);

            Add<CuAlmostHome, NetworkEffects.CuAlmostHome>("Almost home", "almosthome.png",
                "A way out is close. Just a little further.", HappinessColor);
            Add<CuComfortFood, NetworkEffects.CuComfortFood>("Comfort food", IconOr("comfortfood.png", "happy.png"),
                "Something sweet. For a moment, things are not so bad.", HappinessColor);

            // Alcohol. This mod's own.
            string drunk = IconOr("drunk.png", "confused.png");
            Add<CuTipsy, NetworkEffects.CuTipsy>("Tipsy", drunk,
                "Warm and a little brave. Pain and fear matter less, and your aim wanders.", AlcoholColor);
            Add<CuDrunk, NetworkEffects.CuDrunk>("Drunk", drunk,
                "In high spirits. Little hurts, but the world will not hold still and wounds bleed faster.", AlcoholColor);
            Add<CuWasted, NetworkEffects.CuWasted>("Wasted", drunk,
                "You see two of everything. Sprinting is a bad idea, and so are stims.", AlcoholColor);
            Add<CuAlcoholPoisoning, NetworkEffects.CuAlcoholPoisoning>("Alcohol poisoning", drunk,
                "Far too much. You will throw up and pass out, and your brain is taking damage. Do not drink any more.", CriticalColor);
            Add<CuHangover, NetworkEffects.CuHangover>("Hangover", IconOr("hangover.png", "pain.png"),
                "Your head is pounding, and daylight makes it worse. Drink water or sleep it off.", AlcoholColor);

            // Survival - hunger. No energy cost: hunger is Tarkov's energy, so it would feed itself.
            Add<CuPeckish, NetworkEffects.CuPeckish>("Peckish", "hunger.png",
                "Could do with a bite to eat.", HungerColor);
            Add<CuHungry, NetworkEffects.CuHungry>("Hungry", "hunger.png",
                "Uncomfortably hungry. Slightly weaker than usual.", HungerColor);
            Add<CuVeryHungry, NetworkEffects.CuVeryHungry>("Very hungry", "hunger.png",
                "Extremely hungry, desperate for satiation.", HungerColor);
            Add<CuStarving, NetworkEffects.CuStarving>("Starving", "hunger.png",
                "Your entire body, just wasting away...", HungerColor, health: 0.15f);

            Add<CuThirsty, NetworkEffects.CuThirsty>("Thirsty", "thirst.png",
                "Feeling a little thirsty.", ThirstColor);
            Add<CuDehydrated, NetworkEffects.CuDehydrated>("Dehydrated", "thirst.png",
                "Low body water volume. Very thirsty.", ThirstColor);
            Add<CuParched, NetworkEffects.CuParched>("Parched", "thirst.png",
                "Body drying out, in desperate need of water.", ThirstColor, health: 0.05f);
            Add<CuDesiccated, NetworkEffects.CuDesiccated>("Desiccated", "thirst.png",
                "Blood volume dangerously low and thick due to lack of fluids.",
                ThirstColor, health: 0.20f);

            Add<CuDrowsy, NetworkEffects.CuDrowsy>("Drowsy", "tired.png",
                "Getting sleepy.", FatigueColor);
            Add<CuTired, NetworkEffects.CuTired>("Tired", "tired.png",
                "It's nap time.", FatigueColor, energy: 0.02f);
            Add<CuVeryTired, NetworkEffects.CuVeryTired>("Very tired", "tired.png",
                "It's REALLY nap time.", FatigueColor, energy: 0.05f);
            Add<CuHalfAsleep, NetworkEffects.CuHalfAsleep>("Half-asleep", "tired.png",
                "Barely awake, about to collapse from exhaustion.",
                FatigueColor, energy: 0.09f);

            Add<CuDamp, NetworkEffects.CuDamp>("Damp", "wet.png",
                "Your skin feels slightly wet.", WetColor, energy: 0.02f);
            Add<CuWet, NetworkEffects.CuWet>("Wet", "wet.png",
                "Considerably wet. Temperature and comfort decreased.", WetColor, energy: 0.04f);
            Add<CuSoaked, NetworkEffects.CuSoaked>("Soaked", "wet.png",
                "Dripping wet. Temperature and comfort considerably decreased.",
                WetColor, energy: 0.06f);
            Add<CuWaterLogged, NetworkEffects.CuWaterLogged>("Water-logged", "wet.png",
                "Completely drenched! The water is weighing you down.",
                WetColor, energy: 0.10f);

            Add<CuSlightlyExerted, NetworkEffects.CuSlightlyExerted>("Slightly exerted", "exertion.png",
                "Mildly physically strained.", ExertionColor, energy: 0.02f);
            Add<CuExerted, NetworkEffects.CuExerted>("Exerted", "exertion.png",
                "Uncomfortably exerted, struggling to move and work.",
                ExertionColor, energy: 0.04f);
            Add<CuHighlyExerted, NetworkEffects.CuHighlyExerted>("Highly exerted", "exertion.png",
                "Barely able to move, highly physically exerted.",
                ExertionColor, energy: 0.08f);
            Add<CuTotallyExhausted, NetworkEffects.CuTotallyExhausted>("Totally exhausted", "exertion.png",
                "Barely able to breathe.", ExertionColor, energy: 0.12f);

            Add<CuDiscomfort, NetworkEffects.CuDiscomfort>("Discomfort", "pain.png",
                "Feeling mild pain.", PainColor);
            Add<CuPain, NetworkEffects.CuPain>("Pain", "pain.png",
                "Hurting a decent bit. Unhappiness rising slowly.", PainColor);
            Add<CuSeverePain, NetworkEffects.CuSeverePain>("Severe pain", "pain.png",
                "Half-conscious, mind fogged by intense pain.", PainColor);
            Add<CuAgony, NetworkEffects.CuAgony>("Agony", "pain.png",
                "Mind-shattering pain. Movement compromised.", PainColor);

            Add<CuMinorBleeding, NetworkEffects.CuMinorBleeding>("Minor bleeding", "bleeding.png",
                "Blood is oozing out of a relatively small wound.", BleedingColor);
            Add<CuBleeding, NetworkEffects.CuBleeding>("Bleeding", "bleeding.png",
                "Blood is flowing out of a decently sized wound.",
                BleedingColor);
            Add<CuHeavyBleeding, NetworkEffects.CuHeavyBleeding>("Heavy bleeding", "bleeding.png",
                "A large volume of blood is haemorrhaging out of your body.",
                BleedingColor);
            Add<CuCatastrophicBleeding, NetworkEffects.CuCatastrophicBleeding>("Catastrophic bleeding", "bleeding.png",
                "As your life gushes out behind you, you remember that you are mortal.",
                BleedingColor);

            Add<CuInfection, NetworkEffects.CuInfection>("Infection", "infected.png",
                "The infection site is swollen and warm. Treatment needed.",
                InfectionColor, energy: 0.03f);
            Add<CuPainfulInfection, NetworkEffects.CuPainfulInfection>("Painful infection", "infected.png",
                "The infection site is leaking dark pus, and is swelling more.",
                InfectionColor, energy: 0.06f);
            Add<CuSevereInfection, NetworkEffects.CuSevereInfection>("Severe infection", "infected.png",
                "The infection is spreading across the limb quickly and painfully.",
                InfectionColor, health: 0.05f, energy: 0.12f);
            Add<CuLifeThreateningInfection, NetworkEffects.CuLifeThreateningInfection>("Life-threatening infection",
                "infected.png", "The infection is spreading to other limbs. Sepsis is setting in.",
                InfectionColor, health: 0.25f, energy: 0.20f);

            Add<CuSepsis, NetworkEffects.CuSepsis>("Sepsis", "sepsis.png",
                "A widespread infection is causing your body to react badly. You feel confused, "
                + "with lowered blood pressure and a fever.",
                SepsisColor, energy: 0.05f);
            Add<CuSevereSepsis, NetworkEffects.CuSevereSepsis>("Severe sepsis", "sepsis.png",
                "Increased heart rate, lowered blood pressure, lightheadedness and a strong fever. "
                + "Signs of organ dysfunction. Your brain is starting to suffer.",
                SepsisColor, health: 0.10f, energy: 0.15f);
            Add<CuSepticShock, NetworkEffects.CuSepticShock>("Septic shock", "sepsis.png",
                "You couldn't stop for death, so death has kindly stopped by for you. "
                + "Circulatory collapse imminent, and your brain is dying with you.",
                SepsisColor, health: 0.40f, energy: 0.25f);

            Add<CuAmputated, NetworkEffects.CuAmputated>("Amputated", "amputation.png",
                "One of your extremities has been dismembered. Traumatizing. Obviously, "
                + "any use of the lobbed off limb is permanently gone.",
                InjuryColor, energy: 0.05f);
            Add<CuFracturedBone, NetworkEffects.CuFracturedBone>("Fractured bone", "brokenbone.png",
                "You broke something. Try not to use the affected limb, and rest as much as possible. "
                + "Treatment highly recommended.",
                InjuryColor, energy: 0.03f);
            Add<CuBrokenRibs, NetworkEffects.CuBrokenRibs>("Broken ribs", IconOr("brokenribs.png", "brokenbone.png"),
                "Your ribs are broken, and every breath stabs. You get less air, tire quickly when running, and your arms are weak. "
                + "They mend by themselves, twice as fast lying down.",
                InjuryColor, energy: 0.03f);
            Add<CuBrokenSpine, NetworkEffects.CuBrokenSpine>("Broken spine", IconOr("brokenspine.png", "brokenbone.png"),
                "Something in your back gave way. You can drag yourself along, slowly and in pain, but not run, jump or climb. "
                + "It mends by itself, twice as fast lying down.",
                CriticalColor, energy: 0.03f);
            Add<CuArterialBleeding, NetworkEffects.CuArterialBleeding>("Arterial bleeding", IconOr(ArterialIcon, "bleeding.png"),
                "An artery is torn and the blood comes in spurts. Stop it like a heavy bleed, and do it now.", BleedingColor);
            Add<CuSplittingHeadache, NetworkEffects.CuSplittingHeadache>("Splitting headache", IconOr("brainbleed.png", "braindamage.png"),
                "That hit to the head seemed fine. Now the pain grows by the minute. Something that makes blood clot, like Zagustin "
                + "or AHF1-M, would be wise.", BrainColor);
            Add<CuBrainBleed, NetworkEffects.CuBrainBleed>("Brain bleed", IconOr("brainbleed.png", "braindamage.png"),
                "Blood is pressing on your brain, and it is dying bit by bit. Make it clot with Zagustin or AHF1-M. Lying down slows it.",
                CriticalColor);
            Add<CuConcussed, NetworkEffects.CuConcussed>("Concussed", "concussion.png",
                "Low head vitality. It knocks you out cold for a while, and you stay groggy until your head heals. "
                + "Another solid hit to it can put you out again.",
                InjuryColor);
            // Not in C:U: dirt in the eyes, and blows that armour stopped
            Add<CuEyeDebris1, NetworkEffects.CuEyeDebris1>("Dust in the eyes", "eyedebris.png",
                "Your eyes itch and water a little. It passes, sooner with water.", InjuryColor);
            Add<CuEyeDebris2, NetworkEffects.CuEyeDebris2>("Debris in the eyes", "eyedebris.png",
                "Grit under your eyelids, everything is a smear. Drink some water to rinse them.", InjuryColor);
            Add<CuEyeDebris3, NetworkEffects.CuEyeDebris3>("Blinded by debris", "eyedebris.png",
                "Burning, streaming eyes. You can barely keep them open. Rinse them with water!", InjuryColor);
            Add<CuArmorTrauma1, NetworkEffects.CuArmorTrauma1>("Armor bruising", "armortrauma.png",
                "The armor held. You are sore underneath.", InjuryColor);
            Add<CuArmorTrauma2, NetworkEffects.CuArmorTrauma2>("Blunt trauma", "armortrauma.png",
                "Deep bruises where the armor stopped it. Every movement aches.", InjuryColor);
            Add<CuArmorTrauma3, NetworkEffects.CuArmorTrauma3>("Severe blunt trauma", "armortrauma.png",
                "Battered through your own armor. It hurts to breathe, let alone move.", InjuryColor);
            Add<CuHemothorax, NetworkEffects.CuHemothorax>("Hemothorax", "hemothorax.png",
                "Blood is accumulating in the pleural cavity due to internal bleeding, progressively "
                + "impairing your ability to breathe. Your chest hurts. Treatment recommended.",
                CriticalColor, health: 0.08f, energy: 0.10f);
            Add<CuLungFailure, NetworkEffects.CuLungFailure>("Lung failure", "thoraxdestroyed.png",
                "Your lungs are too damaged to function, caused by critically low thorax muscle health.",
                CriticalColor, health: 0.30f, energy: 0.15f);

            Add<CuImpairedHearing, NetworkEffects.CuImpairedHearing>("Impaired hearing", "hearingloss.png",
                "You can't hear those high frequencies as well as before. Let your ears rest for a while.",
                HearingColor);
            Add<CuHearingLoss, NetworkEffects.CuHearingLoss>("Hearing loss", "hearingloss.png",
                "Everything sounds very muffled and echo-y. You feel irritated. This may take a bit.",
                HearingColor, energy: 0.02f);
            Add<CuSevereHearingLoss, NetworkEffects.CuSevereHearingLoss>("Severe hearing loss", "hearingloss.png",
                "You can barely hear anything. You feel very irritated. "
                + "Your ears will take a good while to improve.",
                HearingColor, energy: 0.05f);

            Add<CuQueasy, NetworkEffects.CuQueasy>("Queasy", "sick.png",
                "Feeling discomfort. Minorly sick.", SicknessColor, energy: 0.02f);
            Add<CuNauseous, NetworkEffects.CuNauseous>("Nauseous", "sick.png",
                "Confused, uncomfortable around the stomach. Prone to vomiting.",
                SicknessColor, energy: 0.05f);
            Add<CuSick, NetworkEffects.CuSick>("Sick", "sick.png",
                "Lethargic, tired and in major discomfort. Very prone to vomiting.",
                SicknessColor, health: 0.03f, energy: 0.10f);
            Add<CuGrosslySick, NetworkEffects.CuGrosslySick>("Grossly sick", "sick.png",
                "Dangerously sick. Something is VERY wrong on the inside. Weak, confused and in a world of pain.",
                SicknessColor, health: 0.10f, energy: 0.15f);

            Add<CuConfused, NetworkEffects.CuConfused>("Confused", "confused.png",
                "Feeling disoriented.", MindColor);
            Add<CuVeryConfused, NetworkEffects.CuVeryConfused>("Very confused", "confused.png",
                "Confused and dizzy, struggling to keep up with the world around you.", MindColor);
            Add<CuFainting, NetworkEffects.CuFainting>("Fainting", "confused.png",
                "Barely conscious, feeling like you could collapse at any moment.", CriticalColor);
            Add<CuIncapacitated, NetworkEffects.CuIncapacitated>("Incapacitated", "unconscious.png",
                "Can't stand or think. You barely feel anything.", CriticalColor);
            Add<CuUnconscious, NetworkEffects.CuUnconscious>("Unconscious", "unconscious.png",
                "Not responding to any external stimuli. Lights out.", CriticalColor);
            Add<CuAsleep, NetworkEffects.CuAsleep>("Sleeping", "asleep.png",
                "Just taking a nap.", MindColor);
            Add<CuBadSleep, NetworkEffects.CuBadSleep>("Bad sleep", "badsleep.png",
                "Your back really isn't appreciating your choice of where you slept. Try picking a less harsh surface next time. Consciousness decreased.", MindColor);
        }

        private static void AddCirculation()
        {
            Add<CuMildHypotension, NetworkEffects.CuMildHypotension>("Mild hypotension", "hypotension.png",
                "Slightly decreased blood pressure.", BloodColor);
            Add<CuHypotension, NetworkEffects.CuHypotension>("Hypotension", "hypotension.png",
                "Moderately decreased blood pressure. You look pale and have clammy skin. Check your vitals.", BloodColor);
            Add<CuSevereHypotension, NetworkEffects.CuSevereHypotension>("Severe hypotension", "hypotension.png",
                "Severely decreased blood pressure, you're on the edge of fainting. Might start fibrillation, check your vitals.", BloodColor);
            Add<CuCirculatoryCollapse, NetworkEffects.CuCirculatoryCollapse>("Circulatory collapse", "hypotension.png",
                "Lethally low blood pressure. Blood is not getting to your organs. Cerebral hypoxia and death is imminent.", BloodColor);
            Add<CuMildHypoxemia, NetworkEffects.CuMildHypoxemia>("Mild hypoxemia", "oxygen.png",
                "SpO2 below 90%. Could be a sign of an underlying condition.", OxygenColor);
            Add<CuHypoxemia, NetworkEffects.CuHypoxemia>("Hypoxemia", "oxygen.png",
                "SpO2 below 75%, slowly depriving the brain of oxygen. Points to an underlying condition.", OxygenColor);
            Add<CuSevereHypoxemia, NetworkEffects.CuSevereHypoxemia>("Severe hypoxemia", "oxygen.png",
                "SpO2 below 60%, depriving most tissues of oxygen and causing arrhythmia. Possibly lethal.", OxygenColor);
            Add<CuCriticalHypoxemia, NetworkEffects.CuCriticalHypoxemia>("Critical hypoxemia", "oxygen.png",
                "SpO2 below 45%. Something in your body has gone horribly, horribly wrong.", OxygenColor);
            Add<CuCognitiveImpairment, NetworkEffects.CuCognitiveImpairment>("Cognitive impairment", "braindamage.png",
                "Mentally impaired from damage to the brain. Things don't feel right...", BrainColor);
            Add<CuNeurologicalDamage, NetworkEffects.CuNeurologicalDamage>("Neurological damage", "braindamage.png",
                "Ability to think intelligently and self-sustain is limited. Serious brain damage present.", BrainColor);
            Add<CuNeuroDeterioration, NetworkEffects.CuNeuroDeterioration>("Severe neurophysiological deterioration", "braindamage.png",
                "reality  ..  stops   making   sense", BrainColor);
            Add<CuComatose, NetworkEffects.CuComatose>("Comatose", "braindamage.png",
                "...", BrainColor);
            Add<CuArrhythmia, NetworkEffects.CuArrhythmia>("Arrhythmia", "arrythmia.png",
                "Abnormal heart rhythm, caused by severe strain to the body. May progress further if the source isn't addressed.", CriticalColor);
            Add<CuVentricularTachycardia, NetworkEffects.CuVentricularTachycardia>("Ventricular tachycardia", "arrythmia.png",
                "Severe irregular heartbeat, preventing effective blood pumping. Will progress into lethal V-fib if not treated.", CriticalColor);
            Add<CuVentricularFibrillation, NetworkEffects.CuVentricularFibrillation>("Ventricular fibrillation", "arrythmia.png",
                "Life threatening, chaotic heart rhythm. Things have gone horribly wrong.", CriticalColor);
            Add<CuCardiacArrest, NetworkEffects.CuCardiacArrest>("Cardiac arrest", "cardiacarrest.png",
                "Asystole. Cerebral hypoxia and death is soon to follow.", CriticalColor);
            Add<CuLastStand, NetworkEffects.CuLastStand>("Last stand", "lastleg.png",
                "You're not going down that easily. Something deep inside you compels you to push through.", LastStandColor);
        }

        private static void AddDrugs()
        {
            // Names and descriptions are C:U's where it has them.
            Add<CuOpiated, NetworkEffects.CuOpiated>("Opiated", "overdose.png",
                "Relaxed and calm. Your body feels numb.", OpioidColor);
            Add<CuDrugged, NetworkEffects.CuDrugged>("Drugged", "overdose.png",
                "Very relaxed and calm, but your lungs feel heavy. A little more tired than usual. This feels pretty good...", OpioidColor);
            Add<CuHighlyDrugged, NetworkEffects.CuHighlyDrugged>("Highly drugged", "overdose.png",
                "Breathing is difficult, but your mind is in euphoria. This definitely isn't healthy. If only it could last forever...", OpioidColor);
            Add<CuOpioidOverdose, NetworkEffects.CuOpioidOverdose>("Opioid overdose", "overdose.png",
                "Respiratory failure. You are experiencing a drug-filled euphoria.", CriticalColor);
            Add<CuOpioidCraving, NetworkEffects.CuOpioidCraving>("Opioid craving", "withdrawal.png",
                "You really want another shot.", OpioidColor);
            Add<CuWithdrawal, NetworkEffects.CuWithdrawal>("Withdrawal", "withdrawal.png",
                "Your body is desperate for another hit. You want to vomit... This feels really bad.", OpioidColor);
            Add<CuSevereWithdrawal, NetworkEffects.CuSevereWithdrawal>("Severe withdrawal", "withdrawal.png",
                "You are struggling to hold yourself together, shaking, desperate for any sort of relief. It feels horrible. Find opioids.", OpioidColor);
            Add<CuDyingOfWithdrawal, NetworkEffects.CuDyingOfWithdrawal>("Dying of withdrawal", "withdrawal.png",
                "Your body is failing to sustain itself without the opioids it became so reliant on. Your heart is struggling to pump blood around the body; Watch for fibrillation.", CriticalColor);
            Add<CuStimulated, NetworkEffects.CuStimulated>("Stimulated", "stimulants.png",
                "Hard stimulant drugs in the bloodstream. You feel ready to tackle anything thrown at you.", StimulantColor);
            Add<CuDrugOverdose, NetworkEffects.CuDrugOverdose>("Drug overdose", "drugoverdose.png",
                "You have overdosed on a non-opioid drug. Health complications likely. "
                + "The xTG-12 antidote halves what is in you. Against ordinary painkillers, milk helps a little.", CriticalColor);
            Add<CuEnergized, NetworkEffects.CuEnergized>("Energized", "energized.png",
                "Stamina loss and sleepiness decreased.", StimulantColor);
            // Not in C:U, apart from the stroke.
            Add<CuAdrenalineCrash, NetworkEffects.CuAdrenalineCrash>("Adrenaline crash", "adrenaline.png",
                "Your heart slows down, and everything it was hiding is back at once. You are spent.", ExertionColor);
            Add<CuObdolbosGood, NetworkEffects.CuObdolbosGood>("Obdolbos high", "stimulants.png",
                "You got lucky. Nothing hurts and nothing can stop you.", StimulantColor);
            Add<CuObdolbosBad, NetworkEffects.CuObdolbosBad>("Bad Obdolbos", "drugoverdose.png",
                "Something in that syringe does not agree with you at all.", CriticalColor);

            // C:U gives it no description at all.
            Add<CuHollow, NetworkEffects.CuHollow>("Hollow", "hollow.png", "", BrainColor);
            Add<CuSj12Chills, NetworkEffects.CuSj12Chills>("SJ12 chills", "cold.png",
                "The stim keeps your body cold for as long as it works. After that comes the heat.", ColdColor);
            Add<CuSj12Overheating, NetworkEffects.CuSj12Overheating>("SJ12 overheating", "hot.png",
                "The stim is wearing off and your body burns up. You are drenched in sweat.", HeatColor);
            Add<CuThickBlood, NetworkEffects.CuThickBlood>("Thick blood", "hypotension.png",
                "Too much coagulant in your blood. Another shot could send a clot into your lungs. Perfotoran thins it.", BleedingColor);
            Add<CuPulmonaryEmbolism, NetworkEffects.CuPulmonaryEmbolism>("Pulmonary embolism", "pulmonaryembolism.png",
                "A large blood clot has broken off and lodged itself in the lungs, blocking an artery, causing rapid damage to the "
                + "thorax. Lower your blood viscosity with Perfotoran.", CriticalColor);
            Add<CuStroke, NetworkEffects.CuStroke>("Stroke", "braindamage.png",
                "A clot has reached your brain. Your head is splitting and your hands do not obey.", CriticalColor);
            Add<CuSj6Craving, NetworkEffects.CuSj6Craving>("SJ6 craving", "withdrawal.png",
                "You really want another shot of SJ6. The xTG-12 antidote weakens the addiction.", StimulantColor);
            Add<CuSj6Withdrawal, NetworkEffects.CuSj6Withdrawal>("SJ6 withdrawal", "withdrawal.png",
                "Your body forgot how to keep going without SJ6. You are exhausted, and every step costs more. "
                + "The xTG-12 antidote weakens the addiction.", StimulantColor);
            Add<CuInternalBleeding, NetworkEffects.CuInternalBleeding>("Internal bleeding", "internalbleed.png",
                "Blood is pooling inside cavities it shouldn't be in. Zagustin stops it.", BleedingColor);
            Add<CuInternalBleeding2, NetworkEffects.CuInternalBleeding2>("Internal bleeding", "internalbleed.png",
                "Blood is pooling inside cavities it shouldn't be in. You feel it coming up. Zagustin stops it.", BleedingColor);
            Add<CuInternalBleeding3, NetworkEffects.CuInternalBleeding3>("Severe internal bleeding", "internalbleed.png",
                "Blood is pooling inside cavities it shouldn't be in, a lot of it. Find Zagustin.", BleedingColor);
            Add<CuInternalBleeding4, NetworkEffects.CuInternalBleeding4>("Massive internal bleeding", "internalbleed.png",
                "You are bleeding out on the inside. Find Zagustin now.", CriticalColor);
            Add<CuShock, NetworkEffects.CuShock>("Shock", "shock.png",
                "Going into shock from agony.", CriticalColor);
            Add<CuTachycardia, NetworkEffects.CuTachycardia>("Tachycardia", "tachycardia.png",
                "Your heart rate feels abnormally high.", BloodColor);
            Add<CuTachycardia2, NetworkEffects.CuTachycardia2>("Severe tachycardia", "tachycardia.png",
                "Your heart is hammering against your ribs.", BloodColor);
            Add<CuTachycardia3, NetworkEffects.CuTachycardia3>("Extreme tachycardia", "tachycardia.png",
                "Your heart is beating far too fast to keep this up.", CriticalColor);
            Add<CuBradycardia, NetworkEffects.CuBradycardia>("Bradycardia", "bradycardia.png",
                "Your heart rate feels abnormally low.", BloodColor);
            Add<CuBradycardia2, NetworkEffects.CuBradycardia2>("Severe bradycardia", "bradycardia.png",
                "Your heart barely beats.", CriticalColor);
            Add<CuMildHypoventilation, NetworkEffects.CuMildHypoventilation>("Mild hypoventilation", "hypoventilation.png",
                "Lowered respiratory rate.", OxygenColor);
            Add<CuHypoventilation, NetworkEffects.CuHypoventilation>("Hypoventilation", "hypoventilation.png",
                "Highly lowered respiratory rate, slowly lowering blood oxygen concentration.", OxygenColor);
            Add<CuRespiratoryArrest, NetworkEffects.CuRespiratoryArrest>("Respiratory arrest", "cantbreathe.png",
                "Suffocating! Loss of consciousness and death imminent.", CriticalColor);
            Add<CuNeuronSickness, NetworkEffects.CuNeuronSickness>("Rapid neuron regeneration sickness", "rnrs.png",
                "Neural shock caused by a sudden and rapid regeneration of brain tissue. While you'll adjust after some time, you might not want to take another dose for now.", BrainColor);
            Add<CuHalfBlind, NetworkEffects.CuHalfBlind>("Half-blind", IconOr("halfblind.png", "rippedeye.png"),
                "One of your eyes is gone, and half of your view with it. Don't lose the other one.", CriticalColor);
            Add<CuBlind, NetworkEffects.CuBlind>("Blind", "rippedeye.png",
                "Both of your eyes are gone. You can only get by using feel and sound.", CriticalColor);
            Add<CuVomiting, NetworkEffects.CuVomiting>("Vomiting", "sick.png",
                "It is coming up and there is nothing you can do about it.", SicknessColor);
        }

        private static void AddMetabolism()
        {
            Add<CuFull, NetworkEffects.CuFull>("Full", "hunger.png",
                "Pleasantly full. A good meal does wonders.", HappinessColor);
            Add<CuStuffed, NetworkEffects.CuStuffed>("Stuffed", "hunger.png",
                "Not one more bite. Anything else will make you sick.", HappinessColor);

            Add<CuWellHydrated, NetworkEffects.CuWellHydrated>("Slightly overhydrated", "overhydrated.png",
                "You drank a little more than you needed.", ThirstColor);
            Add<CuOverhydrated, NetworkEffects.CuOverhydrated>("Overhydrated", "overhydrated.png",
                "Far too much water. Stop drinking for a while.", ThirstColor);
            Add<CuWaterIntoxication, NetworkEffects.CuWaterIntoxication>("Water intoxication", "overhydrated.png",
                "Your head is splitting and your brain is swelling. Do not drink anything.",
                ThirstColor, health: 0.05f);

            Add<CuSlim, NetworkEffects.CuSlim>("Slim", "underweight.png",
                "You have lost some weight.", HungerColor);
            Add<CuUnderweight, NetworkEffects.CuUnderweight>("Underweight", "underweight.png",
                "Your ribs are showing. You need proper meals.", HungerColor);
            Add<CuVeryUnderweight, NetworkEffects.CuVeryUnderweight>("Very underweight", "underweight.png",
                "Weak and bony. Your muscles are wasting away.", HungerColor, energy: 0.02f);
            Add<CuEmaciated, NetworkEffects.CuEmaciated>("Emaciated", "underweight.png",
                "Skin and bones. Your body is eating itself.", HungerColor, energy: 0.05f);
            Add<CuChubby, NetworkEffects.CuChubby>("Chubby", "overweight.png",
                "You have put on some weight. A little warmer, too.", HungerColor);
            Add<CuOverweight, NetworkEffects.CuOverweight>("Overweight", "overweight.png",
                "Carrying more than you should. Running is harder.", HungerColor);
            Add<CuVeryOverweight, NetworkEffects.CuVeryOverweight>("Very overweight", "overweight.png",
                "Every step is work.", HungerColor, energy: 0.02f);
            Add<CuObese, NetworkEffects.CuObese>("Obese", "overweight.png",
                "Your heart struggles to keep up with your size.", HungerColor, energy: 0.05f);

            Add<CuAdrenaline, NetworkEffects.CuAdrenaline>("Adrenaline", "adrenaline.png",
                "Fight or flight. You feel your wounds less, for now.", ExertionColor);
            Add<CuAdrenalineRush, NetworkEffects.CuAdrenalineRush>("Adrenaline rush", "adrenaline.png",
                "Your heart is pounding. The pain will come later.", ExertionColor);
        }

        private static void Add<TActive, TNetwork>(string displayName, string iconFile, string description, Color color,
            float health = 0f, float energy = 0f, float hydration = 0f)
            where TActive : ActiveHealthController.Effect
            where TNetwork : NetworkHealthController.Effect
        {
            Catalog[typeof(TActive)] = new CuEffectInfo
            {
                DisplayName = displayName,
                IconFile = iconFile,
                Description = description,
                Color = color,
                HealthPerSecond = health,
                EnergyPerSecond = energy,
                HydrationPerSecond = hydration,
                NetworkType = typeof(TNetwork)
            };
        }

        /// <summary>The second one while the first is not in the icon folder.</summary>
        private static string IconOr(string file, string otherwise)
        {
            string folder = Path.GetDirectoryName(typeof(CuEffectCatalog).Assembly.Location) ?? string.Empty;
            return File.Exists(Path.Combine(folder, IconFolder, file)) ? file : otherwise;
        }

        /// <summary>Null for anything that is not one of this mod's effects.</summary>
        internal static CuEffectInfo InfoFor(Type effectType)
        {
            return Catalog.TryGetValue(effectType, out CuEffectInfo info) ? info : null;
        }

        internal static EffectOptions OptionsFor(Type effectType)
        {
            if (!Catalog.TryGetValue(effectType, out CuEffectInfo info))
            {
                // Should never happen for our own assembly - keep it loud but harmless.
                return new EffectOptions
                {
                    DisplayName = effectType.Name,
                    DelayTime = 0f,
                    WorkTime = float.PositiveInfinity,
                    ResidueTime = 0f,
                    RemoveOnBodyPartDestroyed = false,
                    PersistAcrossRaids = false
                };
            }

            bool hasRates = info.HealthPerSecond > 0f || info.EnergyPerSecond > 0f || info.HydrationPerSecond > 0f;

            var options = new EffectOptions
            {
                DisplayName = info.DisplayName,
                IconFilePath = IconFolder + info.IconFile,
                NameColor = info.Color,
                Description = info.Description,
                DescriptionColor = new Color(0.72f, 0.74f, 0.78f),
                DelayTime = 0f,
                WorkTime = float.PositiveInfinity,
                ResidueTime = 0f,
                RemoveOnBodyPartDestroyed = false,
                PersistAcrossRaids = false,
                NetworkEffectType = info.NetworkType
            };

            if (hasRates)
            {
                // 1 = degradation: positive HealthRegenPerSecond becomes damage per second.
                options.EffectKind = 1f;
                options.HealthRegenPerSecond = info.HealthPerSecond;
                options.EnergyDrainPerSecond = info.EnergyPerSecond;
                options.HydrationDrainPerSecond = info.HydrationPerSecond;
            }

            return options;
        }
    }
}
