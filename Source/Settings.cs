using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace DynamicClimate
{
    /// <summary>Global settings stored as key=value lines (same for every city save).</summary>
    public class Settings
    {
        // language: 0 = follow the game, 1 = Japanese, 2 = English
        public int Language = 0;

        // climate
        public string City = "auto";        // "auto" or a preset id (an old "custom" falls back to the map theme)
        public bool CycleMode = false;      // false = use the game's date month (only read while DynamicClimateMod.ShowSeasonModeOption is true)
        public int CyclesPerYear = 12;

        // warming
        public bool Warming = true;
        public float WarmingSpeed = 1f;     // x0.25 - x4
        public float WarmingCap = 3f;       // world warming cap, +1 - +12 C
        public int Recovery = 1;            // 0 = off, 1 = slow, 2 = normal
        public Dictionary<string, float[]> WarmFactors = new Dictionary<string, float[]>();
        public Dictionary<string, float> LatFactors = new Dictionary<string, float>();

        // electricity
        public bool Cooling = true;
        public int CoolingStrength = 1;     // 0 weak, 1 medium, 2 strong

        // weather (1 = 100 %)
        public float Rain = 1f;
        public float Snow = 1f;
        public float Fog = 1f;
        public float Thunder = 1f;
        public bool DayToDay = true;        // day-to-day weather from the city's records (rain persistence, temperature spread)

        // snow on maps that are not winter maps (needs Snowfall)
        public bool SnowAnywhere = true;
        public float SnowTemp = 5f;          // snow instead of rain at or below this, C
        public float SnowStickCycles = 0.1f; // snowfall below 0 C this long (day/night cycles; 0.1 = about 4-5 calendar days) before snow settles
        public bool SnowGround = true;       // white ground while snow lies
        public float SnowCool = 0.75f;
        public string SnowColor = "";        // tuning: "r,g,b" (0-255, linear) used instead of SnowCool when set       // 0 = plain white texture, 1 = strongly blue texture (the game draws grass warm, so a blue texture shows as white)
        public bool SnowRoads = true;        // snow on roads (only with Snowfall)

        // notices
        public bool Chirps = true;
        public int ScreenNotices = 0;       // 0 = auto (on only when the chirper is hidden), 1 = on, 2 = off
        public int NoticeLead = 1;          // 0 = 2 weeks, 1 = 1 month, 2 = 2 months

        // display
        public int Unit = 0;                // 0 = follow the game, 1 = C, 2 = F
        public float LabelX = -1f;
        public float LabelY = -1f;
        public bool DebugLog = false;

        static Settings instance;

        public static Settings I
        {
            get
            {
                if (instance == null)
                {
                    instance = new Settings();
                    instance.Load();
                }
                return instance;
            }
        }

        static string FilePath
        {
            get { return Path.Combine(ColossalFramework.IO.DataLocation.localApplicationData, "DynamicClimateSettings.txt"); }
        }

        public float NoticeLeadMonths
        {
            get { return NoticeLead == 0 ? 0.5f : (NoticeLead == 2 ? 2f : 1f); }
        }

        /// <summary>Seasonal warming factors for a city: the user's values if set, otherwise the preset's.</summary>
        public float[] GetWarmFactors(CityClimate c)
        {
            float[] f;
            if (WarmFactors.TryGetValue(c.Id, out f) && f != null && f.Length == 4) return f;
            return c.WarmFactor;
        }

        public void SetWarmFactor(CityClimate c, int season, float value)
        {
            float[] f;
            if (!WarmFactors.TryGetValue(c.Id, out f) || f == null || f.Length != 4)
            {
                f = (float[])c.WarmFactor.Clone();
                WarmFactors[c.Id] = f;
            }
            f[season] = value;
        }

        /// <summary>Latitude factor for a city: the user's value if set, otherwise worked out from the latitude.</summary>
        public float GetLatFactor(CityClimate c)
        {
            float f;
            if (LatFactors.TryGetValue(c.Id, out f)) return f;
            return c.LatFactor;
        }

        public void SetLatFactor(CityClimate c, float value)
        {
            LatFactors[c.Id] = value;
        }

        static float F(string v, float def)
        {
            float r;
            return float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out r) ? r : def;
        }

        static int N(string v, int def)
        {
            int r;
            return int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out r) ? r : def;
        }

        static string S(float v)
        {
            return v.ToString("0.###", CultureInfo.InvariantCulture);
        }

        public void Load()
        {
            try
            {
                if (!File.Exists(FilePath)) return;
                foreach (string line in File.ReadAllLines(FilePath))
                {
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = line.Substring(0, eq).Trim();
                    string v = line.Substring(eq + 1).Trim();
                    if (k.StartsWith("WarmFactor."))
                    {
                        string[] p = v.Split(',');
                        if (p.Length == 4)
                        {
                            float[] f = new float[4];
                            for (int i = 0; i < 4; i++) f[i] = Mathf.Clamp(F(p[i], 1f), 0f, 3f);
                            WarmFactors[k.Substring(11)] = f;
                        }
                        continue;
                    }
                    if (k.StartsWith("LatFactor."))
                    {
                        LatFactors[k.Substring(10)] = Mathf.Clamp(F(v, 1f), 0f, 4f);
                        continue;
                    }
                    switch (k)
                    {
                        case "Language": Language = N(v, Language); break;
                        case "City": City = v; break;
                        case "CycleMode": CycleMode = v == "1"; break;
                        case "CyclesPerYear": CyclesPerYear = Mathf.Clamp(N(v, CyclesPerYear), 1, 400); break;
                        case "Warming": Warming = v == "1"; break;
                        case "WarmingSpeed": WarmingSpeed = Mathf.Clamp(F(v, WarmingSpeed), 0.25f, 4f); break;
                        case "WarmingCap": WarmingCap = Mathf.Clamp(F(v, WarmingCap), 1f, 12f); break;
                        case "Recovery": Recovery = Mathf.Clamp(N(v, Recovery), 0, 2); break;
                        case "Cooling": Cooling = v == "1"; break;
                        case "CoolingStrength": CoolingStrength = Mathf.Clamp(N(v, CoolingStrength), 0, 2); break;
                        case "Rain": Rain = Mathf.Clamp(F(v, Rain), 0f, 2f); break;
                        case "Snow": Snow = Mathf.Clamp(F(v, Snow), 0f, 2f); break;
                        case "Fog": Fog = Mathf.Clamp(F(v, Fog), 0f, 2f); break;
                        case "Thunder": Thunder = Mathf.Clamp(F(v, Thunder), 0f, 2f); break;
                        case "DayToDay": DayToDay = v == "1"; break;
                        case "SnowAnywhere": SnowAnywhere = v == "1"; break;
                        case "SnowTemp": SnowTemp = Mathf.Clamp(F(v, SnowTemp), -5f, 10f); break;
                        case "SnowStickCycles": SnowStickCycles = Mathf.Clamp(F(v, SnowStickCycles), 0f, 5f); break;
                        case "SnowGround": SnowGround = v == "1"; break;
                        case "SnowCool": SnowCool = Mathf.Clamp(F(v, SnowCool), 0f, 1f); break;
                        case "SnowColor": SnowColor = v.Trim(); break;
                        case "SnowRoads": SnowRoads = v == "1"; break;
                        case "Chirps": Chirps = v == "1"; break;
                        case "ScreenNotices": ScreenNotices = Mathf.Clamp(N(v, ScreenNotices), 0, 2); break;
                        case "NoticeLead": NoticeLead = Mathf.Clamp(N(v, NoticeLead), 0, 2); break;
                        case "Unit": Unit = Mathf.Clamp(N(v, Unit), 0, 2); break;
                        case "LabelX": LabelX = F(v, LabelX); break;
                        case "LabelY": LabelY = F(v, LabelY); break;
                        case "DebugLog": DebugLog = v == "1"; break;
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[DynamicClimate] settings load failed: " + e);
            }
        }

        public void Save()
        {
            try
            {
                List<string> l = new List<string>();
                l.Add("Language=" + Language);
                l.Add("City=" + City);
                l.Add("CycleMode=" + (CycleMode ? "1" : "0"));
                l.Add("CyclesPerYear=" + CyclesPerYear);
                l.Add("Warming=" + (Warming ? "1" : "0"));
                l.Add("WarmingSpeed=" + S(WarmingSpeed));
                l.Add("WarmingCap=" + S(WarmingCap));
                l.Add("Recovery=" + Recovery);
                foreach (KeyValuePair<string, float[]> kv in WarmFactors)
                {
                    if (kv.Value == null || kv.Value.Length != 4) continue;
                    l.Add("WarmFactor." + kv.Key + "=" + S(kv.Value[0]) + "," + S(kv.Value[1]) + "," + S(kv.Value[2]) + "," + S(kv.Value[3]));
                }
                foreach (KeyValuePair<string, float> kv in LatFactors)
                    l.Add("LatFactor." + kv.Key + "=" + S(kv.Value));
                l.Add("Cooling=" + (Cooling ? "1" : "0"));
                l.Add("CoolingStrength=" + CoolingStrength);
                l.Add("Rain=" + S(Rain));
                l.Add("Snow=" + S(Snow));
                l.Add("Fog=" + S(Fog));
                l.Add("Thunder=" + S(Thunder));
                l.Add("DayToDay=" + (DayToDay ? "1" : "0"));
                l.Add("SnowAnywhere=" + (SnowAnywhere ? "1" : "0"));
                l.Add("SnowTemp=" + S(SnowTemp));
                l.Add("SnowStickCycles=" + S(SnowStickCycles));
                l.Add("SnowGround=" + (SnowGround ? "1" : "0"));
                l.Add("SnowCool=" + S(SnowCool));
                if (SnowColor.Length > 0) l.Add("SnowColor=" + SnowColor);
                l.Add("SnowRoads=" + (SnowRoads ? "1" : "0"));
                l.Add("Chirps=" + (Chirps ? "1" : "0"));
                l.Add("ScreenNotices=" + ScreenNotices);
                l.Add("NoticeLead=" + NoticeLead);
                l.Add("Unit=" + Unit);
                l.Add("LabelX=" + S(LabelX));
                l.Add("LabelY=" + S(LabelY));
                l.Add("DebugLog=" + (DebugLog ? "1" : "0"));
                File.WriteAllLines(FilePath, l.ToArray());
            }
            catch (Exception e)
            {
                Debug.LogWarning("[DynamicClimate] settings save failed: " + e);
            }
        }
    }
}
