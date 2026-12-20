// Dynamic Climate & Seasons - seasons, temperature, weather and global warming for Cities: Skylines (CS1)
// NOTE: built with the C# 3 compiler (see build.ps1): no string interpolation, no "?.",
// no expression-bodied members, no optional parameters.
// No HarmonyLib types in this file (see Patcher.cs).
using System;
using System.Collections.Generic;
using System.IO;
using CitiesHarmony.API;
using ColossalFramework.UI;
using ICities;
using UnityEngine;

namespace DynamicClimate
{
    public class DynamicClimateMod : IUserMod
    {
        // "How seasons advance" is hidden for now (only "Game date" is used). Set true to bring the option back.
        public static readonly bool ShowSeasonModeOption = false;

        public string Name
        {
            get { return "Dynamic Climate & Seasons"; }
        }

        public string Description
        {
            get { return L.T("四季、気温、天候、街の汚染による温暖化", "Seasons, temperature, weather and pollution-driven global warming"); }
        }

        public void OnEnabled()
        {
            HarmonyHelper.DoOnHarmonyReady(delegate() { Patcher.PatchAll(); });
            WorkshopUpdateRepair.Enable();
        }

        public void OnDisabled()
        {
            WorkshopUpdateRepair.Disable();
            if (HarmonyHelper.IsHarmonyInstalled) Patcher.UnpatchAll();
        }

        int factorIndex;                 // 0 = the climate city chosen above, 1.. = ClimateData.Cities[i - 1]
        UIDropDown factorDropdown;
        UISlider latSlider;
        bool settingFactors;
        UISlider[] factorSliders = new UISlider[4];

