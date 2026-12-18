using System;
using ColossalFramework;
using UnityEngine;

namespace DynamicClimate
{
    /// <summary>
    /// The public "bulletin board" for other mods. Read-only, no reference to this mod needed:
    ///
    ///   // the assembly name is not fixed, so look the type up in every loaded assembly:
    ///   Type board = null;
    ///   foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
    ///       if ((board = a.GetType("DynamicClimate.ClimateBoard")) != null) break;
    ///   bool active = (bool)board.GetField("Active").GetValue(null);
    ///   float t = (float)board.GetField("Temperature").GetValue(null);
    ///
    /// All temperatures are in degrees Celsius. Values are updated about once a second of game time
    /// on the simulation thread. When Active is false (no city loaded, or the mod is off) ignore the rest.
    /// Version goes up when fields are added; existing fields keep their meaning.
    ///
    /// Version 2 adds the snow fields and the drawing hand-off (Claim / Release): a mod that draws
    /// weather itself can take over drawing the falling snow or the white ground, and this mod then
    /// leaves that part alone. Version 3 adds today's weather (TempAnomaly, WetDay) and values for farming
    /// mods (RainRatioThisMonth / LastMonth, MinTempToday, FrostToday).
    /// Full guide: API.md next to the source.
    /// </summary>
    public static class ClimateBoard
    {
        public const int Version = 3;

        public static bool Active;

        // calendar
        public static int Month;            // 1 - 12
        public static float MonthProgress;  // 0 - 1 inside the month
        public static float YearPosition;   // 0 - 12 (0 = 1 Jan)
        public static string Season = "";   // "spring", "summer", "autumn", "winter", "hot", "wet", "cool"

        // city
        public static string CityId = "";   // "tokyo", "sapporo", ...
        public static string CityName = ""; // English name
        public static bool SouthernHemisphere;
        public static bool Tropical;

        // temperature (C)
        public static float Temperature;    // now, including warming
        public static float NormalMax;      // 1981-2010 mean daily max for this time of year
        public static float NormalMin;      // 1981-2010 mean daily min for this time of year
        public static float Warming;        // total warming of this city
        public static float WarmingNow;     // warming applied at this time of year (seasonal)

        // today's weather (version 3): Dynamic Climate decides a "weather day" a few times per day/night cycle
        public static float TempAnomaly;    // C: how much warmer (+) or colder (-) than normal today is
        public static bool WetDay;          // today is a rain (or snow) day

        // for farming mods (version 3)
        public static float RainRatioThisMonth = 1f; // rain days this month against the normal (1 = normal, 0.5 = half, up to 5)
        public static float RainRatioLastMonth = 1f; // the same for the month before
        public static int WeatherDaysThisMonth;      // how many weather days RainRatioThisMonth is based on (about 2 - 3 a month)
        public static float MinTempToday;            // C: lowest temperature in the current weather day
        public static bool FrostToday;               // it went down to 0 C or below in the current weather day

        // weather, 0 - 1 (copied from the game's WeatherManager)
        public static float Rain;
        public static float Fog;
        public static float Cloud;
        public static bool PrecipitationIsSnow; // rain would come down as snow now (winter map, or cold enough)

        // periods
        public static bool RainySeason;     // monsoon / wet season
        public static bool DrySeason;
        public static bool Tsuyu;           // Japanese early-summer rainy season
        public static bool TyphoonSeason;
        public static bool Heatwave;        // 5 C above the usual top of the hottest month

        // snow (version 2)
        public static bool WinterMap;       // the map theme is a winter one (the game's own snow)
        public static bool SnowFalling;     // snow is coming down now (PrecipitationIsSnow and some rain)
        public static float SnowIntensity;  // 0 - 1, how hard it snows (the game's rain amount while it snows)
        public static bool SnowFromClimate; // this snow is made by Dynamic Climate on a map that is not a winter map
        public static bool SnowLying;       // it has been cold long enough for snow to stay on the ground
        public static float GroundSnow;     // 0 = green, 1 = fully white ground (Dynamic Climate's snow cover)
        public static bool RoadSnow;        // roads collect snow (Snowfall's road snow and snow ploughs)
        public static float SnowBelow;      // C: below this the precipitation turns to snow (setting)

        // drawing hand-off (version 2): the name of the mod that draws the part, "" = Dynamic Climate draws it
        public static string FallingSnowDrawnBy = "";
        public static string GroundSnowDrawnBy = "";

        /// <summary>Raised on the simulation thread when SnowFalling or SnowLying changes.</summary>
        public static event Action SnowChanged;
        /// <summary>Raised on the simulation thread when a new season starts.</summary>
        public static event Action SeasonChanged;
        /// <summary>Raised on the simulation thread when Dynamic Climate posts a notice (chirp / screen).</summary>
        public static event Action NoticePosted;

