using System;
using EFT.HealthSystem;
using EFT.InventoryLogic;

namespace CasualtiesUnescaped.Patches
{
    /// <summary>
    /// Follows a surgery kit in use: any medical item that can restore a destroyed body part
    /// </summary>
    internal static class SurgeryHook
    {
        /// <summary>A boss's medkit can do it too, in two seconds. Plain healing with that is not surgery.</summary>
        private const float MinSeconds = 10f;

        private static IntPtr _current;
        private static string _kit;
        private static bool _surgery;
        private static float _time;
        private static float _share;
        private static bool _failed;

        internal static void Progress(ActiveHealthController.MedEffect effect)
        {
            if (_failed)
            {
                return;
            }

            try
            {
                CuVitalsSystem vitals = CasualtiesUnescapedPlugin.Vitals;
                if (vitals == null || !vitals.IsLocal(effect.HealthController))
                {
                    return;
                }

                float time = effect.StateCurrentTime;
                if (effect.Pointer != _current || time < _time)
                {
                    _current = effect.Pointer;
                    _surgery = effect._healthEffects?.DamageEffects?.ContainsKey(EDamageEffectType.DestroyedPart) == true
                               && (effect.StateTime >= MinSeconds || effect.HealthController.IsBodyPartDestroyed(effect.BodyPart));
                    _share = 0f;
                    _kit = _surgery ? effect.MedItem?.StringTemplateId : null;
                    if (_surgery)
                    {
                        vitals.OnSurgeryStarted(effect.BodyPart, effect.StateTime);
                    }
                }

                _time = time;
                float duration = effect.StateTime;
                if (!_surgery || !(duration > 0f) || float.IsInfinity(duration))
                {
                    return;
                }

                float share = Math.Min(1f, time / duration);
                if (share > _share)
                {
                    vitals.OnSurgery(_kit, effect.BodyPart, share - _share);
                    _share = share;
                }
            }
            catch (Exception exception)
            {
                Fail(exception);
            }
        }

        internal static void End(ActiveHealthController.MedEffect effect)
        {
            if (_failed || effect == null || effect.Pointer != _current)
            {
                return;
            }

            try
            {
                if (_surgery)
                {
                    CuVitalsSystem vitals = CasualtiesUnescapedPlugin.Vitals;
                    if (_share < 1f && !effect._wasInterrupted)
                    {
                        // The last update can come just before the end.
                        vitals?.OnSurgery(_kit, effect.BodyPart, 1f - _share);
                    }

                    vitals?.OnSurgeryEnded(effect.BodyPart, !effect._wasInterrupted);
                }
            }
            catch (Exception exception)
            {
                Fail(exception);
            }

            _current = IntPtr.Zero;
            _surgery = false;
        }

        private static void Fail(Exception exception)
        {
            _failed = true;
            CasualtiesUnescapedPlugin.LogSource?.LogError(
                $"Casualties Unescaped: following surgery failed, it causes no extra pain now: {exception}");
        }
    }
}
