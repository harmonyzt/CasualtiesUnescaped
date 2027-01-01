using System;
using System.Collections.Generic;
using EFT.HealthSystem;
using EFT.UI;
using EFTEffectManager;
using UnityEngine;

namespace CasualtiesUnescaped.Effects
{
    internal enum CuSeverityMode
    {
        Off,
        CriticalOnly,
        All
    }

    /// <summary>
    /// Plays EFTEffectManager's severity animation of a moodle that got worse, on Tarkov's HUD icons and only while
    /// this mod's own row is off. The row has C:U's warning instead. The mod asks for the animations
    /// itself instead of using <c>EffectOptions.Severity</c>, because EMF would also announce a
    /// tier you are recovering into.
    /// </summary>
    internal sealed class CuSeverity
    {
        /// <summary>A value hovering around a threshold must not replay the animation all the time.</summary>
        private const float RepeatDelay = 45f;

        private const float SearchInterval = 1f;

        private enum Style
        {
            /// <summary>Yellow beam, once.</summary>
            Mild,

            /// <summary>Red beam and icon jump, once.</summary>
            Critical,

            /// <summary>Red beam and icon jump for as long as the effect lasts.</summary>
            CriticalLoop
        }

        private static readonly Dictionary<Type, Style> Styles = new Dictionary<Type, Style>
        {
            // You are dying from it.
            [typeof(CuFreezingToDeath)] = Style.CriticalLoop,
            [typeof(CuHeatstroke)] = Style.CriticalLoop,
            [typeof(CuStarving)] = Style.CriticalLoop,
            [typeof(CuDesiccated)] = Style.CriticalLoop,
            [typeof(CuCatastrophicBleeding)] = Style.CriticalLoop,
            [typeof(CuLifeThreateningInfection)] = Style.CriticalLoop,
            [typeof(CuSepticShock)] = Style.CriticalLoop,
            [typeof(CuLungFailure)] = Style.CriticalLoop,
            [typeof(CuWaterIntoxication)] = Style.CriticalLoop,
            [typeof(CuCirculatoryCollapse)] = Style.CriticalLoop,
            [typeof(CuCriticalHypoxemia)] = Style.CriticalLoop,
            [typeof(CuVentricularFibrillation)] = Style.CriticalLoop,
            [typeof(CuCardiacArrest)] = Style.CriticalLoop,

            [typeof(CuOpioidOverdose)] = Style.CriticalLoop,
            [typeof(CuDyingOfWithdrawal)] = Style.CriticalLoop,
            [typeof(CuDrugOverdose)] = Style.CriticalLoop,
            [typeof(CuStroke)] = Style.CriticalLoop,
            [typeof(CuPulmonaryEmbolism)] = Style.CriticalLoop,
            [typeof(CuRespiratoryArrest)] = Style.CriticalLoop,
            [typeof(CuInternalBleeding4)] = Style.CriticalLoop,
            [typeof(CuArterialBleeding)] = Style.CriticalLoop,
            [typeof(CuBrainBleed)] = Style.CriticalLoop,

            // Not deadly by itself, but whoever is after you is.
            [typeof(CuFocused)] = Style.CriticalLoop,

            // Worst tier, but it will not kill you by itself.
            [typeof(CuInternalBleeding3)] = Style.Critical,
            [typeof(CuShock)] = Style.Critical,
            [typeof(CuTachycardia3)] = Style.Critical,
            [typeof(CuBradycardia2)] = Style.Critical,
            [typeof(CuAgony)] = Style.Critical,
            [typeof(CuMiserable)] = Style.Critical,
            [typeof(CuShellShocked)] = Style.Critical,
            [typeof(CuTotallyExhausted)] = Style.Critical,
            [typeof(CuHalfAsleep)] = Style.Critical,
            [typeof(CuGrosslySick)] = Style.Critical,
            [typeof(CuHemothorax)] = Style.Critical,
            [typeof(CuConcussed)] = Style.Critical,
            [typeof(CuAmputated)] = Style.Critical,
            [typeof(CuBlind)] = Style.Critical,
            [typeof(CuHalfBlind)] = Style.Critical,
            [typeof(CuBrokenSpine)] = Style.Critical,
            [typeof(CuFainting)] = Style.Critical,
            [typeof(CuIncapacitated)] = Style.Critical,
            [typeof(CuUnconscious)] = Style.Critical,
            [typeof(CuSevereHypotension)] = Style.Critical,
            [typeof(CuSevereHypoxemia)] = Style.Critical,
            [typeof(CuVentricularTachycardia)] = Style.Critical,
            [typeof(CuNeuroDeterioration)] = Style.Critical,
            [typeof(CuComatose)] = Style.Critical,
            [typeof(CuArmorTrauma3)] = Style.Critical,
            [typeof(CuAlcoholPoisoning)] = Style.Critical,
            [typeof(CuNicotinePoisoning)] = Style.Critical,

            // Getting worrying.
            [typeof(CuHighlyDrugged)] = Style.Mild,
            [typeof(CuSevereWithdrawal)] = Style.Mild,
            [typeof(CuThickBlood)] = Style.Mild,
            [typeof(CuSj6Withdrawal)] = Style.Mild,
            [typeof(CuAdrenalineCrash)] = Style.Mild,
            [typeof(CuInternalBleeding2)] = Style.Mild,
            [typeof(CuHypoventilation)] = Style.Mild,
            [typeof(CuHypothermia)] = Style.Mild,
            [typeof(CuOverhydrated)] = Style.Mild,
            [typeof(CuVeryUnderweight)] = Style.Mild,
            [typeof(CuVeryOverweight)] = Style.Mild,
            [typeof(CuHyperthermia)] = Style.Mild,
            [typeof(CuTraumatized)] = Style.Mild,
            [typeof(CuDepressed)] = Style.Mild,
            [typeof(CuVeryHungry)] = Style.Mild,
            [typeof(CuParched)] = Style.Mild,
            [typeof(CuVeryTired)] = Style.Mild,
            [typeof(CuSeverePain)] = Style.Mild,
            [typeof(CuHeavyBleeding)] = Style.Mild,
            [typeof(CuSevereInfection)] = Style.Mild,
            [typeof(CuSepsis)] = Style.Mild,
            [typeof(CuSevereSepsis)] = Style.Mild,
            [typeof(CuHighlyExerted)] = Style.Mild,
            [typeof(CuSick)] = Style.Mild,
            [typeof(CuSevereHearingLoss)] = Style.Mild,
            [typeof(CuFracturedBone)] = Style.Mild,
            [typeof(CuBrokenRibs)] = Style.Mild,
            [typeof(CuSplittingHeadache)] = Style.Mild,
            [typeof(CuVeryConfused)] = Style.Mild,
            [typeof(CuHypotension)] = Style.Mild,
            [typeof(CuHypoxemia)] = Style.Mild,
            [typeof(CuNeurologicalDamage)] = Style.Mild,
            [typeof(CuArrhythmia)] = Style.Mild,
            [typeof(CuEyeDebris3)] = Style.Mild,
            [typeof(CuArmorTrauma2)] = Style.Mild,
            [typeof(CuWasted)] = Style.Mild
        };