        public void OnSettingsUI(UIHelperBase helper)
        {
            Settings s = Settings.I;

            // ---------------------------------------------------------------- general
            UIHelperBase g = helper.AddGroup("Dynamic Climate & Seasons");
            g.AddDropdown(L.T("言語(設定を開き直すと反映)", "Language (reopen the options to apply)"),
                new string[] { L.T("ゲームに合わせる", "Follow the game"), "日本語", "English" }, s.Language,
                delegate(int v) { s.Language = v; s.Save(); });

            // ---------------------------------------------------------------- climate
            g = helper.AddGroup(L.T("気候", "Climate"));
            List<string> ids = new List<string>();
            List<string> names = new List<string>();
            ids.Add("auto"); names.Add(L.T("自動(マップのテーマから選ぶ)", "Auto (from the map theme)"));
            foreach (CityClimate c in ClimateData.Cities) { ids.Add(c.Id); names.Add(c.Name(L.Ja)); }
            int sel = Mathf.Max(0, ids.IndexOf(s.City));
            g.AddDropdown(L.T("都市", "City"), names.ToArray(), sel, delegate(int v)
            {
                s.City = ids[Mathf.Clamp(v, 0, ids.Count - 1)];
                s.Save();
                if (ClimateEngine.Instance != null) ClimateEngine.Instance.ReloadCity();
                RefreshFollowItem();
                if (factorIndex == 0) ShowFactors();
            });
            if (ShowSeasonModeOption)
            {
            g.AddDropdown(L.T("季節の進め方", "How seasons advance"),
                new string[] { L.T("ゲームの日付の月", "Game date (month)"), L.T("1年 = 昼夜○回(下で設定)", "1 year = N day/night cycles (below)") },
                s.CycleMode ? 1 : 0, delegate(int v) { s.CycleMode = v == 1; s.Save(); });
            Slider(g, L.T("1年の昼夜の回数", "Day/night cycles per year"),
                L.T("「1年 = 昼夜○回」のときだけ使います。画面の日付と季節はずれます", "Only used with \"1 year = N cycles\". The date on screen and the season will not match"),
                1f, 60f, 1f, s.CyclesPerYear, "0", false, delegate(float v) { s.CyclesPerYear = Mathf.RoundToInt(v); s.Save(); });
            }

            // ---------------------------------------------------------------- warming
            g = helper.AddGroup(L.T("温暖化", "Global warming"));
            g.AddCheckbox(L.T("温暖化", "Global warming"), s.Warming, delegate(bool v) { s.Warming = v; s.Save(); });
            Slider(g, L.T("速さ", "Speed"), L.T("×1 = 汚染がとても多い街で1年に+1℃", "x1 = a very polluted city warms 1°C a year"),
                0.25f, 4f, 0.25f, s.WarmingSpeed, "x0.00", false, delegate(float v) { s.WarmingSpeed = v; s.Save(); });
            Slider(g, L.T("上限(℃)", "Cap (°C)"), L.T("世界全体の温暖化の上限。都市ごとの上がり方は、これに緯度と季節の係数をかけたもの", "Cap on world warming. Each city warms this much times its latitude and season factors"),
                1f, 12f, 0.5f, s.WarmingCap, "+0.0", false, delegate(float v) { s.WarmingCap = v; s.Save(); });
            g.AddDropdown(L.T("汚染が減ったときの戻り方", "Recovery when pollution drops"),
                new string[] { L.T("戻らない", "Off"), L.T("遅い(1年に-0.1℃)", "Slow (-0.1°C a year)"), L.T("ふつう(1年に-0.3℃)", "Normal (-0.3°C a year)") },
                s.Recovery, delegate(int v) { s.Recovery = v; s.Save(); });

            List<string> cityNames = new List<string>();
            cityNames.Add(FollowItemText());
            foreach (CityClimate c in ClimateData.Cities) cityNames.Add(c.Name(L.Ja));
            factorIndex = 0;
            factorDropdown = g.AddDropdown(L.T("上がりやすさ(緯度・季節)を見る・変える都市", "Warming factors (latitude, season) shown for"), cityNames.ToArray(), 0, delegate(int v)
            {
                factorIndex = Mathf.Clamp(v, 0, ClimateData.Cities.Count);
                ShowFactors();
            }) as UIDropDown;
            latSlider = Slider(g, L.T("緯度の係数", "Latitude factor"),
                L.T("1.0 = 世界平均。北の高い緯度ほど大きく、熱帯ほど小さい。NASAの観測から決めた初期値", "1.0 = world average. Higher in the far north, lower in the tropics. Defaults from NASA observations"),
                0f, 3f, 0.1f, s.GetLatFactor(FactorCityOr0()), "0.0", false, delegate(float v)
                {
                    if (settingFactors) return;
                    if (FactorCity() == null) return;
                    s.SetLatFactor(FactorCity(), v);
                    s.Save();
                });
            string[] seasonNames = { L.T("12〜2月", "Dec-Feb"), L.T("3〜5月", "Mar-May"), L.T("6〜8月", "Jun-Aug"), L.T("9〜11月", "Sep-Nov") };
            for (int i = 0; i < 4; i++)
            {
                int season = i;
                factorSliders[i] = Slider(g, seasonNames[i], L.T("1.0 = 標準。観測から決めた初期値", "1.0 = average. Defaults come from observations"),
                    0f, 2f, 0.1f, s.GetWarmFactors(FactorCityOr0())[i], "0.0", false, delegate(float v)
                    {
                        if (settingFactors) return;
                        if (FactorCity() == null) return;
                        s.SetWarmFactor(FactorCity(), season, v);
                        s.Save();
                    });
            }
            g.AddButton(L.T("この都市を初期値に戻す", "Reset this city to the defaults"), delegate()
            {
                CityClimate fc = FactorCity();
                if (fc == null) return;
                s.WarmFactors.Remove(fc.Id);
                s.LatFactors.Remove(fc.Id);
                s.Save();
                ShowFactors();
            });

            // ---------------------------------------------------------------- electricity
            g = helper.AddGroup(L.T("電気", "Electricity"));
            g.AddCheckbox(L.T("暑いと冷房で電気が増える", "Air conditioning uses more power when hot"), s.Cooling,
                delegate(bool v) { s.Cooling = v; s.Save(); });
            if (!PatchState.Active)
                g.AddButton(L.T("※ 冷房には「Harmony」Modが必要です(ワークショップ)", "Note: air conditioning needs the \"Harmony\" mod (Workshop)"), delegate()
                {
                    Application.OpenURL("https://steamcommunity.com/sharedfiles/filedetails/?id=2040656402");
                });
            g.AddDropdown(L.T("冷房の増え方", "Air conditioning demand"),
                new string[] { L.T("弱(25℃超で1℃ごとに+2%、最大+25%)", "Low (+2% per °C above 25°C, up to +25%)"),
                               L.T("中(25℃超で1℃ごとに+3%、最大+40%)", "Medium (+3% per °C above 25°C, up to +40%)"),
                               L.T("強(25℃超で1℃ごとに+4%、最大+60%)", "High (+4% per °C above 25°C, up to +60%)") },
                s.CoolingStrength, delegate(int v) { s.CoolingStrength = v; s.Save(); });

            // ---------------------------------------------------------------- weather
            g = helper.AddGroup(L.T("天候", "Weather"));
            Slider(g, L.T("雨", "Rain"), L.T("100% = 都市のデータどおり", "100% = as in the city's data"),
                0f, 2f, 0.05f, s.Rain, "0%", true, delegate(float v) { s.Rain = v; s.Save(); });
            Slider(g, L.T("雪(冬マップ)", "Snow (winter maps)"), L.T("冬のテーマのマップで、雪の降る量", "How much snow falls on winter-theme maps"),
                0f, 2f, 0.05f, s.Snow, "0%", true, delegate(float v) { s.Snow = v; s.Save(); });
            Slider(g, L.T("霧", "Fog"), L.T("100% = マップの標準", "100% = the map's default"),
                0f, 2f, 0.05f, s.Fog, "0%", true, delegate(float v) { s.Fog = v; s.Save(); });
            g.AddCheckbox(L.T("日ごとの天気の変化(都市の観測記録から。雨の続き方と気温の振れ幅)",
                              "Day-to-day weather (rain spells and warm or cool days, from city records)"),
                s.DayToDay, delegate(bool v) { s.DayToDay = v; s.Save(); });
            Slider(g, L.T("雷", "Thunderstorms"), L.T("100% = ゲームの標準。夏や台風の季節は多め", "100% = the game's default. More in summer and typhoon season"),
                0f, 2f, 0.05f, s.Thunder, "0%", true, delegate(float v) { s.Thunder = v; s.Save(); });

            // ---------------------------------------------------------------- snow on any map
            g = helper.AddGroup(L.T("どのマップでも雪", "Snow on any map"));
            g.AddCheckbox(L.T("冬のマップ以外でも雪を降らせる・地面を白くする(街を開き直すと反映)", "Snow on maps that are not winter maps (reload the city to apply)"),
                s.SnowAnywhere, delegate(bool v) { s.SnowAnywhere = v; s.Save(); });
            Slider(g, L.T("雪になる気温(℃)", "Snow below (°C)"), L.T("この気温以下では、雨の代わりに雪が降る", "At or below this temperature it snows instead of rains"),
                -2f, 8f, 0.5f, s.SnowTemp, "0.0", false, delegate(float v) { s.SnowTemp = v; s.Save(); });
            Slider(g, L.T("積もり始めるまでの氷点下の雪(昼夜の回数)", "Snowfall below 0°C before snow settles (day/night cycles)"),
                L.T("氷点下で雪がこれだけ降り続くと、積もり始める。0.1 = 暦で4〜5日(最高速で約1分半)", "When it keeps snowing below 0°C this long, snow starts to lie. 0.1 = about 4-5 days on the calendar (1.5 minutes at top speed)"),
                0f, 1f, 0.05f, s.SnowStickCycles, "0.00", false, delegate(float v) { s.SnowStickCycles = v; s.Save(); });
            g.AddCheckbox(L.T("雪が積もると地面を白くする(Season mod by Ronya 使用時は無効)", "Turn the ground white under lying snow (not with Season mod by Ronya)"), s.SnowGround,
                delegate(bool v) { s.SnowGround = v; s.Save(); });
            bool owned = ClimateEngine.SnowfallOwned();
            UIComponent roads = g.AddCheckbox(owned
                    ? L.T("道路にも雪が積もる(Snowfall の機能。車が少し遅くなる)", "Snow also lies on roads (a Snowfall feature: traffic slows a little)")
                    : L.T("道路にも雪が積もる(Snowfall が必要です)", "Snow also lies on roads (needs Snowfall)"),
                owned && s.SnowRoads, delegate(bool v) { s.SnowRoads = v; s.Save(); }) as UIComponent;
            if (roads != null && !owned) roads.isEnabled = false;

            // ---------------------------------------------------------------- notices
            g = helper.AddGroup(L.T("お知らせ", "Notices"));
            g.AddCheckbox(L.T("チャーピーでつぶやく", "Post on the Chirper"), s.Chirps, delegate(bool v) { s.Chirps = v; s.Save(); });
            g.AddDropdown(L.T("画面にお知らせを出す", "Show notices on screen"),
                new string[] { L.T("自動(チャーピーが隠れているときだけ)", "Auto (only when the Chirper is hidden)"), L.T("入", "On"), L.T("切", "Off") },
                s.ScreenNotices, delegate(int v) { s.ScreenNotices = v; s.Save(); });
            g.AddDropdown(L.T("予告のタイミング", "Advance notice"),
                new string[] { L.T("2週間前", "2 weeks before"), L.T("1か月前", "1 month before"), L.T("2か月前", "2 months before") },
                s.NoticeLead, delegate(int v) { s.NoticeLead = v; s.Save(); });

            // ---------------------------------------------------------------- display
            g = helper.AddGroup(L.T("表示", "Display"));
            g.AddDropdown(L.T("温度の単位", "Temperature unit"),
                new string[] { L.T("ゲームに合わせる", "Follow the game"), "°C", "°F" }, s.Unit,
                delegate(int v) { s.Unit = v; s.Save(); });
            g.AddButton(L.T("小さな表示を元の位置に戻す", "Move the small display back to its place"), delegate()
            {
                s.LabelX = -1f; s.LabelY = -1f; s.Save();
            });
            g.AddCheckbox(L.T("調整用の記録をログに出す", "Write tuning data to the log"), s.DebugLog, delegate(bool v) { s.DebugLog = v; s.Save(); });

            // ---------------------------------------------------------------- sources
            g = helper.AddGroup(L.T("気候データの出典", "Climate data sources"));
            UIHelper uh = g as UIHelper;
            if (uh != null)
            {
                UIComponent parent = uh.self as UIComponent;
                if (parent != null)
                {
                    UILabel src = parent.AddUIComponent<UILabel>();
                    src.textScale = 0.75f;
                    src.wordWrap = true;
                    src.autoSize = false;
                    src.autoHeight = true;
                    src.width = 650f;
                    src.text = L.T("1981〜2010年の平年値。各国の気象機関(気象庁、フランス気象局、NOAA、ロシア水文気象局、インド気象局、タイ気象局、オーストラリア気象局、ノルウェー気象研究所、イタリア空軍気象局、ブラジル気象局、中国気象局、ケニア気象局)の公式データと観測記録から。日ごとの天気の変わりやすさは、同じ観測所の毎日の記録(NOAA GHCN-Daily と GSOD)から。緯度の係数は NASA GISTEMP v4(緯度帯ごとの年平均、1951〜1980年と2001〜2020年の差)から。",
                                   "1981-2010 normals from national weather services (JMA, Meteo-France, NOAA, Roshydromet, IMD, TMD, BoM, MET Norway, Aeronautica Militare, INMET, CMA, Kenya Meteorological Department): official normals and daily records. Day-to-day weather from the same stations' daily records (NOAA GHCN-Daily and GSOD). Latitude factors from NASA GISTEMP v4 zonal annual means (2001-2020 against 1951-1980).");
                }
            }

            WidenControls(helper);
            ShowFactors();
            // With "Auto" the climate city is known only once a city is loaded: refresh when the options are shown again.
            try
            {
                UIHelper uh2 = helper as UIHelper;
                UIComponent root = uh2 != null ? uh2.self as UIComponent : null;
                if (root != null)
                    root.eventVisibilityChanged += delegate(UIComponent comp, bool visible)
                    {
                        if (!visible) return;
                        RefreshFollowItem();
                        if (factorIndex == 0) ShowFactors();
                    };
            }
            catch (Exception e) { Debug.LogWarning("[DynamicClimate] options refresh: " + e.Message); }
        }

