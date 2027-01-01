using EFT.HealthSystem;

namespace CasualtiesUnescaped.Effects
{
    public interface ICuAmputated : IHealthEffect
    {
    }

    public sealed class CuAmputated : CuEffect, ICuAmputated, IEffectTriggersUIPanel
    {
    }

    public interface ICuFracturedBone : IHealthEffect
    {
    }

    public sealed class CuFracturedBone : CuEffect, ICuFracturedBone, IEffectTriggersUIPanel
    {
    }

    public interface ICuSplinted : IHealthEffect
    {
    }

    public sealed class CuSplinted : CuEffect, ICuSplinted, IEffectTriggersUIPanel
    {
    }

    public interface ICuFoamSplinted : IHealthEffect
    {
    }

    public sealed class CuFoamSplinted : CuEffect, ICuFoamSplinted, IEffectTriggersUIPanel
    {
    }

    public interface ICuBrokenRibs : IHealthEffect
    {
    }

    public sealed class CuBrokenRibs : CuEffect, ICuBrokenRibs, IEffectTriggersUIPanel
    {
    }

    public interface ICuBrokenSpine : IHealthEffect
    {
    }

    public sealed class CuBrokenSpine : CuEffect, ICuBrokenSpine, IEffectTriggersUIPanel
    {
    }

    public interface ICuHalfBlind : IHealthEffect
    {
    }

    public sealed class CuHalfBlind : CuEffect, ICuHalfBlind, IEffectTriggersUIPanel
    {
    }

    public interface ICuArterialBleeding : IHealthEffect
    {
    }

    public sealed class CuArterialBleeding : CuEffect, ICuArterialBleeding, IEffectTriggersUIPanel
    {
    }

    public interface ICuSplittingHeadache : IHealthEffect
    {
    }

    public sealed class CuSplittingHeadache : CuEffect, ICuSplittingHeadache, IEffectTriggersUIPanel
    {
    }

    public interface ICuBrainBleed : IHealthEffect
    {
    }

    public sealed class CuBrainBleed : CuEffect, ICuBrainBleed, IEffectTriggersUIPanel
    {
    }

    public interface ICuConcussed : IHealthEffect
    {
    }

    public sealed class CuConcussed : CuEffect, ICuConcussed, IEffectTriggersUIPanel
    {
    }

    public interface ICuHemothorax : IHealthEffect
    {
    }

    public sealed class CuHemothorax : CuEffect, ICuHemothorax, IEffectTriggersUIPanel
    {
    }

    public interface ICuLungFailure : IHealthEffect
    {
    }

    public sealed class CuLungFailure : CuEffect, ICuLungFailure, IEffectTriggersUIPanel
    {
    }
}
