using System;
using CasualtiesUnescaped.Coop;
using UnityEngine;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// Drives the vitals loop and the soundtrack. IL2CPP plugins are not MonoBehaviours, so
    /// they have no Update of their own.
    /// </summary>
    public sealed class CuRunner : MonoBehaviour
    {
        private const float ErrorLogInterval = 10f;

        /// <summary>How little you hear while your ears ring, on the scale of brain health.</summary>
        private const float RingingEars = 14f;

        private float _nextErrorLog;

        /// <summary>For coroutines. Null until the first frame.</summary>
        internal static CuRunner Instance { get; private set; }

        private void Update()
        {
            Instance = this;
            try
            {
                CuCoop.Tick();
            }
            catch (Exception exception)
            {
                CuCoop.Fail(exception);
            }

            try
            {
                CasualtiesUnescapedPlugin.Vitals?.Update();
            }
            catch (Exception exception)
            {
                LogError("vitals update", exception);
                CasualtiesUnescapedPlugin.Vitals?.EmergencyWake();
            }

            CuHunters.Tick(CasualtiesUnescapedPlugin.Vitals, CasualtiesUnescapedPlugin.Settings);

            try
            {
                CasualtiesUnescapedPlugin.Soundtrack?.Tick(CasualtiesUnescapedPlugin.Vitals);
            }
            catch (Exception exception)
            {
                LogError("soundtrack", exception);
            }

            try
            {
                TickScreenFx();
            }
            catch (Exception exception)
            {
                LogError("screen effects", exception);
            }

            try
            {
                CasualtiesUnescapedPlugin.LastStandScreen?.Tick(CasualtiesUnescapedPlugin.Vitals?.IsTracking == true);
            }
            catch (Exception exception)
            {
                LogError("last stand screen", exception);
                CasualtiesUnescapedPlugin.LastStandScreen?.End();
            }

            try
            {
                TickSleep();
            }
            catch (Exception exception)
            {
                LogError("sleep screen", exception);
            }

            try
            {
                CasualtiesUnescapedPlugin.MoodleHud?.Tick(CasualtiesUnescapedPlugin.Vitals);
            }
            catch (Exception exception)
            {
                LogError("moodle row", exception);
                CasualtiesUnescapedPlugin.MoodleHud?.Fail();
            }

            try
            {
                CasualtiesUnescapedPlugin.TextScramble?.Tick(CasualtiesUnescapedPlugin.Vitals);
            }
            catch (Exception exception)
            {
                CasualtiesUnescapedPlugin.TextScramble?.Fail(exception);
            }
        }

        private void LateUpdate()
        {
            try
            {
                CasualtiesUnescapedPlugin.Vitals?.LateUpdate();
            }
            catch (Exception exception)
            {
                LogError("limp body view", exception);
            }

            CuCoop.LateTick();
        }

        private static void TickSleep()
        {
            CuVitalsSystem system = CasualtiesUnescapedPlugin.Vitals;
            bool inRaid = system != null && system.IsTracking;
            CuConsciousness mind = system?.Consciousness;

            bool dying = inRaid && system.Dying.IsDying;
            bool lastStand = inRaid && system.Dying.IsLastStand;
            CuBlood blood = system?.Vitals.Blood;

            // C:U's own screen shows no text; these are the names of its two moodles, and its dying mark.
            CasualtiesUnescapedPlugin.SleepHud?.Tick(inRaid && !lastStand, inRaid && mind.Out, !inRaid ? 0f : dying ? blood.Brain : system.Vitals.Fatigue,
                inRaid ? system.Dying.ShownHeartRate : 70f,
                dying ? (CuKillCheck.GodMode ? "! (god mode is on, you cannot die)" : "!") : inRaid && mind.Sleeping ? "Sleeping" : "Unconscious", dying);
            float ears = inRaid && system.Fits.Enabled && !dying && !lastStand ? blood.Brain : 100f;
            CasualtiesUnescapedPlugin.Muffle?.Tick(inRaid ? mind.Level : 100f,
                Mathf.Lerp(ears, Mathf.Min(ears, RingingEars), inRaid ? Mathf.Max(system.Fits.Deafness, system.Fall.Deafness) : 0f));
        }

        private static void TickScreenFx()
        {
            CuVitalsSystem system = CasualtiesUnescapedPlugin.Vitals;
            bool inRaid = system != null && system.IsTracking;

            // C:U mood runs from 0 to -100.
            float mood = inRaid ? -100f * system.Vitals.Misery : 0f;
            CuScreenFx screenFx = CasualtiesUnescapedPlugin.ScreenFx;
            if (screenFx == null)
            {
                return;
            }

            screenFx.Temperature = inRaid ? system.Vitals.Temperature : 37f;
            screenFx.Sickness = inRaid ? system.Vitals.Sickness : 0f;
            screenFx.Consciousness = inRaid ? system.Consciousness.Level : 100f;
            CuAlcohol alcohol = system?.Vitals.Alcohol;
            screenFx.EyeBlur = inRaid ? Mathf.Max(system.EyeDebris.Blur, alcohol.Blur, system.Vitals.Smoking.Blur) : 0f;
            screenFx.Blink = inRaid ? Mathf.Max(system.EyeDebris.Blink, alcohol.Squint) : 0f;
            screenFx.DoubleVision = inRaid ? alcohol.DoubleVision : 0f;
            screenFx.Sleep = inRaid && system.ScreenDark ? 1f : 0f;
            screenFx.Mirror = inRaid && system.Fits.Mirrored;
            CuDrugs drugs = system?.Vitals.Drugs;
            screenFx.Opioid = inRaid ? drugs.Opioid : 0f;
            screenFx.Hollow = inRaid && system.Hollow.Active;
            screenFx.Stimulated = inRaid && drugs.HardStimulants;

            // Your picture stays your own while dying and in a last stand: those have their own looks.
            screenFx.Brain = inRaid && !system.Dying.IsDying && !system.Dying.IsLastStand ? system.Fits.SeenBrain : 100f;
            screenFx.Blind = inRaid && system.Vitals.Regrowth.EyesGone;
            screenFx.LostEye = inRaid ? system.Vitals.Regrowth.LostEye : 0;
            screenFx.BlindRange = CasualtiesUnescapedPlugin.Settings.BlindRange.Value;
            screenFx.Dirt = inRaid ? system.LensDirt * CasualtiesUnescapedPlugin.Settings.LensDirt.Value : 0f;
            screenFx.LowMoodStart = CasualtiesUnescapedPlugin.Settings.LowMoodStart.Value;
            screenFx.BrainVision = CasualtiesUnescapedPlugin.Settings.BrainVision.Value;
            screenFx.Tick(inRaid, inRaid ? system.Vitals.Pain : 0f, mood, CasualtiesUnescapedPlugin.Settings.ScreenEffectStrength.Value);
        }

        private void LogError(string what, Exception exception)
        {
            // Never spam the log every frame.
            if (Time.unscaledTime < _nextErrorLog)
            {
                return;
            }

            _nextErrorLog = Time.unscaledTime + ErrorLogInterval;
            CasualtiesUnescapedPlugin.LogSource?.LogError($"Casualties Unescaped: {what} failed: {exception}");
        }
    }
}