        /// <summary>
        /// The game's option templates are narrow (about 230 px): long English choices were cut and
        /// long slider captions wrapped onto the slider. Make the drop-downs and captions wider.
        /// </summary>
        static void WidenControls(UIHelperBase helper)
        {
            try
            {
                UIHelper uh = helper as UIHelper;
                UIComponent root = uh != null ? uh.self as UIComponent : null;
                if (root == null) return;
                foreach (UIDropDown dd in root.GetComponentsInChildren<UIDropDown>(true))
                {
                    dd.width = 540f;
                    dd.listWidth = 540;
                    if (dd.parent != null && dd.parent.width < 560f) dd.parent.width = 560f;
                }
                foreach (UISlider sl in root.GetComponentsInChildren<UISlider>(true))
                {
                    UIComponent panel = sl.parent;
                    if (panel == null) continue;
                    UILabel label = panel.Find<UILabel>("Label");
                    if (label == null) continue;
                    label.wordWrap = false;
                    label.autoSize = true;
                    if (panel.width < 620f) panel.width = 620f;
                }
            }
            catch (Exception e) { Debug.LogWarning("[DynamicClimate] options layout: " + e.Message); }
        }

        /// <summary>The climate city in use: the one chosen above, or with "Auto" the one the loaded city got from its map theme.
        /// Null with "Auto" before a city is loaded.</summary>
        static CityClimate ClimateCity()
        {
            string id = Settings.I.City;
            if (id != "auto")
                foreach (CityClimate c in ClimateData.Cities) if (c.Id == id) return c;
            return ClimateEngine.Instance != null ? ClimateEngine.Instance.City : null;
        }

