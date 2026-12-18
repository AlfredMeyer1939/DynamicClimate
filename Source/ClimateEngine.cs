using System;
using System.Collections.Generic;
using ColossalFramework;
using ColossalFramework.Plugins;
using UnityEngine;

namespace DynamicClimate
{
    public enum SeasonKind { Spring, Summer, Autumn, Winter, Cool, Hot, Wet }

    /// <summary>
    /// The heart of the mod. Runs on the simulation thread (see ClimateThreading).
    /// It only changes the climate settings (WeatherProperties) and the *target* weather values;
    /// the game itself moves the current values towards them, so the weather changes naturally.
    /// </summary>
    public class ClimateEngine
    {
        public static ClimateEngine Instance;

        // ---- values loaded from / saved to the city save (see ClimateSerializer)
        public static float LoadedWarming = -1f;
        public static List<float> LoadedHistory;

        // ---- state
        public CityClimate City;
        public float Pos;              // position in the year in months (0 = 1 Jan)
        public int Year;               // season-year counter (game year in date mode)
        public float Warming;          // C added by pollution
        public List<float> History = new List<float>(); // warming at the end of each year
        public float PollutionIndex;   // 0 = clean, 1 = very polluted (can go a bit higher)
        public float GroundPollutionRaw;
        public float FossilRaw;
        public float CoolingFactor = 1f;
        /// <summary>Read by the Harmony patch on the simulation thread: every building's electricity use is multiplied by this.</summary>
        public static volatile float CoolingNow = 1f;
        public bool ClimateControlPresent;
        public bool WinterMap;
        public float NormalMax, NormalMin, WarmNow;

        // ---- snow on maps that are not winter maps (see SnowVisuals)
        // Falling snow and white ground for everyone; snow on roads (a Snowfall game feature) for Snowfall owners only.
        public bool SnowAnywhere;          // the feature is on for this city
        public bool RoadSnowAllowed;       // Snowfall is owned
        public bool SnowSettled;           // frost has lasted long enough for snow to lie
        public volatile bool SnowFalling;  // precipitation is drawn as snow
        public volatile bool RoadSnow;     // roads collect snow (the game's own winter road snow)
        public volatile float GroundSnow;  // 0 = green, 1 = white ground
        public float FreezeCycles;         // how long it has kept snowing below 0 C, in day/night cycles

        // ---- weather test panel (set from the UI thread, used on the simulation thread)
        public volatile int PreviewMonth = -1; // 0-11: use this month's climate instead of the date (no warming, no notices)
        volatile int forcedWeather;            // 0 none, 1 clear, 2 rain, 3 storm, 4 fog, 5 snow
        volatile int forcedRequest = -1;
        uint forcedUntil;
        uint lastSnowFrame;

        // ---- day-to-day weather: a "weather day" lasts a tenth of a day/night cycle or one calendar day,
        // whichever is longer. Vanilla: a tenth of a cycle (measured in game 2026-12-18: a cycle is about
        // 3.5 months on the calendar, so about 11 days). With the Real Time mod
        // (one calendar day per cycle): one calendar day, so the weather then follows the records day by day.
        // Each weather day stands for one real day: rain or dry from the city's rain persistence, and a
        // temperature offset from the city's day-to-day spread (docs/dynamic-climate-spec.md, section 19).
        public float TempAnomaly;          // C added to the normal temperatures today
        public bool WetDay;                // today is a rain (or snow) day
        uint nextWeatherDay;
        DateTime weatherDayStart;
        const uint WeatherDaysPerCycle = 10;
        ColossalFramework.Math.Randomizer weatherRandom = new ColossalFramework.Math.Randomizer(DateTime.Now.Ticks);

        // ---- for farming mods (ClimateBoard version 3): rain this month against the normal, and frost.
        // Counted per weather day; a game month has only about 3 weather days in vanilla, so the ratio moves in big steps.
        public float RainRatioThisMonth = 1f;  // share of rain days this month / the normal share (1 = normal)
        public float RainRatioLastMonth = 1f;
        public int WeatherDaysThisMonth;
        public float MinTempToday = 99f;       // lowest temperature in the current weather day, C
        public bool FrostToday;                // it went down to 0 C or below in the current weather day
        int statMonth = -1, monthWet;
        bool dayOpen, dayWet;
        const float GameSpread = 1.44f;    // SD of the game's own +-2.5 C choice inside the day / night range

        public const string RonyaModName = "Season mod by Ronya";