        private readonly Dictionary<Type, float> _lastPlayed = new Dictionary<Type, float>();

        /// <summary>Mild ones that came while the health panel was closed. They play once it is back.</summary>
        private readonly Dictionary<Type, IHealthEffect> _held = new Dictionary<Type, IHealthEffect>();

        private readonly List<Type> _heldTypes = new List<Type>();

        /// <summary>The deadly ones that are up right now.</summary>
        private readonly Dictionary<Type, IHealthEffect> _looping = new Dictionary<Type, IHealthEffect>();

        private CharacterHealthPanel _panel;
        private float _nextSearch;
        private bool _rowShows;

        /// <summary>True while a deadly moodle is up that EFTEffectManager was not told about.</summary>
        internal bool HoldsPanel => _rowShows && _looping.Count > 0;

        private static bool RowShows => CasualtiesUnescapedPlugin.MoodleHud?.Showing == true;

        internal void Reset()
        {
            _lastPlayed.Clear();
            _held.Clear();
            _looping.Clear();
            _rowShows = false;
            _panel = null;
            _nextSearch = 0f;
        }

        /// <summary>Call after an effect was removed.</summary>
        internal void Forget(Type effectType)
        {
            _held.Remove(effectType);
            _looping.Remove(effectType);
        }

        /// <summary>Plays what had to wait for the health panel.</summary>
        internal void Tick(bool inventoryOpen)
        {
            HandOver();
            if (_held.Count == 0 || !PanelReady(inventoryOpen))
            {
                return;
            }

            _heldTypes.Clear();
            _heldTypes.AddRange(_held.Keys);
            foreach (Type type in _heldTypes)
            {
                IHealthEffect effect = _held[type];
                _held.Remove(type);
                EffectSeverityHud.Announce(effect, EffectSeverity.Mild);
            }
        }

