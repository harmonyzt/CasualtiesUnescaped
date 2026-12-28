using EFT;
using EFT.HealthSystem;
using EFTEffectManager;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// Tarkov's "Fresh wound", left behind by a treated heavy bleed. Each new one can turn out dirty: then the infection
    /// grows until the wound closes, or until something cleans it.
    /// </summary>
    internal sealed class CuFreshWounds
    {
        /// <summary>Compared to an open bleed. A fresh wound lasts 8 minutes, so one alone gets you an infection, but no sepsis.</summary>
        internal const float InfectionShare = 2.5f;

        private readonly EBodyPart[] _parts;
        private readonly bool[] _known;
        private readonly bool[] _dirty;

        internal CuFreshWounds(EBodyPart[] parts)
        {
            _parts = parts;
            _known = new bool[parts.Length];
            _dirty = new bool[parts.Length];
        }

        /// <summary>Fresh wounds that are infected right now.</summary>
        internal int Infected { get; private set; }

        internal void Reset()
        {
            System.Array.Clear(_known, 0, _known.Length);
            Clean();
        }

        /// <summary>The wounds stay, but none of them is dirty any more.</summary>
        internal void Clean()
        {
            System.Array.Clear(_dirty, 0, _dirty.Length);
            Infected = 0;
        }

        /// <param name="medicated">A balm or antibiotics are at work: they clean old wounds and keep new ones clean.</param>
        internal void Tick(IHealthController health, bool medicated, float chance)
        {
            if (medicated)
            {
                Clean();
            }

            Infected = 0;
            for (int i = 0; i < _parts.Length; i++)
            {
                bool open = EffectsManager.HasEffect<IWound>(health, _parts[i]);
                if (!open)
                {
                    _dirty[i] = false;
                }
                else if (!_known[i])
                {
                    _dirty[i] = !medicated && UnityEngine.Random.value < chance;
                }

                _known[i] = open;
                Infected += _dirty[i] ? 1 : 0;
            }
        }
    }
}