        CityClimate FactorCity()
        {
            if (factorIndex == 0) return ClimateCity();
            return ClimateData.Cities[Mathf.Clamp(factorIndex - 1, 0, ClimateData.Cities.Count - 1)];
        }

        CityClimate FactorCityOr0()
        {
            CityClimate c = FactorCity();
            return c ?? ClimateData.Cities[0];
        }

        static string FollowItemText()
        {
            CityClimate c = ClimateCity();
            if (c != null) return L.T("気候の都市に合わせる(", "Same as the climate city (") + c.Name(L.Ja) + ")";
            return L.T("気候の都市に合わせる(自動: 街を開くと決定)", "Same as the climate city (Auto: set on load)");
        }

        void RefreshFollowItem()
        {
            if (factorDropdown == null) return;
            string[] items = factorDropdown.items;
            if (items == null || items.Length == 0) return;
            items[0] = FollowItemText();
            factorDropdown.items = items;
            factorDropdown.Invalidate();
        }

        void ShowFactors()
        {
            CityClimate c = FactorCity();
            bool ok = c != null;
            if (!ok) c = ClimateData.Cities[0];
            float[] f = Settings.I.GetWarmFactors(c);
            settingFactors = true;
            if (latSlider != null) { latSlider.value = Settings.I.GetLatFactor(c); latSlider.isEnabled = ok; }
            for (int i = 0; i < 4; i++)
                if (factorSliders[i] != null) { factorSliders[i].value = f[i]; factorSliders[i].isEnabled = ok; }
            settingFactors = false;
        }

