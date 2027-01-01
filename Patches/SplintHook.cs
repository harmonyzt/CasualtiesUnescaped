using System;
using EFT.HealthSystem;
using EFT.InventoryLogic;

namespace CasualtiesUnescaped.Patches
{
    /// <summary>
    /// Follows a splint in use: any medical item that mends fractures and nothing else. Medkits and surgery kits do more.
    /// </summary>
    internal static class SplintHook
    {
        // The Aluminum splint and the streamer's version of it.
        private static readonly string[] FoamSplints = { "5af0454c86f7746bf20992e8", "6937ecf8628ee476240c07cb" };

        private static IntPtr _current;
        private static bool _splint;
        private static CuSplintKind _kind;
        private static float _time;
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
                    var cures = effect._healthEffects?.DamageEffects;
                    _splint = cures != null && cures.Count == 1 && cures.ContainsKey(EDamageEffectType.Fracture);
                    if (_splint)
                    {
                        _kind = Array.IndexOf(FoamSplints, effect.MedItem?.StringTemplateId) >= 0 ? CuSplintKind.Foam : CuSplintKind.Canvas;
                        vitals.OnSplintStarted(effect.BodyPart, _kind);
                    }
                }

                _time = time;
                if (_splint)
                {
                    vitals.Splinting.Report();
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
                if (_splint)
                {
                    CasualtiesUnescapedPlugin.Vitals?.OnSplintEnded(effect.BodyPart, _kind, !effect._wasInterrupted);
                }
            }
            catch (Exception exception)
            {
                Fail(exception);
            }

            _current = IntPtr.Zero;
            _splint = false;
        }

        private static void Fail(Exception exception)
        {
            _failed = true;
            CasualtiesUnescapedPlugin.LogSource?.LogError($"Casualties Unescaped: following splints failed, they mend fractures at once now: {exception}");
        }
    }
}