        /// <summary>The row was switched on or off, or broke: the running loops move to the other side.</summary>
        private void HandOver()
        {
            bool rowShows = RowShows;
            if (rowShows == _rowShows)
            {
                return;
            }

            _rowShows = rowShows;
            if (rowShows)
            {
                _held.Clear();
            }

            foreach (IHealthEffect effect in _looping.Values)
            {
                if (rowShows)
                {
                    EffectSeverityHud.StopLoop(effect);
                }
                else if (effect.Active)
                {
                    EffectSeverityHud.StartLoop(effect);
                }
            }
        }

        /// <summary>Brings Tarkov's body figure up when it hides by itself, as EFTEffectManager does.</summary>
        private void PullPanelUp(bool critical, bool inventoryOpen)
        {
            if (!PanelReady(inventoryOpen) || _panel == null || !_panel.AutoHide)
            {
                return;
            }

            if (critical)
            {
                _panel.AnimatedShow(false);
            }
            else if (!_panel.AnyCriticalEffects)
            {
                _panel.AnimatedShow(true);
            }
        }

        /// <summary>
        /// For a mild animation EMF asks the game's health panel whether it shows anything critical. The panel
        /// has no health controller while it is closed (inventory, looting), and the game then throws.
        /// </summary>
        private bool PanelReady(bool inventoryOpen)
        {
            if (inventoryOpen)
            {
                return false;
            }

            if (_panel == null && Time.unscaledTime >= _nextSearch)
            {
                _nextSearch = Time.unscaledTime + SearchInterval;
                _panel = UnityEngine.Object.FindObjectOfType<CharacterHealthPanel>(true);
            }

            return _panel == null || _panel._healthController != null;
        }

        /// <summary>Call right after an effect was added. <paramref name="worse"/> is false while recovering.</summary>
        internal void Announce(Type effectType, IHealthEffect effect, bool worse, CuSeverityMode mode, bool inventoryOpen)
        {
            if (CuUnchipped.Hides(effectType.Name))
            {
                return;
            }

            if (effect == null || mode == CuSeverityMode.Off || !Styles.TryGetValue(effectType, out Style style))
            {
                return;
            }

            if (style == Style.CriticalLoop)
            {
                _looping[effectType] = effect;
                if (RowShows)
                {
                    // The row gives its own warning.
                    PullPanelUp(true, inventoryOpen);
                    return;
                }

                // EMF ends the loop when the effect is removed.
                EffectSeverityHud.StartLoop(effect);
                return;
            }

            if (!worse || (style == Style.Mild && mode == CuSeverityMode.CriticalOnly))
            {
                return;
            }

            float now = Time.time;
            if (_lastPlayed.TryGetValue(effectType, out float last) && now - last < RepeatDelay)
            {
                return;
            }

            _lastPlayed[effectType] = now;
            if (RowShows)
            {
                PullPanelUp(style == Style.Critical, inventoryOpen);
                return;
            }

            if (style == Style.Mild && !PanelReady(inventoryOpen))
            {
                _held[effectType] = effect;
                return;
            }

            EffectSeverityHud.Announce(effect, style == Style.Critical ? EffectSeverity.Critical : EffectSeverity.Mild);
        }
    }
}
