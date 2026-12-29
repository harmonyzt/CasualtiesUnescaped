using System;
using UnityEngine;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// C:U's Vomiter. There blood comes up from internal bleeding alone, here it is the blood in your lungs.
    /// </summary>
    internal sealed class CuVomit
    {
        private const float FoodAt = 90f;
        internal const float BuildUpSeconds = 5f;
        private const float RecoverSeconds = 3f;
        private const float MaxExtraPause = 30f;

        private float _food;
        private float _buildUp = -1f;
        private float _recover;
        private float _pause;
        private float _power;
        private bool _isBlood;
        private bool _lastWasBlood;
        private bool _wanted;
        private bool _urgent;

        internal bool Active => _buildUp >= 0f || _recover > 0f;

        /// <summary>True from the warning sound until it comes out.</summary>
        internal bool BuildingUp => _buildUp >= 0f;

        /// <summary>0 when it starts to build up, 1 when it comes out.</summary>
        internal float Progress => Mathf.Clamp01(_buildUp / BuildUpSeconds);

        /// <summary>Blood instead of food, this time.</summary>
        internal bool IsBlood => _isBlood;

        /// <summary>You nearly black out while it builds up.</summary>
        internal float ConsciousnessCap => _buildUp < 0f ? 100f : Mathf.Max(35f, 100f - _buildUp * (_isBlood ? 10f : 13.5f));

        internal void Reset()
        {
            _food = _recover = _pause = _power = 0f;
            _buildUp = -1f;
            _isBlood = _lastWasBlood = _wanted = _urgent = false;
        }

        /// <summary>Passed out or dying: whatever was coming up stays down. The pause and the counters stay.</summary>
        internal void Stop()
        {
            _buildUp = -1f;
            _recover = 0f;
            _power = 0f;
            _urgent = false;
        }

        /// <summary>Makes you vomit as soon as the pause allows. Another cause during the build-up makes it worse, as in C:U.</summary>
        internal void Start()
        {
            if (_buildUp >= 0f && !_isBlood)
            {
                _power += 1f / (_power + 1f);
                return;
            }

            _wanted = true;
        }

        /// <summary>Makes you vomit food now, whatever the pause says.</summary>
        internal void StartNow()
        {
            if (_buildUp < 0f || _isBlood)
            {
                _urgent = true;
            }
        }

        /// <summary>Call every frame while alive, awake and not dying. True in the frame it comes out.</summary>
        /// <param name="minimumPause">Seconds from the end of one to the start of the next, whatever the kind.</param>
        internal bool Tick(CuVitals v, float dt, float minimumPause, Action<string, float> play)
        {
            float sickness = v.Sickness;
            _food += dt * sickness * (sickness > 50f ? 0.01f : 0.0025f);
            _food += Mathf.Clamp(-v.Drugs.Opioid, 0f, 25f) * 0.02f * dt;
            _food = Mathf.Min(_food, FoodAt);
            _pause = Mathf.Max(0f, _pause - dt);

            if (_buildUp >= 0f)
            {
                _buildUp += dt;
                if (_buildUp < BuildUpSeconds)
                {
                    return false;
                }

                _buildUp = -1f;
                _recover = RecoverSeconds;
                ComeOut(v);
                _pause = RecoverSeconds + minimumPause + UnityEngine.Random.value * Mathf.Min(MaxExtraPause, minimumPause / 3f);
                play(UnityEngine.Random.value < 0.5f ? "vomit1.ogg" : "vomit2.ogg", 0.8f);
                return true;
            }

            _recover = Mathf.Max(0f, _recover - dt);
            if (_recover > 0f || (_pause > 0f && !_urgent))
            {
                return false;
            }

            bool food = _urgent || _wanted || _food >= FoodAt;
            bool blood = v.LungBlood >= CuVitals.LungsOverflow;
            if (!food && !blood)
            {
                return false;
            }

            // Both waiting: they take turns
            blood = blood && !_urgent && (!food || !_lastWasBlood);
            if (!blood)
            {
                _wanted = _urgent = false;
                _food = 0f;
            }

            _lastWasBlood = blood;
            Begin(blood, play);
            return false;
        }

        private void Begin(bool blood, Action<string, float> play)
        {
            _isBlood = blood;
            _buildUp = 0f;
            play(blood ? "bloodvomitwarning.ogg" : "vomitwarning.ogg", 0.6f);
        }

        private void ComeOut(CuVitals v)
        {
            v.Blood.LoseBlood(1f);
            if (_isBlood)
            {
                v.ThrowUpLungBlood();
                v.Happiness = Mathf.Max(-100f, v.Happiness - 0.8f);
                v.ChangeThirst(-1f);
                return;
            }

            float extra = _power * 5f;
            v.Happiness = Mathf.Max(-100f, v.Happiness - 2.5f);
            v.ChangeHunger(-17f - extra);
            v.ChangeThirst(-10f - extra);
            v.Nausea = Mathf.Max(0f, v.Nausea - 8f - extra);
            v.HurtInside(_power * 10f);
            _power = 0f;
        }
    }
}
