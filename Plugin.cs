using System;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using CasualtiesUnescaped.Effects;
using CasualtiesUnescaped.Patches;
using EFTEffectManager;
using HarmonyLib;
using Il2CppInterop.Runtime.Injection;

namespace CasualtiesUnescaped
{
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    [BepInDependency(EffectManagerGuid)]
    [BepInDependency(CuVitalsSystem.WinterOutbreakGuid, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(SmokerHook.Guid, BepInDependency.DependencyFlags.SoftDependency)]
    public sealed class CasualtiesUnescapedPlugin : BasePlugin
    {
        internal const string PluginGuid = "com.harmonyzt.casualtiesunescaped";
        internal const string PluginName = "Casualties Unescaped";
        internal const string PluginVersion = "1.1.2";

        private const string EffectManagerGuid = "com.eft.effectmanager";

        private CuConfig _config;
        private CuVitalsSystem _vitals;
        private Harmony _harmony;
        private CuSoundtrack _soundtrack;

        /// <summary>The active vitals loop, for the runner and the Harmony patches that report raid events.</summary>
        internal static CuVitalsSystem Vitals { get; private set; }

        /// <summary>Null when the soundtrack could not start; everything else still works.</summary>
        internal static CuSoundtrack Soundtrack { get; private set; }

        /// <summary>Null when the screen effects could not start; everything else still works.</summary>
        internal static CuScreenFx ScreenFx { get; private set; }

        internal static CuSleepHud SleepHud { get; private set; }

        internal static CuMuffle Muffle { get; private set; }

        internal static CuLastStandScreen LastStandScreen { get; private set; }

        internal static CuIconBackgrounds IconBackgrounds { get; private set; }

        /// <summary>The "+15" behind energy and hydration. Null when it could not start.</summary>
        internal static CuOverfill Overfill { get; private set; }

        /// <summary>Temperature and blood pressure on the health screen. Null when it could not start.</summary>
        internal static CuHealthReadout HealthReadout { get; private set; }

        /// <summary>The row of moodles at the bottom of the raid screen. Null when it could not start.</summary>
        internal static CuMoodleHud MoodleHud { get; private set; }

        /// <summary>Garbles the game's own text while the brain is damaged. Null when it could not start.</summary>
        internal static CuTextScramble TextScramble { get; private set; }

        internal static CuConfig Settings { get; private set; }

        internal static ManualLogSource LogSource { get; private set; }

        public override void Load()
        {
            LogSource = Log;
            _config = new CuConfig(Config);
            Settings = _config;

            try
            {
                EffectsManager.Init();

                var registrations = EffectsManager.RegisterEffectsFrom(
                    typeof(CasualtiesUnescapedPlugin).Assembly,
                    CuEffectCatalog.OptionsFor);

                _vitals = new CuVitalsSystem(_config, registrations, Log,
                    () => InstallPatch(typeof(ItemViewIconPatch)) & InstallPatch(typeof(PlainIconPatch))
                          & InstallPatch(typeof(DraggedItemPatch)) & InstallPatch(typeof(DraggedIconPatch)) & InstallPatch(typeof(ItemPreviewPatch)) & InstallPatch(typeof(HealthTabPatch)));
                EffectsManager.OnHit += _vitals.OnHit;

                if (!ClassInjector.IsTypeRegisteredInIl2Cpp<CuRunner>())
                {
                    ClassInjector.RegisterTypeInIl2Cpp<CuRunner>();
                }

                if (!ClassInjector.IsTypeRegisteredInIl2Cpp<CuImpact>())
                {
                    ClassInjector.RegisterTypeInIl2Cpp<CuImpact>();
                }

                Vitals = _vitals;
                _soundtrack = new CuSoundtrack(_config, Log);
                Soundtrack = _soundtrack;
                IconBackgrounds = new CuIconBackgrounds(_config, Log);
                ScreenFx = new CuScreenFx(Log);
                SleepHud = new CuSleepHud(Log);
                Muffle = new CuMuffle();
                LastStandScreen = new CuLastStandScreen(Log);
                Overfill = new CuOverfill();
                HealthReadout = new CuHealthReadout();
                MoodleHud = new CuMoodleHud(_config, Log);
                TextScramble = new CuTextScramble(_config, Log, () => InstallPatch(typeof(TextPatch)));
                AddComponent<CuRunner>();

                if (CuVitalsSystem.IsWinterOutbreakLoaded())
                {
                    Log.LogInfo($"{PluginName}: Winter Outbreak detected - Auto mode will share EFT's body temperature.");
                }

                Log.LogInfo($"{PluginName}: registered {registrations.Count} CU effects.");
            }
            catch (Exception exception)
            {
                Log.LogError($"{PluginName}: could not install the vitals layer: {exception}");
                Shutdown();
                return;
            }

            _harmony = new Harmony(PluginGuid);
            InstallPatch(typeof(GunshotPatch));
            InstallPatch(typeof(ExplosionPatch));
            InstallPatch(typeof(RocketExplosionPatch));
            InstallPatch(typeof(EnergyPatch));
            InstallPatch(typeof(HydrationPatch));
            InstallPatch(typeof(DrainPatch));
            bool foodProgress = InstallPatch(typeof(FoodProgressPatch));
            bool foodEnd = InstallPatch(typeof(FoodEndPatch));
            FoodHook.Start(foodProgress && foodEnd);
            InstallPatch(typeof(MedkitDrugPatch));
            InstallPatch(typeof(IconBackgroundPatch));
            InstallPatch(typeof(HealthPanelCriticalPatch));
            InstallPatch(typeof(SideScreenPatch));
            InstallPatch(typeof(OverfillPatch));
            InstallPatch(typeof(GlassStayPatch));
            InstallPatch(typeof(WirePatch));
            InstallPatch(typeof(ArmorHitPatch));
            InstallPatch(typeof(SleepCommandPatch));
            InstallPatch(typeof(SleepAxesPatch));
            InstallPatch(typeof(SleepLocalDeathPatch));
            InstallPatch(typeof(SleepDeathPatch));
            InstallPatch(typeof(BleedDamagePatch));
            InstallPatch(typeof(TrucePatch));

            SmokerHook.Install(_harmony);

            CuFall.HookReady = InstallPatch(typeof(FallDamagePatch));

            CuDying.HooksReady = InstallPatch(typeof(RaidEndPatch)) && InstallPatch(typeof(KillPatch));
            if (Coop.CuCoop.FikaLoaded)
            {
                Log.LogInfo($"{PluginName}: Fika detected. Everyone, a headless host too, needs this mod and its Fika add-on.");
            }
        }

        private bool InstallPatch(Type patchType)
        {
            try
            {
                _harmony.CreateClassProcessor(patchType).Patch();
                return true;
            }
            catch (Exception exception)
            {
                Log.LogWarning($"{PluginName}: could not install {patchType.Name}: {exception}");
                return false;
            }
        }

        public override bool Unload()
        {
            Shutdown();
            _harmony?.UnpatchSelf();
            _harmony = null;
            return true;
        }

        private void Shutdown()
        {
            // whoever is dying right now dies.
            _vitals?.AbandonDying();
            LastStandScreen?.End();
            LastStandScreen = null;
            CuUnchippedSwitch.Dispose();
            Coop.CuCoop.Disconnect();
            Vitals = null;
            Soundtrack = null;
            TextScramble?.Dispose();
            TextScramble = null;
            MoodleHud?.Dispose();
            MoodleHud = null;
            IconBackgrounds = null;
            Overfill?.Dispose();
            Overfill = null;
            HealthReadout?.Dispose();
            HealthReadout = null;
            ScreenFx?.Dispose();
            ScreenFx = null;
            SleepHud?.Dispose();
            SleepHud = null;
            Muffle?.Dispose();
            Muffle = null;
            _soundtrack?.Dispose();
            _soundtrack = null;
            if (_vitals == null)
            {
                return;
            }

            EffectsManager.OnHit -= _vitals.OnHit;
            _vitals.Dispose();
            _vitals = null;
        }
    }
}
