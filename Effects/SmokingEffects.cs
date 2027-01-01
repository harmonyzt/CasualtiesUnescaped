using EFT.HealthSystem;

namespace CasualtiesUnescaped.Effects
{
    public interface ICuNicotineBuzz : IHealthEffect
    {
    }

    public sealed class CuNicotineBuzz : CuEffect, ICuNicotineBuzz, IEffectTriggersUIPanel
    {
    }

    public interface ICuLightheaded : IHealthEffect
    {
    }

    public sealed class CuLightheaded : CuEffect, ICuLightheaded, IEffectTriggersUIPanel
    {
    }

    public interface ICuNicotinePoisoning : IHealthEffect
    {
    }

    public sealed class CuNicotinePoisoning : CuEffect, ICuNicotinePoisoning, IEffectTriggersUIPanel
    {
    }
}