        internal static void Publish(ClimateEngine e)
        {
            WeatherManager wm = ColossalFramework.Singleton<WeatherManager>.instance;
            float p = e.Pos;
            Month = Mathf.Clamp((int)Mathf.Floor(p), 0, 11) + 1;
            MonthProgress = p - Mathf.Floor(p);
            YearPosition = p;
            Season = e.Season.ToString().ToLowerInvariant();
            CityId = e.City.Id;
            CityName = e.City.NameEn;
            SouthernHemisphere = e.City.Southern;
            Tropical = e.City.Tropical;
            Temperature = e.CurrentTemperature;
            TempAnomaly = e.TempAnomaly;
            WetDay = Settings.I.DayToDay && e.WetDay;
            RainRatioThisMonth = e.RainRatioThisMonth;
            RainRatioLastMonth = e.RainRatioLastMonth;
            WeatherDaysThisMonth = e.WeatherDaysThisMonth;
            MinTempToday = e.MinTempToday < 90f ? e.MinTempToday : e.CurrentTemperature;
            FrostToday = e.FrostToday;
            NormalMax = e.NormalMax;
            NormalMin = e.NormalMin;
            Warming = e.Warming;
            WarmingNow = e.WarmNow;
            Rain = wm.m_currentRain;
            Fog = wm.m_currentFog;
            Cloud = wm.m_currentCloud;
            PrecipitationIsSnow = e.WinterMap || e.SnowFalling;
            RainySeason = e.In(PeriodKind.Rainy);
            DrySeason = e.In(PeriodKind.Dry);
            Tsuyu = e.In(PeriodKind.Tsuyu);
            TyphoonSeason = e.In(PeriodKind.Typhoon);
            Heatwave = e.Heatwave;

            bool wasFalling = SnowFalling, wasLying = SnowLying, wasActive = Active;
            WinterMap = e.WinterMap;
            SnowFromClimate = !e.WinterMap && e.SnowFalling;
            SnowFalling = PrecipitationIsSnow && Rain > 0.05f;
            SnowIntensity = SnowFalling ? Mathf.Clamp01(Rain) : 0f;
            SnowLying = e.WinterMap || e.SnowSettled;
            GroundSnow = e.GroundSnow;
            RoadSnow = e.RoadSnow || (e.WinterMap && Singleton<NetManager>.instance.m_treatWetAsSnow);
            SnowBelow = Settings.I.SnowTemp;
            Active = true;
            if (wasActive && (wasFalling != SnowFalling || wasLying != SnowLying)) Raise(SnowChanged);
        }

        /// <summary>
        /// Take over drawing one part of the snow. part: "fallingSnow" (the snowflakes; Dynamic Climate then
        /// leaves the game's rain particles as the map has them) or "groundSnow" (the white ground; Dynamic
        /// Climate then keeps the map's own grass). modName: shown in the log and in FallingSnowDrawnBy /
        /// GroundSnowDrawnBy. Returns false if the part is unknown or another mod already has it.
        /// Call it once (for example in OnLevelLoaded, or when the player turns your snow on) and call
        /// Release when you stop drawing it. Claims stay across city loads until released.
        /// </summary>
        public static bool Claim(string part, string modName)
        {
            if (string.IsNullOrEmpty(modName)) return false;
            lock (claimLock)
            {
                string cur = Get(part);
                if (cur == null) return false;
                if (cur.Length > 0 && cur != modName) return false;
                Set(part, modName);
            }
            Debug.Log("[DynamicClimate] " + part + " is now drawn by " + modName);
            return true;
        }

        /// <summary>Hand a part back. Only the mod that claimed it can release it.</summary>
        public static bool Release(string part, string modName)
        {
            lock (claimLock)
            {
                string cur = Get(part);
                if (cur == null || cur.Length == 0 || cur != modName) return false;
                Set(part, "");
            }
            Debug.Log("[DynamicClimate] " + part + " is drawn by Dynamic Climate again (released by " + modName + ")");
            return true;
        }

        static readonly object claimLock = new object();

        static string Get(string part)
        {
            if (part == "fallingSnow") return FallingSnowDrawnBy ?? "";
            if (part == "groundSnow") return GroundSnowDrawnBy ?? "";
            return null;
        }

        static void Set(string part, string who)
        {
            if (part == "fallingSnow") FallingSnowDrawnBy = who;
            else if (part == "groundSnow") GroundSnowDrawnBy = who;
        }

        internal static bool FallingSnowOurs { get { return string.IsNullOrEmpty(FallingSnowDrawnBy); } }
        internal static bool GroundSnowOurs { get { return string.IsNullOrEmpty(GroundSnowDrawnBy); } }

        internal static void Clear()
        {
            Active = false;
            TempAnomaly = 0f; WetDay = false; FrostToday = false; RainRatioThisMonth = 1f; RainRatioLastMonth = 1f; WeatherDaysThisMonth = 0;
            SnowFalling = false; SnowIntensity = 0f; SnowFromClimate = false; SnowLying = false; GroundSnow = 0f; RoadSnow = false;
        }

        internal static void RaiseSeasonChanged()
        {
            Raise(SeasonChanged);
        }

        internal static void RaiseNoticePosted()
        {
            Raise(NoticePosted);
        }

        static void Raise(Action a)
        {
            if (a == null) return;
            foreach (Delegate d in a.GetInvocationList())
            {
                try { ((Action)d)(); }
                catch (Exception ex) { Debug.LogWarning("[DynamicClimate] board listener failed: " + ex.Message); }
            }
        }
    }
}