        /// <summary>Slider with a short caption that shows its value; the long explanation is the tooltip.</summary>
        static UISlider Slider(UIHelperBase g, string caption, string tip, float min, float max, float step, float value,
            string format, bool percent, OnValueChanged changed)
        {
            UILabel label = null;
            OnValueChanged wrapped = delegate(float v)
            {
                changed(v);
                if (label != null) label.text = caption + "  " + ValueText(v, format, percent);
            };
            UISlider slider = g.AddSlider(caption, min, max, step, value, wrapped) as UISlider;
            if (slider == null) return null;
            slider.tooltip = tip;
            UIComponent panel = slider.parent;
            if (panel != null)
            {
                panel.tooltip = tip;
                label = panel.Find<UILabel>("Label");
                if (label != null)
                {
                    label.tooltip = tip;
                    label.text = caption + "  " + ValueText(value, format, percent);
                }
            }
            return slider;
        }

        static string ValueText(float v, string format, bool percent)
        {
            if (percent) return Mathf.RoundToInt(v * 100f) + "%";
            return v.ToString(format, System.Globalization.CultureInfo.InvariantCulture);
        }
    }

    public class ClimateLoading : LoadingExtensionBase
    {
        public override void OnLevelLoaded(LoadMode mode)
        {
            if (mode != LoadMode.LoadGame && mode != LoadMode.NewGame && mode != LoadMode.NewGameFromScenario && mode != LoadMode.LoadScenario)
                return;
            try
            {
                Notices.Clear();
                ClimateEngine.Create();
                ClimateUI.Create();
                SnowVisuals.Create();
            }
            catch (Exception e)
            {
                Debug.LogError("[DynamicClimate] start failed: " + e);
            }
        }

