using System;
using Comfort.Common;
using EFT;
using EFT.Weather;
using UnityEngine;

namespace CasualtiesUnescaped
{
    /// <summary>
    /// The air around the player: season, hour and weather. SPT sends a temperature too, but the same one all year.
    /// The season is the one the raid runs in, so any mod that changes seasons counts.
    /// </summary>
    internal sealed class CuClimate
    {
        private const float LookSeconds = 1f;
        private const float WarmestHour = 15.5f;

        /// <summary>Buildings here have no heating: this share of the difference to the outside gets in.</summary>
        private const float ThroughWalls = 0.35f;

        // Degrees at full strength.
        private const float Sunshine = 4f;
        private const float DayClouds = -2f;
        private const float NightClouds = 1f;
        private const float ClearNight = -2f;
        private const float Rainfall = -4f;
        private const float Snowfall = -2f;
        private const float Snowstorm = -6f;
        private const float WindChill = -5f;
        private const float Fog = -1.5f;

        // Tarkov's wind is about 1 on a calm day and 4 in a storm, its densest fog 0.017, its clouds -1 to 1.
        private const float CalmWind = 0.75f;
        private const float StormWind = 3.5f;
        private const float DenseFog = 0.017f;
        private const float ClearSky = -0.5f;
        private const float GreySky = 0.4f;

        // Wind only cools where the air is colder than you like it.
        private const float WindBitesBelow = 12f;
        private const float WindHarmlessAbove = 25f;

        private float _nextLook;
        private bool _failed;
        private bool _reported;

        /// <summary>What the air feels like on bare, dry skin, in Celsius.</summary>
        internal float Feels { get; private set; } = 20f;

        internal void Reset()
        {
            _nextLook = 0f;
            _reported = false;
        }

        internal void Look(Player player, CuExposure exposure, CuConfig config)
        {
            if (Time.time < _nextLook)
            {
                return;
            }

            _nextLook = Time.time + LookSeconds;
            try
            {
                Feels = Read(player, exposure, config);
            }
            catch (Exception exception)
            {
                Feels = config.IndoorTemperature.Value;
                if (!_failed)
                {
                    _failed = true;
                    CasualtiesUnescapedPlugin.LogSource?.LogError(
                        $"Casualties Unescaped: reading season or weather failed, the air stays at room temperature: {exception}");
                }
            }
        }

        private float Read(Player player, CuExposure exposure, CuConfig config)
        {
            float room = config.IndoorTemperature.Value;
            IWeatherCurve curve = CuExposure.WeatherNow();
            TOD_Sky sky = TOD_Sky.Instance;
            if (curve == null || sky == null || sky.Cycle == null)
            {
                // Labs and the like have no outside.
                return room;
            }

            ESeason season = CuExposure.SeasonNow();
            float hour = sky.Cycle.Hour;
            bool day = sky.IsDay;
            float strength = config.WeatherTemperature.Value;
            float grey = Mathf.InverseLerp(ClearSky, GreySky, curve.Cloudiness);
            float fall = Mathf.Sqrt(Mathf.Clamp01(curve.Rain));
            float wind = Mathf.InverseLerp(CalmWind, StormWind, curve.Wind.magnitude);
            bool snowing = season == ESeason.Winter && fall > 0f;

            float air = SeasonAir(season, hour, config);
            air += strength * (grey * (day ? DayClouds : NightClouds)
                               + (day ? 0f : (1f - grey) * ClearNight)
                               + Mathf.Clamp01(curve.Fog / DenseFog) * Fog
                               + (snowing ? fall * Snowfall : fall * Rainfall));

            bool inside = player.Environment == EnvironmentType.Indoor;
            float feels;
            if (inside)
            {
                feels = Mathf.Lerp(room, air, ThroughWalls);
            }
            else
            {
                float open = exposure.OpenSky;
                float bite = Mathf.InverseLerp(WindHarmlessAbove, WindBitesBelow, air);
                feels = air + strength * ((day ? (1f - grey) * Sunshine * open : 0f)
                                          + wind * WindChill * bite
                                          + (snowing ? fall * wind * Snowstorm * open : 0f));
            }

            if (!_reported)
            {
                _reported = true;
                CasualtiesUnescapedPlugin.LogSource?.LogInfo(
                    $"Casualties Unescaped: {season}, {hour:0.0} h, clouds {curve.Cloudiness:0.00}, rain {curve.Rain:0.00}, "
                    + $"wind {curve.Wind.magnitude:0.00}, fog {curve.Fog:0.000}: air {air:0.0} C, feels like {feels:0.0} C"
                    + (inside ? " indoors." : "."));
            }

            return feels;
        }

        /// <summary>The average of a day in that season, warmest in the afternoon.</summary>
        private static float SeasonAir(ESeason season, float hour, CuConfig config)
        {
            float mean;
            float swing;
            switch (season)
            {
                case ESeason.Summer:
                    mean = config.SummerTemperature.Value;
                    swing = 7f;
                    break;
                case ESeason.Winter:
                    mean = config.WinterTemperature.Value;
                    swing = 4f;
                    break;
                case ESeason.Spring:
                    mean = config.SpringTemperature.Value;
                    swing = 6f;
                    break;
                case ESeason.SpringEarly:
                    mean = config.EarlySpringTemperature.Value;
                    swing = 5f;
                    break;
                case ESeason.AutumnLate:
                    mean = config.LateAutumnTemperature.Value;
                    swing = 4f;
                    break;
                default:
                    mean = config.AutumnTemperature.Value;
                    swing = 5f;
                    break;
            }

            return mean + swing * Mathf.Cos((hour - WarmestHour) / 24f * 2f * Mathf.PI);
        }
    }
}