        bool hasPos;
        float lastPos;
        uint tick;
        float lastTargetRain = -1f;
        float lastHeatPos = -100f;
        int lastWarmStep;
        bool started;

        // original values, restored when the city is unloaded
        WeatherProperties props;
        float oMinDay, oMaxDay, oMinNight, oMaxNight, oMinRain, oMaxRain, oMinFog, oMaxFog;
        int oRainDay, oRainNight, oFogDay, oFogNight, oCloudDay, oCloudNight;
        float fossilRef = 1f;

        const float GroundRef = 400000f; // sum of ground pollution cells (0-255 each) for a "very polluted" city. Tune in game.
        const float RecoveryThreshold = 0.15f;

        public static void Create()
        {
            Instance = new ClimateEngine();
            Instance.Init();
        }

        public static void Destroy()
        {
            if (Instance != null) Instance.Restore();
            Instance = null;
            ClimateBoard.Clear();
        }

        void Init()
        {
            ClimateControlPresent = DetectClimateControl();
            HandOverGroundToRonya(DetectRonya());
            WeatherManager wm = Singleton<WeatherManager>.instance;
            props = wm.m_properties;
            if (props != null)
            {
                oMinDay = props.m_minTemperatureDay; oMaxDay = props.m_maxTemperatureDay;
                oMinNight = props.m_minTemperatureNight; oMaxNight = props.m_maxTemperatureNight;
                oMinRain = props.m_minTemperatureRain; oMaxRain = props.m_maxTemperatureRain;
                oMinFog = props.m_minTemperatureFog; oMaxFog = props.m_maxTemperatureFog;
                oRainDay = props.m_rainProbabilityDay; oRainNight = props.m_rainProbabilityNight;
                oFogDay = props.m_fogProbabilityDay; oFogNight = props.m_fogProbabilityNight;
                oCloudDay = props.m_cloudProbabilityDay; oCloudNight = props.m_cloudProbabilityNight;
                WinterMap = props.m_rainIsSnow;
            }
            if (LoadedWarming >= 0f) Warming = LoadedWarming;
            if (LoadedHistory != null) History = new List<float>(LoadedHistory);
            LoadedWarming = -1f; LoadedHistory = null;
            lastWarmStep = Mathf.FloorToInt(Warming + 0.001f);

            // the size of a coal plant, to judge how much fossil power the city burns
            int coal = 0;
            uint n = (uint)PrefabCollection<BuildingInfo>.LoadedCount();
            for (uint i = 0; i < n; i++)
            {
                BuildingInfo info = PrefabCollection<BuildingInfo>.GetLoaded(i);
                if (info == null) continue;
                PowerPlantAI ai = info.m_buildingAI as PowerPlantAI;
                if (ai == null) continue;
                if (ai.m_resourceType == TransferManager.TransferReason.Coal && ai.m_electricityProduction > coal)
                    coal = ai.m_electricityProduction;
            }
            fossilRef = Mathf.Max(1f, (coal > 0 ? coal : 400) * 4f); // four coal plants at full power
            SnowAnywhere = !WinterMap && Settings.I.SnowAnywhere;
            RoadSnowAllowed = SnowfallOwned();
            ReloadCity();
            started = true;
            Log("started. city=" + City.Id + " winterMap=" + WinterMap + " climateControl=" + ClimateControlPresent + " warming=" + Warming);
        }

        public void ReloadCity()
        {
            Settings s = Settings.I;
            CityClimate c = null;
            if (s.City != "auto") c = ClimateData.Find(s.City);
            if (c == null) c = ClimateData.ForTheme(Singleton<SimulationManager>.instance.m_metaData.m_environment);
            City = c;
            lastTargetRain = -1f;
            TempAnomaly = 0f;
            nextWeatherDay = 0;
            statMonth = -1; monthWet = 0; WeatherDaysThisMonth = 0; dayOpen = false;
            RainRatioThisMonth = 1f; RainRatioLastMonth = 1f; MinTempToday = 99f; FrostToday = false;
        }

        /// <summary>
        /// Season mod by Ronya whitens the ground (and the trees) in winter by itself. When it is enabled,
        /// Dynamic Climate leaves the ground to it (agreed with its author, 2026-12-17), through the same
        /// hand-off other mods use (ClimateBoard.Claim). Checked again on every city load.
        /// </summary>
        static void HandOverGroundToRonya(bool ronya)
        {
            if (ronya)
            {
                if (ClimateBoard.GroundSnowDrawnBy != RonyaModName && ClimateBoard.Claim("groundSnow", RonyaModName))
                    Debug.Log("[DynamicClimate] Season mod by Ronya is enabled: the white ground is left to it");
            }
            else if (ClimateBoard.GroundSnowDrawnBy == RonyaModName) ClimateBoard.Release("groundSnow", RonyaModName);
        }

