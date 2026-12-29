using UnityEngine;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// How thick your blood is, and the clot in the lungs it can cause: C:U's bloodViscosity and
    /// hasPulmonaryEmbolism, with its numbers. What thick blood does to heart, pressure and oxygen is in
    /// <see cref="CuBlood"/>, the stroke in <see cref="CuStims"/>. C:U's blood can also get too thin; nothing
    /// in Tarkov does that, so here it stops at normal.
    /// </summary>
    internal sealed class CuClots
    {
        internal const string Ahf1M = "5ed515f6915ec335206e4152";
        internal const string CalokB = "5e8488fa988a8701445df1e4";
        internal const string Perfotoran = "637b6251104668754b72f8f9";

        // C:U: 20 steps of 1.75 for a procoagulant, 10 for a clotting mush, 50 off for streptokinase or saline.
        private const float Procoagulant = 35f;
        private const float WoundPowder = 10f;
        private const float Thinner = 50f;

        private const float ThinsPerSecond = 0.05f;
        private const float ThickensDryPerSecond = 0.25f;

        private const float EmbolismAbove = 90f;
        private const float EmbolismChancePerSecond = 0.0166f;
        private const float DissolvesBelow = 50f;

        // C:U takes 0.6 a second off the thorax, which heals 0.08 of it. Nothing heals by itself in Tarkov.
        private const float ChestLossPerSecond = 0.52f;

        /// <summary>C:U: at 5% of its health the thorax no longer breathes.</summary>
        private const float ChestFails = 5f;

        private const float Rounding = 0.05f;

        /// <summary>0 is normal, 100 the most.</summary>
        internal float Thickness { get; private set; }

        internal bool Embolism { get; private set; }

        /// <summary>The clot destroyed the chest. You breathe again once it is healed above 5%.</summary>
        internal bool LungsFailed { get; private set; }

        /// <summary>Percent of the chest's full health to take away. The owner applies and clears it.</summary>
        internal float WantedChestLoss;

        internal void Reset()
        {
            Thickness = 0f;
            Embolism = LungsFailed = false;
            WantedChestLoss = 0f;
        }

        /// <summary>Call once per finished use.</summary>
        internal void Take(string template, CuHeadTrauma skull)
        {
            float change;
            switch (template)
            {
                case CuDrugs.Zagustin:
                case Ahf1M:
                    change = Procoagulant;
                    skull.Clot();
                    break;
                case CalokB:
                    change = WoundPowder;
                    break;
                case Perfotoran:
                    change = -Thinner;
                    break;
                default:
                    return;
            }

            Thickness = Mathf.Clamp(Thickness + change, 0f, 100f);
        }

        internal void Step(CuVitals v)
        {
            float change = (v.Thirst <= 0f ? ThickensDryPerSecond : 0f) - ThinsPerSecond;
            Thickness = Mathf.Clamp(Thickness + change, 0f, 100f);

            float chest = 100f - v.ChestDamage;
            if (!Embolism && Thickness > EmbolismAbove && Random.value < EmbolismChancePerSecond)
            {
                Embolism = true;
            }

            if (Embolism && Thickness < DissolvesBelow)
            {
                Embolism = false;
            }

            if (Embolism)
            {
                WantedChestLoss += Mathf.Clamp(chest - ChestFails, 0f, ChestLossPerSecond);
            }

            LungsFailed = chest <= ChestFails + Rounding && (Embolism || LungsFailed);
        }
    }
}
