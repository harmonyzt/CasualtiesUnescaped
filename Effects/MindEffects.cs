using EFT.HealthSystem;

namespace CasualtiesUnescaped.Effects
{
    public interface ICuAnxious : IHealthEffect
    {
    }

    public sealed class CuAnxious : CuEffect, ICuAnxious, IEffectTriggersUIPanel
    {
    }

    public interface ICuScared : IHealthEffect
    {
    }

    public sealed class CuScared : CuEffect, ICuScared, IEffectTriggersUIPanel
    {
    }

    public interface ICuTraumatized : IHealthEffect
    {
    }

    public sealed class CuTraumatized : CuEffect, ICuTraumatized, IEffectTriggersUIPanel
    {
    }

    public interface ICuShellShocked : IHealthEffect
    {
    }

    public sealed class CuShellShocked : CuEffect, ICuShellShocked, IEffectTriggersUIPanel
    {
    }

    public interface ICuHorrified : IHealthEffect
    {
    }

    public sealed class CuHorrified : CuEffect, ICuHorrified, IEffectTriggersUIPanel
    {
    }

    public interface ICuFeelingDown : IHealthEffect
    {
    }

    public sealed class CuFeelingDown : CuEffect, ICuFeelingDown, IEffectTriggersUIPanel
    {
    }

    public interface ICuGloomy : IHealthEffect
    {
    }

    public sealed class CuGloomy : CuEffect, ICuGloomy, IEffectTriggersUIPanel
    {
    }

    public interface ICuDepressed : IHealthEffect
    {
    }

    public sealed class CuDepressed : CuEffect, ICuDepressed, IEffectTriggersUIPanel
    {
    }

    public interface ICuMiserable : IHealthEffect
    {
    }

    public sealed class CuMiserable : CuEffect, ICuMiserable, IEffectTriggersUIPanel
    {
    }

    public interface ICuSatisfied : IHealthEffect
    {
    }

    public sealed class CuSatisfied : CuEffect, ICuSatisfied, IEffectTriggersUIPanel
    {
    }

    public interface ICuExcited : IHealthEffect
    {
    }

    public sealed class CuExcited : CuEffect, ICuExcited, IEffectTriggersUIPanel
    {
    }

    public interface ICuHappy : IHealthEffect
    {
    }

    public sealed class CuHappy : CuEffect, ICuHappy, IEffectTriggersUIPanel
    {
    }

    public interface ICuGleeful : IHealthEffect
    {
    }

    public sealed class CuGleeful : CuEffect, ICuGleeful, IEffectTriggersUIPanel
    {
    }
}