        static bool DetectRonya()
        {
            try
            {
                foreach (PluginManager.PluginInfo p in Singleton<PluginManager>.instance.GetPluginsInfo())
                {
                    if (!p.isEnabled) continue;
                    ICities.IUserMod m = p.userModInstance as ICities.IUserMod;
                    if (m == null) continue;
                    string ns = m.GetType().Namespace;
                    if (ns == "SeasonalGroundClean") return true;
                    if (m.Name != null && m.Name.IndexOf("Season mod by Ronya", StringComparison.OrdinalIgnoreCase) >= 0) return true;
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[DynamicClimate] plugin scan failed: " + e.Message);
            }
            return false;
        }

        public static bool SnowfallOwned()
        {
            try { return SteamHelper.IsDLCOwned(SteamHelper.DLC.SnowFallDLC); }
            catch (Exception) { return false; }
        }

        static bool DetectClimateControl()
        {
            try
            {
                foreach (PluginManager.PluginInfo p in Singleton<PluginManager>.instance.GetPluginsInfo())
                {
                    if (!p.isEnabled) continue;
                    ICities.IUserMod m = p.userModInstance as ICities.IUserMod;
                    if (m != null && m.Name != null && m.Name.IndexOf("Climate Control", StringComparison.OrdinalIgnoreCase) >= 0)
                        return true;
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[DynamicClimate] plugin scan failed: " + e.Message);
            }
            return false;
        }

        void Restore()
        {
            if (props != null && !ClimateControlPresent)
            {
                props.m_minTemperatureDay = oMinDay; props.m_maxTemperatureDay = oMaxDay;
                props.m_minTemperatureNight = oMinNight; props.m_maxTemperatureNight = oMaxNight;
                props.m_minTemperatureRain = oMinRain; props.m_maxTemperatureRain = oMaxRain;
                props.m_minTemperatureFog = oMinFog; props.m_maxTemperatureFog = oMaxFog;
                props.m_rainProbabilityDay = oRainDay; props.m_rainProbabilityNight = oRainNight;
                props.m_fogProbabilityDay = oFogDay; props.m_fogProbabilityNight = oFogNight;
                props.m_cloudProbabilityDay = oCloudDay; props.m_cloudProbabilityNight = oCloudNight;
            }
            CoolingNow = 1f;
        }

        // ================================================================ simulation step

        public void SimulationTick()
        {
            if (!started) return;
            tick++;
            try
            {
                WatchRainRoll();
                if ((tick & 63) != 0) return;
                UpdatePosition();
                UpdateWeatherDay();
                if ((tick & 1023) == 0) MeasurePollution();
                ApplyClimate();
                UpdateForcedWeather();
                UpdateSnow();
                UpdateCooling();
                ClimateBoard.Publish(this);
            }
            catch (Exception e)
            {
                Debug.LogError("[DynamicClimate] " + e);
                started = false; // stop instead of spamming the log every tick
            }
        }

        void UpdatePosition()
        {
            SimulationManager sm = Singleton<SimulationManager>.instance;
            Settings s = Settings.I;
            float pos;
            int year;
            if (DynamicClimateMod.ShowSeasonModeOption && s.CycleMode)
            {
                double cycles = sm.m_currentFrameIndex / (double)SimulationManager.DAYTIME_FRAMES;
                int per = Mathf.Max(1, s.CyclesPerYear);
                year = (int)(cycles / per);
                pos = (float)((cycles - year * (double)per) / per * 12.0);
            }
            else
            {
                DateTime d = sm.m_currentGameTime;
                int days = DateTime.DaysInMonth(d.Year, d.Month);
                pos = (d.Month - 1) + ((d.Day - 1) + (float)d.TimeOfDay.TotalDays) / days;
                year = d.Year;
            }

            if (PreviewMonth >= 0)
            {
                Pos = PreviewMonth + 0.5f;  // climate of the chosen month; time keeps running underneath
                return;
            }

            if (hasPos)
            {
                float dpos = pos - lastPos;
                if (year > Year || (year == Year && dpos < -6f)) dpos += 12f;
                if (dpos > 0f && dpos < 1f)
                {
                    StepWarming(dpos / 12f);
                    Notices.CheckEvents(this, lastPos, pos);
                }
                if (year > Year)
                {
                    History.Add(Warming);
                    if (History.Count > 100) History.RemoveAt(0);
                }
            }
            hasPos = true;
            lastPos = pos;
            Pos = pos;
            Year = year;
        }

        // ================================================================ warming

        void MeasurePollution()
        {
            NaturalResourceManager nr = Singleton<NaturalResourceManager>.instance;
            NaturalResourceManager.ResourceCell[] cells = nr.m_naturalResources;
            long sum = 0;
            for (int i = 0; i < cells.Length; i++) sum += cells[i].m_pollution;
            GroundPollutionRaw = sum;

            float fossil = 0f;
            int plants = 0, idle = 0;   // fossil plants counted / skipped (off, destroyed, abandoned), for the debug log
            Building[] b = Singleton<BuildingManager>.instance.m_buildings.m_buffer;
            for (int i = 1; i < b.Length; i++)
            {
                // only plants that run now: not switched off, destroyed, burnt down or abandoned
                const Building.Flags gone = Building.Flags.Deleted | Building.Flags.Abandoned | Building.Flags.BurnedDown | Building.Flags.Collapsed;
                if ((b[i].m_flags & (Building.Flags.Created | Building.Flags.Deleted)) != Building.Flags.Created) continue;
                BuildingInfo info = b[i].Info;
                if (info == null) continue;
                PowerPlantAI ai = info.m_buildingAI as PowerPlantAI;
                if (ai == null || !IsFossil(ai.m_resourceType)) continue;
                if ((b[i].m_flags & gone) != 0 || (b[i].m_flags & Building.Flags.Active) == 0 || b[i].m_productionRate == 0) { idle++; continue; }
                plants++;
                fossil += ai.m_electricityProduction * b[i].m_productionRate / 100f;
            }
            FossilRaw = fossil;

            float g = Mathf.Clamp(sum / GroundRef, 0f, 2f);
            float f = Mathf.Clamp(fossil / fossilRef, 0f, 2f);
            PollutionIndex = Mathf.Clamp(0.6f * g + 0.4f * f, 0f, 1.5f);
            Log("pollution ground=" + sum + " fossil=" + fossil.ToString("0") + "/" + fossilRef.ToString("0") + " index=" + PollutionIndex.ToString("0.00") + " warming=" + Warming.ToString("0.000")
                + " plants=" + plants + " idle=" + idle
                + " | snow t=" + CurrentTemperature.ToString("0.0") + " falling=" + SnowFalling + " rain=" + Singleton<WeatherManager>.instance.m_currentRain.ToString("0.00")
                + " frostSnow=" + FreezeCycles.ToString("0.00") + " settled=" + SnowSettled + " ground=" + GroundSnow.ToString("0.00"));
        }

        static bool IsFossil(TransferManager.TransferReason r)
        {
            return r == TransferManager.TransferReason.Coal || r == TransferManager.TransferReason.Oil
                || r == TransferManager.TransferReason.Petrol || r == TransferManager.TransferReason.Petroleum;
        }

        void StepWarming(float years)
        {
            Settings s = Settings.I;
            if (!s.Warming) return;
            float d = PollutionIndex * s.WarmingSpeed * years; // very polluted city: +1 C a year
            if (PollutionIndex < RecoveryThreshold && s.Recovery > 0)
            {
                float rate = s.Recovery == 1 ? 0.1f : 0.3f;   // C per year
                d -= rate * years * (1f - PollutionIndex / RecoveryThreshold);
            }
            Warming = Mathf.Clamp(Warming + d, 0f, s.WarmingCap);
            int step = Mathf.FloorToInt(Warming + 0.001f);
            if (step > lastWarmStep) Notices.WarmingStep(this, step);
            lastWarmStep = step;
        }

        public float WarmingAt(float pos)
        {
            if (!Settings.I.Warming) return 0f;
            // the city's own warming = world warming x latitude factor x season factor
            return Warming * Settings.I.GetLatFactor(City) * ClimateData.Seasonal(Settings.I.GetWarmFactors(City), pos);
        }

        // ================================================================ weather

        void ApplyClimate()
        {
            CityClimate c = City;
            NormalMax = ClimateData.Monthly(c.Max, Pos);
            NormalMin = ClimateData.Monthly(c.Min, Pos);
            WarmNow = WarmingAt(Pos);
            if (props == null || ClimateControlPresent) return;

            Settings s = Settings.I;
            float tmax = NormalMax + WarmNow + TempAnomaly;
            float tmin = NormalMin + WarmNow + TempAnomaly;
            float range = Mathf.Max(1f, tmax - tmin);
            props.m_minTemperatureDay = tmax - 2.5f; props.m_maxTemperatureDay = tmax + 2.5f;
            props.m_minTemperatureNight = tmin - 2.5f; props.m_maxTemperatureNight = tmin + 2.5f;
            float rainT = tmin + 0.45f * range;
            props.m_minTemperatureRain = rainT - 2f; props.m_maxTemperatureRain = rainT + 2f;
            float fogT = tmin + 0.25f * range;
            props.m_minTemperatureFog = fogT - 2f; props.m_maxTemperatureFog = fogT + 2f;

            // how often it rains: the share of rain days in the month (the game re-rolls the weather now and then).
            // With day-to-day weather on, Dynamic Climate decides each weather day itself and the game's own
            // re-rolls simply follow it (100 on a rain day, 0 on a dry day).
            float p = RainShare(tmax, tmin) * 100f;
            if (s.DayToDay && forcedWeather == 0) p = WetDay ? 100f : 0f;
            int rain = Mathf.Clamp(Mathf.RoundToInt(p), 0, 100);
            props.m_rainProbabilityDay = rain;
            props.m_rainProbabilityNight = rain;
            int cloud = Mathf.Clamp(Mathf.RoundToInt(rain * 1.2f + 15f), 0, 95);
            props.m_cloudProbabilityDay = cloud;
            props.m_cloudProbabilityNight = cloud;
            props.m_fogProbabilityDay = Mathf.Clamp(Mathf.RoundToInt(oFogDay * s.Fog), 0, 100);
            props.m_fogProbabilityNight = Mathf.Clamp(Mathf.RoundToInt(oFogNight * s.Fog), 0, 100);
        }

        /// <summary>The share of rain days now (0 - 1), with the player's rain / snow settings.</summary>
        float RainShare(float tmax, float tmin)
        {
            Settings s = Settings.I;
            float days = ClimateData.Monthly(City.RainDays, Pos) * City.RainDayScale;
            float p = Mathf.Clamp01(days / 30.4f);
            if (WinterMap)
            {
                // on winter maps all precipitation is drawn as snow, so keep it to the cold part of the year
                float mean = (tmax + tmin) * 0.5f;
                p *= Mathf.Clamp01((3f - mean) / 3f) * s.Snow;
            }
            else p *= s.Rain;
            return Mathf.Clamp01(p);
        }

        /// <summary>
        /// A new weather day: decide rain or dry from the city's rain persistence (scaled so that the share of
        /// rain days stays as in the monthly data), and move the temperature offset with the city's day-to-day
        /// spread and carry-over. Runs a few times per day/night cycle.
        /// </summary>
        void UpdateWeatherDay()
        {
            if (props == null) return;
            SimulationManager sm = Singleton<SimulationManager>.instance;
            uint f = sm.m_currentFrameIndex;
            DateTime now = sm.m_currentGameTime;
            uint len = (uint)SimulationManager.DAYTIME_FRAMES / WeatherDaysPerCycle;
            // nextWeatherDay == 0: just started. A big gap or the date going back: a save was loaded - start over.
            bool started0 = nextWeatherDay == 0;
            bool framesDone = started0 || f >= nextWeatherDay || nextWeatherDay - f > len;
            bool dateDone = started0 || now < weatherDayStart || (now - weatherDayStart).TotalDays >= 1.0;
            if (!(framesDone && dateDone)) { TrackToday(); return; }
            nextWeatherDay = f + len;
            if (nextWeatherDay == 0) nextWeatherDay = 1;
            weatherDayStart = now;
            CloseDay();
            if (ClimateControlPresent) { TrackToday(); return; }
            if (!Settings.I.DayToDay || PreviewMonth >= 0)
            {
                TempAnomaly = 0f;
                TrackToday();
                return;
            }
            CityClimate c = City;
            // temperature: the game already spreads its choice by about +-2.5 C; add the rest of the real spread
            float sd = ClimateData.Monthly(c.TempSd, Pos);
            float carry = Mathf.Clamp(ClimateData.Monthly(c.TempR1, Pos), 0f, 0.95f);
            float extra = Mathf.Sqrt(Mathf.Max(0f, sd * sd - GameSpread * GameSpread));
            TempAnomaly = carry * TempAnomaly + Mathf.Sqrt(1f - carry * carry) * extra * Gauss(ref weatherRandom);
            TempAnomaly = Mathf.Clamp(TempAnomaly, -3f * sd, 3f * sd);

            // rain: a two-state chain (rain after rain / rain after dry). Keep the city's persistence
            // (d = P(rain after rain) - P(rain after dry)) and set the chances so that the share of rain days
            // comes out exactly as in the monthly data and the player's rain setting: share = pdw / (1 - d).
            float share = RainShare(NormalMax + WarmNow + TempAnomaly, NormalMin + WarmNow + TempAnomaly);
            float d = Mathf.Clamp(ClimateData.Monthly(c.RainPww, Pos) - ClimateData.Monthly(c.RainPdw, Pos), 0f, 0.9f);
            float pdw = Mathf.Clamp01(share * (1f - d));
            float pww = Mathf.Clamp01(pdw + d);
            if (share <= 0f) pww = 0f;
            float chance = WetDay ? pww : pdw;
            bool wet = weatherRandom.Int32(10000) < chance * 10000f;
            if (forcedWeather == 0 && wet != WetDay)
            {
                WeatherManager wm = Singleton<WeatherManager>.instance;
                if (wet)
                {
                    wm.m_targetRain = 0.5f;                              // WatchRainRoll picks the strength for the season
                    wm.m_targetCloud = Mathf.Max(wm.m_targetCloud, 0.85f);
                }
                else wm.m_targetRain = 0f;
            }
            WetDay = wet;
            TrackToday();
            if (Settings.I.DebugLog)
                Log("weather day: " + (wet ? "rain" : "dry") + " chance=" + chance.ToString("0.00") + " share=" + share.ToString("0.00")
                    + " anomaly=" + TempAnomaly.ToString("+0.0;-0.0") + " sd=" + sd.ToString("0.0"));
        }

        /// <summary>The weather day that just ended counts towards this month's rain.</summary>
        void CloseDay()
        {
            if (dayOpen && PreviewMonth < 0)
            {
                RollMonth();
                WeatherDaysThisMonth++;
                if (dayWet) monthWet++;
                float normal = Mathf.Clamp01(ClimateData.Monthly(City.RainDays, Pos) * City.RainDayScale / 30.4f);
                if (normal > 0.001f) RainRatioThisMonth = Mathf.Clamp(monthWet / (WeatherDaysThisMonth * normal), 0f, 5f);
                else RainRatioThisMonth = monthWet > 0 ? 5f : 1f;
            }
            dayOpen = true;
            dayWet = false;
            MinTempToday = CurrentTemperature;
            FrostToday = MinTempToday <= 0f;
        }

        /// <summary>Follows the current weather day: lowest temperature, frost, and whether it rained.</summary>
        void TrackToday()
        {
            if (PreviewMonth >= 0) return;
            RollMonth();
            float t = CurrentTemperature;
            if (t < MinTempToday) MinTempToday = t;
            FrostToday = MinTempToday <= 0f;
            bool ours = Settings.I.DayToDay && !ClimateControlPresent && forcedWeather == 0;
            if (ours ? WetDay : Singleton<WeatherManager>.instance.m_currentRain > 0.05f) dayWet = true;
        }

        void RollMonth()
        {
            int m = Mathf.Clamp((int)Mathf.Floor(Pos), 0, 11);
            if (m == statMonth) return;
            if (statMonth >= 0) RainRatioLastMonth = WeatherDaysThisMonth > 0 ? RainRatioThisMonth : 1f;
            statMonth = m;
            monthWet = 0;
            WeatherDaysThisMonth = 0;
            RainRatioThisMonth = 1f;
        }

        static float Gauss(ref ColossalFramework.Math.Randomizer r)
        {
            float u1 = (r.Int32(1000000) + 1) / 1000001f;
            float u2 = r.Int32(1000000) / 1000000f;
            return Mathf.Sqrt(-2f * Mathf.Log(u1)) * Mathf.Cos(2f * Mathf.PI * u2);
        }

        /// <summary>
        /// When the game picks a new rain strength, reshape it for the season:
        /// thunder (strength above 0.8) is common in hot months, the typhoon and monsoon seasons,
        /// and rare in the rainy season of Japan (long, gentle rain) and in winter.
        /// </summary>
        void WatchRainRoll()
        {
            if (ClimateControlPresent || props == null) return;
            WeatherManager wm = Singleton<WeatherManager>.instance;
            float t = wm.m_targetRain;
            if (forcedWeather != 0) { lastTargetRain = t; return; }
            if (t == lastTargetRain) return;
            if (t > 0f && lastTargetRain >= 0f)
            {
                float heavy = 0.27f * Settings.I.Thunder;            // the game's own chance of a storm
                if (NormalMax + WarmNow >= 25f) heavy *= 1.5f;
                else if (NormalMax + WarmNow < 10f) heavy *= 0.3f;
                if (In(PeriodKind.Tsuyu)) heavy *= 0.4f;
                if (In(PeriodKind.Typhoon)) heavy *= 2.5f;
                if (In(PeriodKind.Rainy)) heavy *= 1.5f;
                if (SnowFalling) heavy = 0f;                         // no thunder snow
                heavy = Mathf.Clamp01(heavy);
                bool storm = weatherRandom.Int32(10000) < heavy * 10000f;
                if (In(PeriodKind.Tsuyu) && !storm) t = 0.25f + weatherRandom.Int32(3000) * 0.0001f;      // 0.25 - 0.55
                else if (storm) t = 0.82f + weatherRandom.Int32(1800) * 0.0001f;                           // 0.82 - 1.00
                else t = 0.25f + weatherRandom.Int32(5400) * 0.0001f;                                      // 0.25 - 0.79
                wm.m_targetRain = t;
            }
            lastTargetRain = t;
        }

        public bool In(PeriodKind k)
        {
            List<Period> ps = City.Periods;
            for (int i = 0; i < ps.Count; i++)
                if (ps[i].Kind == k && ps[i].Contains(Pos)) return true;
            return false;
        }

        // ================================================================ weather test panel

        /// <summary>Called from the UI. 0 = back to normal; otherwise the weather is held for one day/night cycle.</summary>
        public void ForceWeather(int kind)
        {
            forcedRequest = kind;
        }

        void UpdateForcedWeather()
        {
            SimulationManager sm = Singleton<SimulationManager>.instance;
            int req = forcedRequest;
            if (req >= 0)
            {
                forcedRequest = -1;
                forcedWeather = req;
                forcedUntil = sm.m_currentFrameIndex + SimulationManager.DAYTIME_FRAMES;
                Log("test weather " + req);
            }
            int k = forcedWeather;
            if (k == 0) return;
            if (sm.m_currentFrameIndex > forcedUntil) { forcedWeather = 0; return; }
            WeatherManager wm = Singleton<WeatherManager>.instance;
            switch (k)
            {
                case 1: wm.m_targetRain = 0f; wm.m_targetFog = 0f; wm.m_targetCloud = 0.1f; break;
                case 2: wm.m_targetRain = 0.6f; wm.m_targetFog = 0f; wm.m_targetCloud = 0.9f; break;
                case 3: wm.m_targetRain = 1f; wm.m_targetFog = 0f; wm.m_targetCloud = 1f; break;
                case 4: wm.m_targetRain = 0f; wm.m_targetFog = 0.8f; wm.m_targetCloud = 0.5f; break;
                case 5: wm.m_targetRain = 0.7f; wm.m_targetFog = 0f; wm.m_targetCloud = 0.9f; break;
            }
        }

        public bool ForcedSnow
        {
            get { return forcedWeather == 5; }
        }

        // ================================================================ snow on any map

        /// <summary>
        /// Below SnowTemp the precipitation turns to snow. After it has snowed below 0 C for a while the roads start to
        /// collect snow and the ground turns white while it snows; above 0 C it melts again.
        /// </summary>
        void UpdateSnow()
        {
            uint frame = Singleton<SimulationManager>.instance.m_currentFrameIndex;
            float dt = lastSnowFrame == 0 ? 0f : (frame - lastSnowFrame) / (float)SimulationManager.DAYTIME_FRAMES; // in cycles
            lastSnowFrame = frame;
            if (dt < 0f || dt > 0.1f) dt = 0f;
            if (!SnowAnywhere || ClimateControlPresent) { SnowFalling = false; SnowSettled = false; RoadSnow = false; GroundSnow = 0f; return; }

            Settings s = Settings.I;
            float t = CurrentTemperature;
            if (SnowFalling) { if (t > s.SnowTemp + 1f) SnowFalling = false; }
            else if (t <= s.SnowTemp) SnowFalling = true;
            if (ForcedSnow) { SnowFalling = true; SnowSettled = true; }   // test panel: snow whatever the temperature

            // snow settles after it has kept snowing below 0 C for a while (half a day/night cycle by default)
            float rainNow = Singleton<WeatherManager>.instance.m_currentRain;
            if (t < 0f && SnowFalling && rainNow > 0.05f) FreezeCycles += dt;
            else FreezeCycles = Mathf.Max(0f, FreezeCycles - dt * 4f);

            if (!SnowSettled && FreezeCycles >= s.SnowStickCycles) { SnowSettled = true; Log("snow settles: it snowed below 0 C for " + FreezeCycles.ToString("0.00") + " day/night cycles"); }
            else if (SnowSettled && !ForcedSnow && t > 0.5f && GroundSnow <= 0.01f) SnowSettled = false;
            RoadSnow = SnowSettled && RoadSnowAllowed && s.SnowRoads;

            float rain = Singleton<WeatherManager>.instance.m_currentRain;
            float g = GroundSnow;
            if (SnowSettled && SnowFalling && rain > 0.05f) g += dt * rain * 2f;      // heavy snow: white in half a cycle
            if (t > 0f && !ForcedSnow) g -= dt * t * 0.5f;                                        // +4 C melts it in half a cycle
            else if (rain <= 0.05f) g -= dt * 0.05f;                                // dry frost: very slow
            GroundSnow = Mathf.Clamp01(g);
        }

        // ================================================================ cooling electricity

        public float CurrentTemperature
        {
            get
            {
                float t = Singleton<WeatherManager>.instance.m_currentTemperature;
                if (ClimateControlPresent) t += WarmNow; // Climate Control sets the base temperature; add our warming on top
                return t;
            }
        }

        void UpdateCooling()
        {
            Settings s = Settings.I;
            float f = 1f;
            if (s.Cooling)
            {
                float per = s.CoolingStrength == 0 ? 0.02f : (s.CoolingStrength == 2 ? 0.04f : 0.03f);
                float max = s.CoolingStrength == 0 ? 0.25f : (s.CoolingStrength == 2 ? 0.6f : 0.4f);
                f = 1f + Mathf.Clamp((CurrentTemperature - 25f) * per, 0f, max);
            }
            // air conditioners: every building uses f times its usual electricity (see Patcher)
            if (!PatchState.Active) f = 1f;
            CoolingFactor = f;
            CoolingNow = f;
        }

        // ================================================================ helpers for UI / board

        public SeasonKind Season
        {
            get { return SeasonAt(Pos); }
        }

        public SeasonKind SeasonAt(float pos)
        {
            int m = ((int)Mathf.Floor(pos) % 12 + 12) % 12; // 0 = Jan
            if (City.Tropical && City.TropicalSeason != null && City.TropicalSeason.Length == 12)
                return City.TropicalSeason[m];
            SeasonKind k;
            if (m >= 2 && m <= 4) k = SeasonKind.Spring;
            else if (m >= 5 && m <= 7) k = SeasonKind.Summer;
            else if (m >= 8 && m <= 10) k = SeasonKind.Autumn;
            else k = SeasonKind.Winter;
            if (City.Southern)
            {
                if (k == SeasonKind.Spring) k = SeasonKind.Autumn;
                else if (k == SeasonKind.Autumn) k = SeasonKind.Spring;
                else if (k == SeasonKind.Summer) k = SeasonKind.Winter;
                else k = SeasonKind.Summer;
            }
            return k;
        }

        /// <summary>A heatwave is a day 5 C hotter than the usual top temperature of the city's hottest month.</summary>
        public float HeatwaveLine
        {
            get
            {
                float m = City.Max[0];
                for (int i = 1; i < 12; i++) if (City.Max[i] > m) m = City.Max[i];
                return m + 5f;
            }
        }

        public bool Heatwave
        {
            get { return CurrentTemperature >= HeatwaveLine; }
        }

        public bool HeatNoticeDue(float pos)
        {
            float d = pos - lastHeatPos;
            if (d < 0f) d += 12f;
            return d > 1f || lastHeatPos < -50f;
        }

        public void MarkHeatNotice(float pos) { lastHeatPos = pos; }

        public static void Log(string msg)
        {
            if (Settings.I.DebugLog) Debug.Log("[DynamicClimate] " + msg);
        }
    }
}