        public override void OnLevelUnloading()
        {
            SnowVisuals.DestroyInstance();
            ClimateUI.DestroyInstance();
            ClimateEngine.Destroy();
            Notices.Clear();
        }
    }

    public class ClimateThreading : ThreadingExtensionBase
    {
        public override void OnAfterSimulationTick()
        {
            ClimateEngine e = ClimateEngine.Instance;
            if (e != null) e.SimulationTick();
        }
    }

    /// <summary>Saves the city's warming in the save file (each city has its own).</summary>
    public class ClimateSerializer : SerializableDataExtensionBase
    {
        const string Key = "DynamicClimate";
        const int FormatVersion = 1;

        public override void OnSaveData()
        {
            ClimateEngine e = ClimateEngine.Instance;
            if (e == null) { Debug.Log("[DynamicClimate] save: no city running, nothing saved"); return; }
            try
            {
                using (MemoryStream ms = new MemoryStream())
                using (BinaryWriter w = new BinaryWriter(ms))
                {
                    w.Write(FormatVersion);
                    w.Write(e.Warming);
                    w.Write(e.History.Count);
                    for (int i = 0; i < e.History.Count; i++) w.Write(e.History[i]);
                    w.Flush();
                    serializableDataManager.SaveData(Key, ms.ToArray());
                }
                Debug.Log("[DynamicClimate] saved: warming " + e.Warming.ToString("0.000") + ", " + e.History.Count + " years of history");
            }
            catch (Exception ex)
            {
                Debug.LogError("[DynamicClimate] save failed: " + ex);
            }
        }

        public override void OnLoadData()
        {
            ClimateEngine.LoadedWarming = -1f;
            ClimateEngine.LoadedHistory = null;
            try
            {
                byte[] data = serializableDataManager.LoadData(Key);
                if (data == null || data.Length < 8)
                {
                    Debug.Log("[DynamicClimate] loaded: no climate data in this save (a new city, or saved without the mod)");
                    return;
                }
                using (MemoryStream ms = new MemoryStream(data))
                using (BinaryReader r = new BinaryReader(ms))
                {
                    int ver = r.ReadInt32();
                    if (ver < 1) return;
                    float warming = r.ReadSingle();
                    int n = r.ReadInt32();
                    List<float> hist = new List<float>();
                    for (int i = 0; i < n && ms.Position + 4 <= ms.Length; i++) hist.Add(r.ReadSingle());
                    ClimateEngine.LoadedWarming = Mathf.Max(0f, warming);
                    ClimateEngine.LoadedHistory = hist;
                }
                Debug.Log("[DynamicClimate] loaded: warming " + ClimateEngine.LoadedWarming.ToString("0.000") + ", " + ClimateEngine.LoadedHistory.Count + " years of history");
            }
            catch (Exception ex)
            {
                Debug.LogError("[DynamicClimate] load failed: " + ex);
            }
        }
    }
}
