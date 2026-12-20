// Dynamic Climate & Seasons - climate presets
// NOTE: built with the C# 3 compiler (see build.ps1): no string interpolation, no "?.",
// no expression-bodied members, no optional parameters.
//
// Numbers come from docs/dynamic-climate-data.md (1981-2010 normals, checked by the author 2026-12-13;
// Oslo, Rome, Sao Paulo, Beijing, Nairobi and the day-to-day weather added 2026-12-17).
// Do not edit them from memory: change the doc first, then copy here.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace DynamicClimate
{
    /// <summary>A part of the year with a special meaning (rainy season, typhoon season ...).
    /// Positions are in "months": 0.0 = 1 Jan, 5.2 = about 7 June, 12.0 = next 1 Jan.</summary>
    public enum PeriodKind { Tsuyu, Typhoon, Rainy, Dry }

    public struct Period
    {
        public PeriodKind Kind;
        public float Start;
        public float End;

        public Period(PeriodKind kind, float start, float end)
        {
            Kind = kind; Start = start; End = end;
        }

        public bool Contains(float pos)
        {
            if (Start <= End) return pos >= Start && pos < End;
            return pos >= Start || pos < End; // wraps over the new year
        }
    }

    public class CityClimate
    {
        public string Id;          // stable key used in settings files
        public string NameJa;
        public string NameEn;
        public string SourceEn;    // short source note for the description / panel
        public bool Southern;
        public bool Tropical;      // Bangkok, Nairobi: hot / wet / cool seasons instead of four seasons (see TropicalSeason)
        /// <summary>For tropical cities: the season of each calendar month (Jan first).</summary>
        public SeasonKind[] TropicalSeason;
        public float RainDayScale = 1f; // New Delhi counts rain days at >= 2.5 mm; scale up a little
        public float[] Max = new float[12];
        public float[] Min = new float[12];
        public float[] Precip = new float[12];
        public float[] RainDays = new float[12];

        // ---- day-to-day weather (docs/dynamic-climate-data.md, "日ごとの天気の変わりやすさ")
        /// <summary>Standard deviation of the daily top temperature around the month's normal, C.</summary>
        public float[] TempSd = new float[12];
        /// <summary>How much of today's warm or cold carries over to tomorrow (lag-1 correlation, 0 - 1).</summary>
        public float[] TempR1 = new float[12];
        /// <summary>Chance of a rain day (1 mm or more) after a rain day.</summary>
        public float[] RainPww = new float[12];
        /// <summary>Chance of a rain day after a dry day.</summary>
        public float[] RainPdw = new float[12];
        /// <summary>Warming factor for Dec-Feb, Mar-May, Jun-Aug, Sep-Nov (calendar months).</summary>
        public float[] WarmFactor = new float[] { 1f, 1f, 1f, 1f };
        public List<Period> Periods = new List<Period>();
        /// <summary>Latitude in degrees (south is negative). Sets how strongly the city feels world warming.</summary>
        public float Latitude = 35.7f;
        public float LatFactor { get { return ClimateData.LatitudeFactor(Latitude); } }

        public string Name(bool ja) { return ja ? NameJa : NameEn; }
    }

    public static class ClimateData
    {
        public static readonly List<CityClimate> Cities = new List<CityClimate>();

        static ClimateData()
        {
            CityClimate c;

            c = Add("tokyo", "東京", "Tokyo", "JMA Tokyo (47662)");
            c.Latitude = 35.7f;
            Set(c.Max, 9.6f, 10.4f, 13.6f, 19.0f, 22.9f, 25.5f, 29.2f, 30.8f, 26.9f, 21.5f, 16.3f, 11.9f);
            Set(c.Min, 0.9f, 1.7f, 4.4f, 9.4f, 14.0f, 18.0f, 21.8f, 23.0f, 19.7f, 14.2f, 8.3f, 3.5f);
            Set(c.Precip, 52.3f, 56.1f, 117.5f, 124.5f, 137.8f, 167.7f, 153.5f, 168.2f, 209.9f, 197.8f, 92.5f, 51.0f);
            Set(c.RainDays, 4.5f, 5.5f, 9.9f, 9.9f, 10.3f, 11.4f, 10.3f, 7.7f, 11.0f, 9.8f, 6.8f, 4.2f);
            Set(c.WarmFactor, 1.0f, 0.9f, 1.0f, 1.1f);
            c.Periods.Add(new Period(PeriodKind.Tsuyu, 5.2f, 6.6f));    // about 7 Jun - 19 Jul
            c.Periods.Add(new Period(PeriodKind.Typhoon, 7.0f, 10.0f)); // Aug - Oct

            c = Add("sapporo", "札幌", "Sapporo", "JMA Sapporo (47412)");
            c.Latitude = 43.1f;
            Set(c.Max, -0.6f, 0.1f, 4.0f, 11.5f, 17.3f, 21.5f, 24.9f, 26.4f, 22.4f, 16.2f, 8.5f, 2.1f);
            Set(c.Min, -7.0f, -6.6f, -2.9f, 3.2f, 8.3f, 12.9f, 17.3f, 19.1f, 14.2f, 7.5f, 1.3f, -4.1f);
            Set(c.Precip, 113.6f, 94.0f, 77.8f, 56.8f, 53.1f, 46.8f, 81.0f, 123.8f, 135.2f, 108.7f, 104.1f, 111.7f);
            Set(c.RainDays, 18.1f, 16.0f, 14.2f, 9.0f, 8.5f, 6.5f, 8.0f, 8.5f, 9.7f, 11.7f, 13.9f, 15.4f);
            Set(c.WarmFactor, 1.0f, 1.1f, 0.9f, 1.1f);

            c = Add("paris", "パリ", "Paris", "Meteo-France Paris-Montsouris (75114001)");
            c.Latitude = 48.8f;
            Set(c.Max, 7.2f, 8.3f, 12.2f, 15.6f, 19.6f, 22.7f, 25.2f, 25.0f, 21.1f, 16.3f, 10.8f, 7.5f);
            Set(c.Min, 2.7f, 2.8f, 5.3f, 7.3f, 10.9f, 13.8f, 15.8f, 15.7f, 12.7f, 9.6f, 5.8f, 3.4f);
            Set(c.Precip, 51.1f, 41.2f, 47.7f, 51.9f, 63.0f, 49.5f, 62.2f, 52.7f, 47.5f, 61.4f, 51.1f, 57.9f);
            Set(c.RainDays, 10.0f, 9.0f, 10.6f, 9.3f, 9.8f, 8.4f, 8.1f, 7.7f, 7.8f, 9.7f, 10.0f, 10.9f);
            Set(c.WarmFactor, 0.9f, 1.1f, 1.1f, 0.9f);

            c = Add("newyork", "ニューヨーク", "New York", "NOAA Central Park");
            c.Latitude = 40.8f;
            Set(c.Max, 3.5f, 5.3f, 9.8f, 16.2f, 21.6f, 26.3f, 28.9f, 28.1f, 24.0f, 17.7f, 12.1f, 6.1f);
            Set(c.Min, -2.8f, -1.7f, 1.8f, 7.1f, 12.2f, 17.6f, 20.4f, 19.9f, 16.0f, 10.0f, 5.3f, 0.0f);
            Set(c.Precip, 92.7f, 78.5f, 110.7f, 114.3f, 106.4f, 112.0f, 116.8f, 112.8f, 108.7f, 111.8f, 102.1f, 101.6f);
            Set(c.RainDays, 8.1f, 7.3f, 8.9f, 9.2f, 9.4f, 8.8f, 8.5f, 7.7f, 7.1f, 7.1f, 7.5f, 8.3f);
            Set(c.WarmFactor, 1.5f, 0.8f, 0.8f, 0.9f);

            c = Add("losangeles", "ロサンゼルス", "Los Angeles", "NOAA Downtown USC");
            c.Latitude = 34.1f;
            Set(c.Max, 20.1f, 20.3f, 21.2f, 22.6f, 23.6f, 25.6f, 28.4f, 29.1f, 28.4f, 25.8f, 22.7f, 19.8f);
            Set(c.Min, 8.8f, 9.6f, 10.6f, 11.9f, 13.9f, 15.7f, 17.6f, 17.8f, 17.3f, 14.8f, 11.1f, 8.6f);
            Set(c.Precip, 79.2f, 96.5f, 61.7f, 23.1f, 6.6f, 2.3f, 0.3f, 1.0f, 6.1f, 16.8f, 26.4f, 59.2f);
            Set(c.RainDays, 5.2f, 5.6f, 4.6f, 2.3f, 0.9f, 0.3f, 0.1f, 0.2f, 0.7f, 1.9f, 2.5f, 4.3f);
            Set(c.WarmFactor, 1.0f, 1.0f, 1.0f, 1.0f);
            c.Periods.Add(new Period(PeriodKind.Dry, 4.0f, 9.0f)); // May - Sep

            c = Add("moscow", "モスクワ", "Moscow", "Roshydromet Moscow VDNKh (27612)");
            c.Latitude = 55.8f;
            Set(c.Max, -4.1f, -3.6f, 2.6f, 11.3f, 18.6f, 22.0f, 24.2f, 21.9f, 15.7f, 8.7f, 0.9f, -3.0f);
            Set(c.Min, -9.1f, -9.8f, -4.4f, 2.2f, 7.7f, 12.1f, 14.4f, 12.5f, 7.5f, 2.7f, -3.3f, -7.6f);
            Set(c.Precip, 52.2f, 41.4f, 34.9f, 36.7f, 49.6f, 79.9f, 84.6f, 81.8f, 68.3f, 70.9f, 55.1f, 52.0f);
            Set(c.RainDays, 13.0f, 9.9f, 8.0f, 7.5f, 8.7f, 10.9f, 9.6f, 10.2f, 9.6f, 10.9f, 11.0f, 12.1f);
            Set(c.WarmFactor, 1.2f, 0.9f, 1.0f, 0.9f);

            c = Add("cairo", "カイロ", "Cairo", "Cairo Intl. Airport (62366), NOAA GSOD");
            c.Latitude = 30.1f;
            Set(c.Max, 19.0f, 20.3f, 23.4f, 28.0f, 31.9f, 34.6f, 34.8f, 34.6f, 33.1f, 29.8f, 24.8f, 20.5f);
            Set(c.Min, 9.3f, 10.1f, 12.2f, 15.0f, 18.2f, 21.2f, 22.8f, 23.2f, 21.6f, 18.9f, 14.5f, 10.8f);
            Set(c.Precip, 5.3f, 7.9f, 10.3f, 1.5f, 2.0f, 0.1f, 0.1f, 0.0f, 1.0f, 0.6f, 3.7f, 6.1f);
            Set(c.RainDays, 1.5f, 1.8f, 1.0f, 0.5f, 0.2f, 0.0f, 0.1f, 0.0f, 0.0f, 0.2f, 0.9f, 1.4f);
            Set(c.WarmFactor, 0.9f, 0.9f, 1.1f, 1.1f);
            c.Periods.Add(new Period(PeriodKind.Dry, 3.0f, 10.0f)); // Apr - Oct

            c = Add("newdelhi", "ニューデリー", "New Delhi", "IMD Safdarjung (42182)");
            c.Latitude = 28.6f;
            Set(c.Max, 20.5f, 23.9f, 29.6f, 36.3f, 39.5f, 39.2f, 35.4f, 34.1f, 34.1f, 32.8f, 28.2f, 23.1f);
            Set(c.Min, 7.6f, 10.4f, 15.6f, 21.3f, 25.8f, 27.9f, 27.4f, 26.6f, 25.0f, 19.1f, 12.9f, 8.3f);
            Set(c.Precip, 19.3f, 22.1f, 15.9f, 13.0f, 31.5f, 82.2f, 187.3f, 232.5f, 129.8f, 14.3f, 4.9f, 9.4f);
            Set(c.RainDays, 1.3f, 1.8f, 1.6f, 1.2f, 2.5f, 4.6f, 9.4f, 9.8f, 5.5f, 1.0f, 0.5f, 0.9f);
            Set(c.WarmFactor, 0.7f, 1.2f, 1.3f, 0.8f);
            c.RainDayScale = 1.25f;
            c.Periods.Add(new Period(PeriodKind.Rainy, 6.0f, 9.0f)); // Jul - Sep (monsoon)
            c.Periods.Add(new Period(PeriodKind.Dry, 9.0f, 5.0f));   // Oct - May

            c = Add("bangkok", "バンコク", "Bangkok", "TMD Bangkok Metropolis (48455)");
            c.Latitude = 13.7f;
            Set(c.Max, 32.5f, 33.3f, 34.3f, 35.4f, 34.4f, 33.6f, 33.2f, 32.9f, 32.8f, 32.6f, 32.4f, 31.7f);
            Set(c.Min, 22.6f, 24.4f, 25.9f, 26.9f, 26.3f, 26.1f, 25.7f, 25.5f, 25.0f, 24.8f, 23.9f, 22.0f);
            Set(c.Precip, 13.3f, 20.0f, 42.1f, 91.4f, 247.7f, 157.1f, 175.1f, 219.3f, 334.3f, 292.1f, 49.5f, 6.3f);
            Set(c.RainDays, 1.0f, 1.6f, 2.8f, 4.1f, 12.9f, 13.0f, 14.6f, 16.4f, 18.2f, 15.3f, 4.9f, 0.7f);
            Set(c.WarmFactor, 1.2f, 0.9f, 0.9f, 1.0f);
            c.Tropical = true;
            c.TropicalSeason = Seasons(SeasonKind.Cool, SeasonKind.Cool, SeasonKind.Hot, SeasonKind.Hot, SeasonKind.Wet, SeasonKind.Wet,
                                       SeasonKind.Wet, SeasonKind.Wet, SeasonKind.Wet, SeasonKind.Wet, SeasonKind.Cool, SeasonKind.Cool);
            c.Periods.Add(new Period(PeriodKind.Rainy, 4.0f, 10.0f)); // May - Oct
            c.Periods.Add(new Period(PeriodKind.Dry, 10.0f, 2.0f));   // Nov - Feb

            c = Add("sydney", "シドニー", "Sydney", "BoM Observatory Hill (066062)");
            c.Latitude = -33.9f;
            Set(c.Max, 26.5f, 26.5f, 25.3f, 23.2f, 20.6f, 18.0f, 17.4f, 18.9f, 21.2f, 22.8f, 23.7f, 25.5f);
            Set(c.Min, 19.6f, 19.7f, 18.1f, 15.3f, 12.5f, 9.8f, 8.7f, 9.7f, 12.1f, 14.4f, 16.3f, 18.3f);
            Set(c.Precip, 96.0f, 136.6f, 109.4f, 137.2f, 117.6f, 118.0f, 80.8f, 91.8f, 69.2f, 82.3f, 105.0f, 79.3f);
            Set(c.RainDays, 8.9f, 9.0f, 9.6f, 8.5f, 9.5f, 8.0f, 7.7f, 6.0f, 6.2f, 8.0f, 9.0f, 7.9f);
            Set(c.WarmFactor, 1.1f, 0.8f, 1.0f, 1.2f);
            c.Southern = true;

            c = Add("oslo", "オスロ", "Oslo", "MET Norway Oslo-Blindern (01492), NOAA GHCN-Daily");
            c.Latitude = 59.9f;
            Set(c.Max, -0.4f, 0.5f, 4.4f, 10.1f, 16.5f, 20.0f, 22.3f, 20.9f, 15.7f, 9.4f, 3.9f, 0.1f);
            Set(c.Min, -5.3f, -5.3f, -2.4f, 1.7f, 6.7f, 10.5f, 13.0f, 12.2f, 8.0f, 3.8f, -0.6f, -4.7f);
            Set(c.Precip, 55.7f, 40.6f, 50.0f, 47.4f, 53.7f, 71.3f, 86.6f, 97.0f, 82.3f, 89.0f, 78.6f, 52.3f);
            Set(c.RainDays, 9.6f, 7.5f, 8.5f, 8.2f, 8.4f, 10.3f, 10.7f, 11.0f, 9.4f, 10.9f, 10.5f, 9.3f);
            Set(c.WarmFactor, 1.2f, 1.0f, 0.9f, 0.9f);

            c = Add("rome", "ローマ", "Rome", "Aeronautica Militare Roma Ciampino (16239), NOAA GHCN-Daily");
            c.Latitude = 41.8f;
            Set(c.Max, 11.6f, 12.7f, 15.3f, 18.0f, 23.1f, 27.3f, 30.8f, 31.1f, 26.7f, 22.0f, 16.1f, 12.4f);
            Set(c.Min, 2.8f, 3.2f, 5.3f, 7.9f, 12.0f, 16.0f, 18.8f, 19.0f, 15.6f, 12.1f, 7.3f, 4.5f);
            Set(c.Precip, 68.7f, 68.6f, 57.1f, 76.0f, 55.2f, 29.3f, 22.9f, 30.9f, 68.2f, 100.0f, 114.1f, 97.4f);
            Set(c.RainDays, 7.1f, 7.8f, 7.1f, 8.8f, 6.0f, 3.9f, 2.0f, 2.7f, 6.2f, 8.1f, 9.8f, 9.2f);
            c.Periods.Add(new Period(PeriodKind.Dry, 5.0f, 8.0f)); // Jun - Aug

            c = Add("saopaulo", "サンパウロ", "São Paulo", "INMET Sao Paulo Mirante de Santana (83781)");
            c.Latitude = -23.5f;
            Set(c.Max, 28.2f, 28.8f, 28.0f, 26.2f, 23.3f, 22.6f, 22.4f, 24.1f, 24.4f, 25.9f, 26.9f, 27.6f);
            Set(c.Min, 19.3f, 19.5f, 18.8f, 17.4f, 14.5f, 13.0f, 12.3f, 13.1f, 14.4f, 16.0f, 17.3f, 18.3f);
            Set(c.Precip, 288.2f, 246.2f, 214.5f, 82.1f, 78.1f, 50.3f, 47.8f, 36.0f, 84.8f, 126.6f, 137.0f, 224.4f);
            Set(c.RainDays, 15.8f, 14.1f, 12.7f, 6.7f, 6.7f, 4.3f, 4.2f, 3.7f, 7.1f, 9.8f, 10.4f, 13.7f);
            c.Southern = true;
            c.Periods.Add(new Period(PeriodKind.Rainy, 11.0f, 3.0f)); // Dec - Mar
            c.Periods.Add(new Period(PeriodKind.Dry, 5.0f, 8.0f));    // Jun - Aug

            c = Add("beijing", "北京", "Beijing", "CMA Beijing (54511), NOAA GHCN-Daily");
            c.Latitude = 39.9f;
            Set(c.Max, 2.0f, 5.7f, 12.3f, 20.7f, 26.7f, 30.5f, 31.4f, 30.3f, 26.2f, 19.4f, 10.3f, 3.8f);
            Set(c.Min, -7.5f, -4.5f, 1.3f, 8.8f, 14.8f, 19.6f, 22.5f, 21.4f, 15.8f, 8.6f, 0.3f, -5.2f);
            Set(c.Precip, 2.7f, 4.4f, 9.9f, 24.7f, 37.3f, 71.9f, 160.1f, 138.2f, 48.5f, 22.8f, 9.5f, 2.0f);
            Set(c.RainDays, 0.6f, 1.0f, 2.0f, 2.9f, 4.1f, 6.3f, 9.4f, 8.3f, 5.0f, 3.0f, 1.6f, 0.8f);
            c.Periods.Add(new Period(PeriodKind.Rainy, 6.0f, 8.0f));  // Jul - Aug
            c.Periods.Add(new Period(PeriodKind.Dry, 10.0f, 3.0f));   // Nov - Mar

            c = Add("nairobi", "ナイロビ", "Nairobi", "Nairobi JKIA (63740), NOAA GSOD");
            c.Latitude = -1.3f;
            Set(c.Max, 26.7f, 28.3f, 27.9f, 25.9f, 24.6f, 23.8f, 22.9f, 23.6f, 26.0f, 26.7f, 25.0f, 25.5f);
            Set(c.Min, 13.4f, 13.3f, 14.5f, 15.1f, 14.3f, 12.5f, 11.3f, 11.7f, 12.1f, 13.7f, 14.5f, 14.1f);
            Set(c.Precip, 59.0f, 40.1f, 88.1f, 141.0f, 123.1f, 23.7f, 10.4f, 39.6f, 20.6f, 38.8f, 126.8f, 84.5f);
            Set(c.RainDays, 4.0f, 3.0f, 7.2f, 11.6f, 9.5f, 2.9f, 1.9f, 2.6f, 1.8f, 5.2f, 13.0f, 7.4f);
            c.Southern = true;
            c.Tropical = true;
            // two rainy seasons: the long rains (Mar - May) and the short rains (Oct - Dec)
            c.TropicalSeason = Seasons(SeasonKind.Hot, SeasonKind.Hot, SeasonKind.Wet, SeasonKind.Wet, SeasonKind.Wet, SeasonKind.Cool,
                                       SeasonKind.Cool, SeasonKind.Cool, SeasonKind.Cool, SeasonKind.Wet, SeasonKind.Wet, SeasonKind.Wet);
            c.Periods.Add(new Period(PeriodKind.Rainy, 2.0f, 5.0f));  // Mar - May
            c.Periods.Add(new Period(PeriodKind.Rainy, 9.0f, 12.0f)); // Oct - Dec
            c.Periods.Add(new Period(PeriodKind.Dry, 5.0f, 9.0f));    // Jun - Sep

            // ---- day-to-day weather: 1981-2010 daily records (see the doc for the stations and the gaps)
            c = Find("tokyo");
            Set(c.TempSd, 2.7f, 3.4f, 3.8f, 3.9f, 3.4f, 3.4f, 3.9f, 2.9f, 3.8f, 3.0f, 3.3f, 3.1f);
            Set(c.TempR1, 0.38f, 0.51f, 0.50f, 0.55f, 0.48f, 0.59f, 0.75f, 0.62f, 0.65f, 0.52f, 0.51f, 0.48f);
            Set(c.RainPww, 0.36f, 0.41f, 0.44f, 0.50f, 0.50f, 0.63f, 0.59f, 0.54f, 0.64f, 0.50f, 0.43f, 0.33f);
            Set(c.RainPdw, 0.11f, 0.17f, 0.32f, 0.31f, 0.26f, 0.33f, 0.27f, 0.19f, 0.32f, 0.25f, 0.19f, 0.11f);
            c = Find("sapporo");
            Set(c.TempSd, 3.1f, 3.1f, 3.5f, 4.7f, 4.4f, 3.9f, 3.4f, 3.4f, 3.1f, 3.7f, 4.6f, 3.6f);
            Set(c.TempR1, 0.58f, 0.66f, 0.68f, 0.66f, 0.58f, 0.60f, 0.63f, 0.69f, 0.67f, 0.67f, 0.67f, 0.61f);
            Set(c.RainPww, 0.69f, 0.73f, 0.66f, 0.51f, 0.53f, 0.43f, 0.52f, 0.53f, 0.47f, 0.53f, 0.64f, 0.67f);
            Set(c.RainPdw, 0.51f, 0.50f, 0.40f, 0.23f, 0.24f, 0.19f, 0.20f, 0.22f, 0.30f, 0.34f, 0.39f, 0.43f);
            c = Find("paris");
            Set(c.TempSd, 4.2f, 4.5f, 4.2f, 4.5f, 4.2f, 4.1f, 4.1f, 3.9f, 3.8f, 3.7f, 3.7f, 3.8f);
            Set(c.TempR1, 0.87f, 0.87f, 0.84f, 0.84f, 0.77f, 0.76f, 0.78f, 0.73f, 0.78f, 0.78f, 0.84f, 0.81f);
            Set(c.RainPww, 0.39f, 0.61f, 0.56f, 0.40f, 0.48f, 0.39f, 0.35f, 0.40f, 0.48f, 0.44f, 0.40f, 0.44f);
            Set(c.RainPdw, 0.19f, 0.14f, 0.18f, 0.17f, 0.18f, 0.22f, 0.15f, 0.18f, 0.11f, 0.16f, 0.22f, 0.19f);
            c = Find("newyork");
            Set(c.TempSd, 5.9f, 5.5f, 5.8f, 5.7f, 5.1f, 4.3f, 3.7f, 3.5f, 4.0f, 4.5f, 4.9f, 5.4f);
            Set(c.TempR1, 0.67f, 0.64f, 0.64f, 0.58f, 0.60f, 0.60f, 0.62f, 0.63f, 0.64f, 0.66f, 0.61f, 0.64f);
            Set(c.RainPww, 0.36f, 0.35f, 0.39f, 0.39f, 0.42f, 0.38f, 0.33f, 0.37f, 0.37f, 0.40f, 0.39f, 0.36f);
            Set(c.RainPdw, 0.22f, 0.23f, 0.25f, 0.26f, 0.25f, 0.26f, 0.26f, 0.21f, 0.19f, 0.17f, 0.21f, 0.23f);
            c = Find("losangeles");
            Set(c.TempSd, 4.3f, 4.6f, 4.2f, 4.7f, 3.6f, 3.7f, 3.0f, 3.1f, 4.2f, 4.4f, 4.2f, 3.9f);
            Set(c.TempR1, 0.75f, 0.77f, 0.71f, 0.74f, 0.74f, 0.80f, 0.78f, 0.80f, 0.79f, 0.74f, 0.74f, 0.71f);
            Set(c.RainPww, 0.50f, 0.49f, 0.42f, 0.35f, 0.33f, 0.35f, 0.35f, 0.35f, 0.14f, 0.33f, 0.27f, 0.37f);
            Set(c.RainPdw, 0.10f, 0.14f, 0.10f, 0.05f, 0.02f, 0.01f, 0.00f, 0.01f, 0.02f, 0.04f, 0.07f, 0.10f);
            c = Find("moscow");
            Set(c.TempSd, 6.1f, 5.4f, 4.6f, 5.8f, 5.5f, 4.8f, 4.3f, 4.6f, 4.7f, 4.8f, 5.0f, 5.4f);
            Set(c.TempR1, 0.80f, 0.81f, 0.83f, 0.82f, 0.77f, 0.76f, 0.78f, 0.80f, 0.79f, 0.84f, 0.84f, 0.78f);
            Set(c.RainPww, 0.57f, 0.49f, 0.39f, 0.43f, 0.43f, 0.45f, 0.43f, 0.45f, 0.44f, 0.53f, 0.53f, 0.56f);
            Set(c.RainPdw, 0.31f, 0.27f, 0.21f, 0.19f, 0.22f, 0.31f, 0.26f, 0.27f, 0.26f, 0.26f, 0.27f, 0.29f);
            c = Find("cairo");
            Set(c.TempSd, 2.8f, 3.7f, 4.3f, 4.6f, 4.0f, 2.9f, 2.1f, 1.8f, 2.3f, 2.9f, 3.0f, 2.6f);
            Set(c.TempR1, 0.69f, 0.68f, 0.67f, 0.59f, 0.61f, 0.57f, 0.67f, 0.67f, 0.65f, 0.77f, 0.78f, 0.75f);
            Set(c.RainPww, 0.26f, 0.14f, 0.23f, 0.21f, 0.21f, 0.21f, 0.21f, 0.21f, 0.21f, 0.21f, 0.26f, 0.17f);
            Set(c.RainPdw, 0.03f, 0.05f, 0.02f, 0.01f, 0.00f, 0.00f, 0.00f, 0.00f, 0.00f, 0.01f, 0.02f, 0.04f);
            c = Find("newdelhi");
            Set(c.TempSd, 3.0f, 3.3f, 3.6f, 3.4f, 3.4f, 3.6f, 3.0f, 2.4f, 2.5f, 2.3f, 2.4f, 3.0f);
            Set(c.TempR1, 0.76f, 0.80f, 0.84f, 0.85f, 0.79f, 0.74f, 0.71f, 0.62f, 0.72f, 0.84f, 0.83f, 0.80f);
            Set(c.RainPww, 0.39f, 0.33f, 0.24f, 0.25f, 0.40f, 0.29f, 0.56f, 0.59f, 0.55f, 0.33f, 0.19f, 0.41f);
            Set(c.RainPdw, 0.03f, 0.05f, 0.05f, 0.03f, 0.05f, 0.14f, 0.29f, 0.29f, 0.11f, 0.02f, 0.02f, 0.02f);
            c = Find("bangkok");
            Set(c.TempSd, 1.7f, 1.4f, 1.5f, 1.6f, 1.9f, 1.5f, 1.5f, 1.4f, 1.5f, 1.7f, 1.9f, 2.2f);
            Set(c.TempR1, 0.72f, 0.60f, 0.56f, 0.49f, 0.66f, 0.65f, 0.57f, 0.52f, 0.49f, 0.54f, 0.70f, 0.79f);
            Set(c.RainPww, 0.38f, 0.37f, 0.33f, 0.48f, 0.59f, 0.51f, 0.56f, 0.58f, 0.67f, 0.61f, 0.43f, 0.33f);
            Set(c.RainPdw, 0.03f, 0.05f, 0.08f, 0.11f, 0.34f, 0.40f, 0.40f, 0.45f, 0.51f, 0.38f, 0.11f, 0.01f);
            c = Find("sydney");
            Set(c.TempSd, 3.2f, 3.1f, 2.8f, 2.8f, 2.4f, 2.2f, 2.3f, 2.7f, 3.5f, 3.9f, 3.7f, 3.6f);
            Set(c.TempR1, 0.37f, 0.34f, 0.35f, 0.47f, 0.55f, 0.54f, 0.48f, 0.51f, 0.43f, 0.37f, 0.40f, 0.32f);
            Set(c.RainPww, 0.48f, 0.52f, 0.50f, 0.58f, 0.54f, 0.55f, 0.48f, 0.47f, 0.41f, 0.49f, 0.47f, 0.45f);
            Set(c.RainPdw, 0.21f, 0.22f, 0.23f, 0.17f, 0.20f, 0.17f, 0.17f, 0.13f, 0.16f, 0.18f, 0.23f, 0.18f);
            c = Find("oslo");
            Set(c.TempSd, 5.1f, 4.6f, 4.1f, 4.3f, 4.4f, 4.0f, 3.5f, 3.6f, 3.2f, 3.5f, 3.9f, 4.9f);
            Set(c.TempR1, 0.83f, 0.79f, 0.78f, 0.75f, 0.79f, 0.78f, 0.75f, 0.80f, 0.72f, 0.77f, 0.79f, 0.79f);
            Set(c.RainPww, 0.54f, 0.49f, 0.52f, 0.52f, 0.48f, 0.54f, 0.49f, 0.51f, 0.54f, 0.53f, 0.55f, 0.49f);
            Set(c.RainPdw, 0.20f, 0.18f, 0.19f, 0.18f, 0.19f, 0.24f, 0.26f, 0.27f, 0.21f, 0.26f, 0.24f, 0.22f);
            c = Find("rome");
            Set(c.TempSd, 2.9f, 2.8f, 3.1f, 3.0f, 3.5f, 3.5f, 2.7f, 2.8f, 3.0f, 3.0f, 3.1f, 2.9f);
            Set(c.TempR1, 0.73f, 0.77f, 0.76f, 0.66f, 0.76f, 0.80f, 0.74f, 0.79f, 0.80f, 0.82f, 0.81f, 0.72f);
            Set(c.RainPww, 0.49f, 0.55f, 0.45f, 0.49f, 0.40f, 0.24f, 0.17f, 0.26f, 0.36f, 0.54f, 0.55f, 0.56f);
            Set(c.RainPdw, 0.15f, 0.17f, 0.16f, 0.22f, 0.14f, 0.11f, 0.06f, 0.07f, 0.17f, 0.17f, 0.22f, 0.19f);
            c = Find("saopaulo");
            Set(c.TempSd, 3.2f, 2.8f, 2.9f, 2.9f, 3.2f, 3.1f, 3.9f, 4.1f, 5.1f, 4.7f, 4.1f, 3.1f);
            Set(c.TempR1, 0.77f, 0.75f, 0.77f, 0.78f, 0.76f, 0.58f, 0.63f, 0.53f, 0.51f, 0.70f, 0.70f, 0.67f);
            Set(c.RainPww, 0.58f, 0.57f, 0.49f, 0.43f, 0.42f, 0.37f, 0.44f, 0.34f, 0.44f, 0.44f, 0.50f, 0.55f);
            Set(c.RainPdw, 0.43f, 0.35f, 0.32f, 0.18f, 0.16f, 0.11f, 0.10f, 0.12f, 0.20f, 0.26f, 0.27f, 0.32f);
            c = Find("beijing");
            Set(c.TempSd, 3.7f, 4.3f, 4.8f, 4.4f, 4.1f, 3.6f, 3.1f, 2.5f, 3.4f, 4.1f, 4.8f, 3.9f);
            Set(c.TempR1, 0.68f, 0.74f, 0.72f, 0.66f, 0.62f, 0.62f, 0.59f, 0.54f, 0.67f, 0.74f, 0.77f, 0.71f);
            Set(c.RainPww, 0.30f, 0.13f, 0.18f, 0.22f, 0.30f, 0.29f, 0.37f, 0.39f, 0.23f, 0.20f, 0.15f, 0.00f);
            Set(c.RainPdw, 0.02f, 0.03f, 0.06f, 0.08f, 0.11f, 0.19f, 0.27f, 0.22f, 0.15f, 0.08f, 0.05f, 0.03f);
            c = Find("nairobi");
            Set(c.TempSd, 1.9f, 2.0f, 1.9f, 1.9f, 1.7f, 1.9f, 2.3f, 2.6f, 2.4f, 2.1f, 1.9f, 1.9f);
            Set(c.TempR1, 0.63f, 0.58f, 0.66f, 0.58f, 0.44f, 0.49f, 0.41f, 0.48f, 0.53f, 0.51f, 0.50f, 0.57f);
            Set(c.RainPww, 0.42f, 0.33f, 0.42f, 0.56f, 0.49f, 0.30f, 0.24f, 0.20f, 0.24f, 0.45f, 0.57f, 0.44f);
            Set(c.RainPdw, 0.07f, 0.08f, 0.16f, 0.27f, 0.21f, 0.07f, 0.05f, 0.07f, 0.04f, 0.11f, 0.33f, 0.17f);
        }

        // ---------------------------------------------------------------- latitude

        // NASA GISTEMP v4 zonal annual means: warming of 2001-2020 against 1951-1980, divided by the world's (+0.73 C).
        // Each band's value sits at the middle of the band; between them the factor is joined with straight lines.
        static readonly float[] BandLat = new float[] { -77f, -54f, -34f, -12f, 12f, 34f, 54f, 77f };
        static readonly float[] BandFactor = new float[] { 0.81f, 0.33f, 0.84f, 0.90f, 0.88f, 1.06f, 1.55f, 2.67f };

        /// <summary>How strongly a place at this latitude feels world warming (1 = world average), rounded to 0.1.</summary>
        public static float LatitudeFactor(float lat)
        {
            float f;
            if (lat <= BandLat[0]) f = BandFactor[0];
            else if (lat >= BandLat[BandLat.Length - 1]) f = BandFactor[BandFactor.Length - 1];
            else
            {
                int i = 0;
                while (lat > BandLat[i + 1]) i++;
                float t = (lat - BandLat[i]) / (BandLat[i + 1] - BandLat[i]);
                f = BandFactor[i] + (BandFactor[i + 1] - BandFactor[i]) * t;
            }
            return (float)Math.Round(f * 10f) / 10f;
        }

        static CityClimate Add(string id, string ja, string en, string source)
        {
            CityClimate c = new CityClimate();
            c.Id = id; c.NameJa = ja; c.NameEn = en; c.SourceEn = source;
            Cities.Add(c);
            return c;
        }

        static void Set(float[] target, params float[] v)
        {
            for (int i = 0; i < target.Length && i < v.Length; i++) target[i] = v[i];
        }

        static SeasonKind[] Seasons(params SeasonKind[] months)
        {
            return months;
        }

        public static CityClimate Find(string id)
        {
            for (int i = 0; i < Cities.Count; i++)
                if (Cities[i].Id == id) return Cities[i];
            return null;
        }

        /// <summary>Picks a preset from the map theme (Sunny, North, Tropical, Europe, Winter).</summary>
        public static CityClimate ForTheme(string environment)
        {
            switch (environment)
            {
                case "North": return Find("moscow");
                case "Tropical": return Find("bangkok");
                case "Europe": return Find("paris");
                case "Winter": return Find("sapporo");
                default: return Find("tokyo");
            }
        }

        // ---------------------------------------------------------------- interpolation

        /// <summary>Value at a position in the year. Monthly values sit at mid-month and are joined smoothly.</summary>
        public static float Monthly(float[] v, float pos)
        {
            float x = pos - 0.5f;
            int i0 = (int)Math.Floor(x);
            float t = x - i0;
            int a = ((i0 % 12) + 12) % 12;
            int b = (a + 1) % 12;
            return v[a] + (v[b] - v[a]) * t;
        }

        /// <summary>Seasonal warming factor; season centres are mid-Jan, mid-Apr, mid-Jul, mid-Oct.</summary>
        public static float Seasonal(float[] f, float pos)
        {
            float x = (pos - 0.5f) / 3f;
            int i0 = (int)Math.Floor(x);
            float t = x - i0;
            int a = ((i0 % 4) + 4) % 4;
            int b = (a + 1) % 4;
            return f[a] + (f[b] - f[a]) * t;
        }
    }
}
