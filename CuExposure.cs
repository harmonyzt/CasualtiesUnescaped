using System;
using Comfort.Common;
using EFT;
using EFT.Weather;
using UnityEngine;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// How much rain and open water reaches the player right now. C:U lets rain raise wetness toward the
    /// strength of the rain, one point a second, and water add 15 a second.
    /// </summary>
    internal sealed class CuExposure
    {
        private const float LookSeconds = 0.5f;
        private const float RoofReach = 80f;
        private const float RayStart = 1.7f;
        private const float RaySpread = 0.35f;
        private const float LeastRain = 0.02f;

        /// <summary>Snow has to melt first. C:U has none.</summary>
        private const float SnowShare = 0.3f;

        private const float WaterProbe = 2.2f;
        private const float AnkleDeep = 0.15f;
        private const float ChestDeep = 1.2f;

        private float _nextLook;
        private bool _failed;

        /// <summary>Tarkov's own strength of the rain, 0 to 1, roof or not.</summary>
        internal float Weather { get; private set; }

        /// <summary>Share of the sky that is open above you, 0 to 1.</summary>
        internal float OpenSky { get; private set; }

        /// <summary>Metres of water you stand in.</summary>
        internal float WaterDepth { get; private set; }

        /// <summary>
        /// 0 to 1: the rain that lands on you. Tarkov's numbers are mostly small, and even weak rain soaks you
        /// in time, hence the root.
        /// </summary>
        internal float Rain => Mathf.Sqrt(Weather) * OpenSky;

        /// <summary>0 to 1: the share of the body under water. Ankle deep is only the boots.</summary>
        internal float Water => Mathf.InverseLerp(AnkleDeep, ChestDeep, WaterDepth);

        internal void Reset()
        {
            Clear();
            _nextLook = 0f;
        }

        internal void Look(Player player)
        {
            if (Time.time < _nextLook)
            {
                return;
            }

            _nextLook = Time.time + LookSeconds;
            try
            {
                WaterDepth = DepthAt(player.Position);
                Weather = RainNow();
                OpenSky = SkyAbove(player);
            }
            catch (Exception exception)
            {
                Clear();
                if (!_failed)
                {
                    _failed = true;
                    CasualtiesUnescapedPlugin.LogSource?.LogError(
                        $"Casualties Unescaped: reading rain or water failed: {exception}");
                }
            }
        }

        private void Clear()
        {
            Weather = 0f;
            OpenSky = 0f;
            WaterDepth = 0f;
        }

        /// <summary>Outside, with the sun up. Never on maps without a sky.</summary>
        internal static bool InDaylight(Player player)
        {
            if (player.Environment == EnvironmentType.Indoor)
            {
                return false;
            }

            TOD_Sky sky = TOD_Sky.Instance;
            return sky != null && sky.IsDay;
        }

        /// <summary>Null on maps without weather.</summary>
        internal static IWeatherCurve WeatherNow()
        {
            IWeatherController found = WeatherController.Instance;
            WeatherController controller = found?.TryCast<WeatherController>();

            // Maps without weather can still hold the destroyed one of the raid before.
            return controller == null ? null : found.WeatherCurve;
        }

        /// <summary>The season this raid runs in. Plain SPT 5.0 always has autumn.</summary>
        internal static ESeason SeasonNow()
        {
            GameWorld world = Singleton<GameWorld>.Instance;
            ISeasonsController seasons = world == null ? null : world.SeasonsController;
            return seasons == null ? ESeason.Autumn : seasons.Season;
        }

        private static float RainNow()
        {
            IWeatherCurve curve = WeatherNow();
            float rain = curve == null ? 0f : Mathf.Clamp01(curve.Rain);
            if (rain < LeastRain)
            {
                return 0f;
            }

            return SeasonNow() == ESeason.Winter ? rain * SnowShare : rain;
        }

        /// <summary>Whatever stops a bullet also stops rain. Three rays, so that the edge of a roof counts in part.</summary>
        private static float SkyAbove(Player player)
        {
            if (player.Environment == EnvironmentType.Indoor)
            {
                return 0f;
            }

            Vector3 head = player.Position + Vector3.up * RayStart;
            Vector3 side = player.Transform.right * RaySpread;
            int open = (IsOpen(head) ? 1 : 0) + (IsOpen(head + side) ? 1 : 0) + (IsOpen(head - side) ? 1 : 0);
            return open / 3f;
        }

        private static bool IsOpen(Vector3 from)
        {
            return !Physics.Raycast(from, Vector3.up, RoofReach, LayersMaskController.HighPolyWithTerrainMask,
                QueryTriggerInteraction.Ignore);
        }

        private static float DepthAt(Vector3 feet)
        {
            int water = 1 << LayersMaskController.WaterLayer;
            return Physics.Raycast(feet + Vector3.up * WaterProbe, Vector3.down, out RaycastHit hit, WaterProbe, water,
                QueryTriggerInteraction.Collide)
                ? Mathf.Max(0f, hit.point.y - feet.y)
                : 0f;
        }
    }
}
