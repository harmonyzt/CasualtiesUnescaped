using System.Collections.Generic;
using UnityEngine;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// Comfort food: sweets and sweet drinks lift the lasting mood, as single items do in C:U. The moodle is this mod's
    /// own and stays until the lift would have faded by itself.
    /// </summary>
    internal sealed class CuComfort
    {
        /// <summary>The same speed at which lasting mood drifts back to neutral.</summary>
        internal const float FadePerSecond = 0.01f;

        /// <summary>One whole item is forgotten after this long, and the next treat counts in full again.</summary>
        private const float ForgetSeconds = 600f;

        /// <summary>
        /// Mood for one whole item, on top of the 0.1 per point of energy that all food gives. The number behind each is
        /// the total with that part, and where it comes from.
        /// </summary>
        private static readonly Dictionary<string, (string Name, float Extra)> Items = new Dictionary<string, (string, float)>
        {
            ["57505f6224597709a92585a9"] = ("Alyonka", 4f), // 7.5, C:U's chocolate bar: three bites of 2.5
            ["544fb6cc4bdc2d34748b456e"] = ("Slickers", 4f), // 7, own. C:U's candy bar is a single bite of 2.5
            ["59e3577886f774176a362503"] = ("sugar", 3f), // 10, own
            ["5734773724597737fd047c14"] = ("condensed milk", 4.5f), // 12, own
            ["57513f07245977207e26a311"] = ("apple juice", 5.5f), // 6, C:U has 10 per litre
            ["57513f9324597720a7128161"] = ("Grand juice", 5.4f), // 6
            ["57513fcc24597720a31c09a6"] = ("Vita juice", 5.2f), // 6
            ["544fb62a4bdc2dfb738b4568"] = ("pineapple juice", 5.2f), // 6
            ["575062b524597720a31c09a1"] = ("ice green tea", 4.6f), // 4.6, C:U's iced tea: 14 per litre
            ["57514643245977207f2c2d09"] = ("TarCola", 4.5f), // 5, C:U's soda: 15 per litre
            ["60b0f93284c20f0feb453da7"] = ("RatCola", 3f), // 5
            ["575146b724597720a27126d5"] = ("milk", 3f) // 5, C:U's milk: 5 per litre
        };

        // Whole items eaten lately.
        private float _recent;

        /// <summary>What is left of the lift. Only for the moodle: the mood itself is already in the lasting value.</summary>
        internal float Left { get; private set; }

        internal void Reset()
        {
            _recent = 0f;
            Left = 0f;
        }

        /// <summary>The mood is gone, what you ate is not.</summary>
        internal void End()
        {
            Left = 0f;
        }

        internal void Tick(float deltaTime)
        {
            _recent = Mathf.Max(0f, _recent - deltaTime / ForgetSeconds);
            Left = Mathf.Max(0f, Left - FadePerSecond * deltaTime);
        }

        /// <summary>Call once per used item. Anything that is no comfort food is ignored.</summary>
        /// <param name="share">Part of a whole item that was consumed.</param>
        internal void Take(string template, float share, float strength, CuVitals v)
        {
            if (strength <= 0f || template == null || !Items.TryGetValue(template, out (string Name, float Extra) item))
            {
                return;
            }

            share = Mathf.Clamp01(share);
            float worth = Worth(_recent + share) - Worth(_recent);
            _recent += share;
            if (v.Hollow)
            {
                return;
            }

            float before = v.Happiness;
            v.Happiness = Mathf.Clamp(before + item.Extra * worth * strength, -100f, 100f);
            float gain = v.Happiness - before;
            Left += gain;
        }

        /// <summary>
        /// The first whole item counts in full, the second half, the third a quarter. As a running total, so that many
        /// small sips are worth the same as one big one.
        /// </summary>
        private static float Worth(float items)
        {
            float worth = 0f;
            float rate = 1f;
            while (items > 0f && rate > 0.01f)
            {
                worth += Mathf.Min(1f, items) * rate;
                items -= 1f;
                rate *= 0.5f;
            }

            return worth;
        }
    }
}
