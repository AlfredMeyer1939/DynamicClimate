using System;
using System.Collections.Generic;
using System.Text;
using ColossalFramework.UI;
using UnityEngine;

namespace DynamicClimate
{
    /// <summary>The small display near the date, the detail panel and the on-screen notices.</summary>
    public class ClimateUI : MonoBehaviour
    {
        static GameObject go;

        UIPanel small;
        UILabel smallLabel;
        UILabel toast;
        float toastUntil;
        UIPanel detail;
        UILabel detailText;
        UILabel historyText;
        UIPanel graph;
        UITextureSprite chart;
        Texture2D chartTex;
        Color32[] chartPx;
        readonly List<UILabel> monthLabels = new List<UILabel>();
        readonly List<UILabel> tickLabels = new List<UILabel>();
        UILabel graphScale, legendNormal, legendWarm, unitY, unitX;
        float nextRefresh;
        bool userPlaced;

        // line chart: the plot area inside the graph panel, in UI units (= texture pixels)
        const int PlotW = 396, PlotH = 116;
        const float PlotX = 46f, PlotY = 10f, GraphW = 460f, GraphH = 160f;

        public static void Create()
        {
            if (go != null) return;
            go = new GameObject("DynamicClimateUI");
            go.AddComponent<ClimateUI>();
        }

        public static void DestroyInstance()
        {
            if (go != null) Destroy(go);
            go = null;
        }

        void Start()
        {
            UIView view = UIView.GetAView();
            if (view == null) return;

            // ---- small display
            small = view.AddUIComponent(typeof(UIPanel)) as UIPanel;
            small.name = "DynamicClimateSmall";
            small.backgroundSprite = "GenericPanel";
            small.color = new Color32(40, 50, 60, 220);
            small.size = new Vector2(230f, 24f);

            UIDragHandle grip = small.AddUIComponent<UIDragHandle>();
            grip.target = small;
            grip.size = new Vector2(14f, 24f);
            grip.relativePosition = Vector3.zero;
            grip.tooltip = L.T("ドラッグで移動", "Drag to move");
            grip.eventMouseUp += delegate(UIComponent c, UIMouseEventParameter p) { userPlaced = true; SavePosition(); };
            UISprite dots = grip.AddUIComponent<UISprite>();
            dots.spriteName = "buttonresize";
            dots.size = new Vector2(10f, 10f);
            dots.relativePosition = new Vector3(2f, 7f);

            smallLabel = small.AddUIComponent<UILabel>();
            smallLabel.textScale = 0.8f;
            smallLabel.relativePosition = new Vector3(16f, 5f);
            smallLabel.autoSize = true;
            smallLabel.tooltip = L.T("クリックで詳しい情報", "Click for details");
            small.eventClicked += delegate(UIComponent c, UIMouseEventParameter p) { ToggleDetail(); };
            UnderModalBlur(small);

            toast = view.AddUIComponent(typeof(UILabel)) as UILabel;
            toast.name = "DynamicClimateToast";
            toast.backgroundSprite = "GenericPanel";
            toast.color = new Color32(30, 40, 50, 230);
            toast.textScale = 0.85f;
            toast.padding = new RectOffset(8, 8, 6, 6);
            toast.wordWrap = true;
            toast.autoSize = false;
            toast.autoHeight = true;
            toast.width = 320f;
            toast.isVisible = false;

            PlaceSmall(view);
            BuildDetail(view);
        }

        void PlaceSmall(UIView view)
        {
            Settings s = Settings.I;
            Vector2 res = view.GetScreenResolution();
            userPlaced = s.LabelX >= 0f && s.LabelY >= 0f && s.LabelX < res.x - 20f && s.LabelY < res.y - 10f;
            if (userPlaced)
            {
                small.absolutePosition = new Vector3(s.LabelX, s.LabelY);
                return;
            }
            PlaceDefault(view);
        }

        /// <summary>
        /// Default place: in the bottom toolbar, just left of the Roads button (clear of the milestone/unlock
        /// button). The width changes with the text, so this is redone on every refresh until the player drags it.
        /// </summary>
        void PlaceDefault(UIView view)
        {
            Vector2 res = view.GetScreenResolution();
            UIComponent roads = RoadsButton(view);
            if (roads != null && roads.isVisible)
            {
                Vector3 a = roads.absolutePosition;
                float x = a.x - small.width - 8f;
                // Keep clear of the milestone (lock) button on the left; a long text goes just above the toolbar instead.
                UIComponent unlock = view.FindUIComponent("UnlockButton");
                float leftLimit = unlock != null && unlock.isVisible ? unlock.absolutePosition.x + unlock.width + 4f : 0f;
                if (x >= leftLimit)
                    small.absolutePosition = new Vector3(x, a.y + (roads.height - small.height) * 0.5f);
                else // too long to fit in the toolbar: sit just above it, over the map, starting at the same spot
                    small.absolutePosition = new Vector3(leftLimit, Mathf.Max(0f, a.y - small.height - 10f));
                return;
            }
            UIComponent time = view.FindUIComponent("PanelTime");
            if (time != null)
            {
                Vector3 a = time.absolutePosition;
                small.absolutePosition = new Vector3(a.x, Mathf.Max(0f, a.y - small.height - 4f));
            }
            else small.absolutePosition = new Vector3(res.x * 0.5f - small.width * 0.5f, res.y - 110f);
        }

        UIComponent roadsButton;

        UIComponent RoadsButton(UIView view)
        {
            if (roadsButton != null) return roadsButton;
            UITabstrip strip = view.FindUIComponent<UITabstrip>("MainToolstrip");
            if (strip != null && strip.tabCount > 0) roadsButton = strip.tabs[0];
            return roadsButton;
        }

        void SavePosition()
        {
            Settings.I.LabelX = small.absolutePosition.x;
            Settings.I.LabelY = small.absolutePosition.y;
            Settings.I.Save();
        }

        void BuildDetail(UIView view)
        {
            detail = view.AddUIComponent(typeof(UIPanel)) as UIPanel;
            detail.name = "DynamicClimateDetail";
            detail.backgroundSprite = "MenuPanel2";
            detail.size = new Vector2(500f, 650f);
            Vector2 res = view.GetScreenResolution();
            detail.absolutePosition = new Vector3(res.x * 0.5f - 250f, Mathf.Max(0f, res.y * 0.5f - 340f));
            detail.isVisible = false;

            UIDragHandle bar = detail.AddUIComponent<UIDragHandle>();
            bar.target = detail;
            bar.size = new Vector2(450f, 40f); // stops short of the close button, so a click on it is never taken as a drag
            bar.relativePosition = Vector3.zero;

            UILabel title = detail.AddUIComponent<UILabel>();
            title.text = "Dynamic Climate";
            title.textScale = 1.1f;
            title.relativePosition = new Vector3(14f, 12f);

            UIButton close = detail.AddUIComponent<UIButton>();
            close.normalBgSprite = "buttonclose";
            close.hoveredBgSprite = "buttonclosehover";
            close.pressedBgSprite = "buttonclosepressed";
            close.size = new Vector2(32f, 32f);
            close.relativePosition = new Vector3(462f, 4f);
            // close on press as well as on click: a very short click could otherwise be missed
            close.eventMouseDown += delegate(UIComponent c, UIMouseEventParameter p) { detail.isVisible = false; };
            close.eventClicked += delegate(UIComponent c, UIMouseEventParameter p) { detail.isVisible = false; };

            detailText = detail.AddUIComponent<UILabel>();
            detailText.textScale = 0.8f;
            detailText.relativePosition = new Vector3(16f, 48f);
            detailText.autoSize = true;

            // ---- line chart of the mean daily max by month (normal and with warming)
            graphScale = detail.AddUIComponent<UILabel>();
            graphScale.textScale = 0.7f;
            graphScale.autoSize = true;
            graphScale.relativePosition = new Vector3(20f, 176f);
            graphScale.text = L.T("縦軸: 月ごとの平均最高気温(℃)   横軸: 月", "Vertical: mean daily max of the month (°C)   Horizontal: month");
            legendNormal = detail.AddUIComponent<UILabel>();
            legendNormal.textScale = 0.7f;
            legendNormal.autoSize = true;
            legendNormal.textColor = new Color32(185, 195, 205, 255);
            legendNormal.relativePosition = new Vector3(20f, 192f);
            legendNormal.text = L.T("━ 灰の線: 平年", "━ grey line: normal");
            legendWarm = detail.AddUIComponent<UILabel>();
            legendWarm.textScale = 0.7f;
            legendWarm.autoSize = true;
            legendWarm.textColor = new Color32(245, 140, 60, 255);
            legendWarm.relativePosition = new Vector3(170f, 192f);
            legendWarm.text = L.T("━ 橙の線: 温暖化後(今の温暖化の量)", "━ orange line: with today's warming");

            graph = detail.AddUIComponent<UIPanel>();
            graph.size = new Vector2(GraphW, GraphH);
            graph.relativePosition = new Vector3(20f, 210f);
            graph.backgroundSprite = "GenericPanel";
            graph.color = new Color32(20, 25, 30, 200);

            chartTex = new Texture2D(PlotW, PlotH, TextureFormat.ARGB32, false);
            chartTex.filterMode = FilterMode.Point;
            chartTex.wrapMode = TextureWrapMode.Clamp;
            chartPx = new Color32[PlotW * PlotH];
            chart = graph.AddUIComponent<UITextureSprite>();
            chart.texture = chartTex;
            chart.size = new Vector2(PlotW, PlotH);
            chart.relativePosition = new Vector3(PlotX, PlotY);

            float slot = PlotW / 12f;
            for (int i = 0; i < 12; i++)
            {
                UILabel l = graph.AddUIComponent<UILabel>();
                l.textScale = 0.6f;
                l.autoSize = true;
                l.text = L.MonthName(i);
                l.relativePosition = new Vector3(PlotX + (i + 0.5f) * slot - 9f, PlotY + PlotH + 3f);
                monthLabels.Add(l);
            }
            unitY = graph.AddUIComponent<UILabel>();
            unitY.textScale = 0.6f;
            unitY.autoSize = true;
            unitY.text = L.T("(℃)", "(°C)");
            unitY.relativePosition = new Vector3(PlotX + 6f, -1f);                // right of the axis, clear of the top tick
            unitX = graph.AddUIComponent<UILabel>();
            unitX.textScale = 0.6f;
            unitX.autoSize = true;
            unitX.text = L.T("(月)", "(month)");
            unitX.relativePosition = new Vector3(PlotX + PlotW / 2f - 14f, PlotY + PlotH + 17f);

            historyText = detail.AddUIComponent<UILabel>();
            historyText.textScale = 0.75f;
            historyText.relativePosition = new Vector3(16f, 380f);
            historyText.autoSize = false;
            historyText.wordWrap = true;
            historyText.width = 468f;
            historyText.height = 170f;

            BuildTestPanel();
        }

        // ---------------------------------------------------------------- weather test panel

        UILabel previewLabel;

        void BuildTestPanel()
        {
            UILabel t = detail.AddUIComponent<UILabel>();
            t.textScale = 0.8f;
            t.text = L.T("天気を試す(昼夜1回分続く)", "Try the weather (lasts one day/night cycle)");
            t.relativePosition = new Vector3(16f, 556f);
            float x = 16f, y = 576f;
            string[] names = { L.T("晴れ", "Clear"), L.T("雨", "Rain"), L.T("雷雨", "Storm"), L.T("霧", "Fog"), L.T("雪", "Snow"), L.T("元に戻す", "Normal") };
            for (int i = 0; i < names.Length; i++)
            {
                int kind = i + 1 == names.Length ? 0 : i + 1;
                MakeButton(names[i], x, y, i + 1 == names.Length ? 90f : 66f, delegate()
                {
                    ClimateEngine e = ClimateEngine.Instance;
                    if (e != null) e.ForceWeather(kind);
                });
                x += 72f;
            }

            y = 612f;
            MakeButton("<", 16f, y, 30f, delegate() { StepPreview(-1); });
            previewLabel = detail.AddUIComponent<UILabel>();
            previewLabel.textScale = 0.8f;
            previewLabel.autoSize = true;
            previewLabel.relativePosition = new Vector3(54f, y + 6f);
            MakeButton(">", 230f, y, 30f, delegate() { StepPreview(1); });
            MakeButton(L.T("今の月に戻す", "Back to now"), 268f, y, 130f, delegate()
            {
                ClimateEngine e = ClimateEngine.Instance;
                if (e != null) e.PreviewMonth = -1;
                RefreshPreviewLabel();
            });
            RefreshPreviewLabel();

            if (Settings.I.DebugLog)
            {
                // tuning aid: paint the ground one colour (see SnowVisuals.ApplyGroundTest)
                detail.height = 724f;
                UILabel g = detail.AddUIComponent<UILabel>();
                g.textScale = 0.8f;
                g.text = L.T("地面テスト(調整用)", "Ground test (tuning)");
                g.relativePosition = new Vector3(16f, 656f);
                string[] gn = { L.T("白", "White"), L.T("灰", "Grey"), L.T("雪色", "Snow"), L.T("解除", "Off") };
                float gx = 190f;
                for (int i = 0; i < gn.Length; i++)
                {
                    int mode = i == 3 ? 0 : i + 1;
                    MakeButton(gn[i], gx, 650f, 66f, delegate() { SnowVisuals.GroundTestMode = mode; });
                    gx += 72f;
                }
                UILabel cl = detail.AddUIComponent<UILabel>();
                cl.textScale = 0.8f;
                cl.text = L.T("雪の色(調整用)", "Snow colour (tuning)");
                cl.relativePosition = new Vector3(16f, 690f);
                MakeButton(L.T("青く", "Cooler"), 190f, 684f, 100f, delegate() { SnowVisuals.AdjustSnowCool(0.1f); });
                MakeButton(L.T("黄色く", "Warmer"), 298f, 684f, 100f, delegate() { SnowVisuals.AdjustSnowCool(-0.1f); });
                MakeButton(L.T("読込", "Reload"), 406f, 684f, 80f, delegate() { SnowVisuals.AdjustSnowCool(0f); });
            }
        }

        void StepPreview(int d)
        {
            ClimateEngine e = ClimateEngine.Instance;
            if (e == null) return;
            int cur = e.PreviewMonth >= 0 ? e.PreviewMonth : Mathf.Clamp((int)Mathf.Floor(e.Pos), 0, 11);
            e.PreviewMonth = ((cur + d) % 12 + 12) % 12;
            RefreshPreviewLabel();
        }

        void RefreshPreviewLabel()
        {
            if (previewLabel == null) return;
            ClimateEngine e = ClimateEngine.Instance;
            if (e == null || e.PreviewMonth < 0) previewLabel.text = L.T("季節を試す: 今の月", "Try a season: now");
            else previewLabel.text = L.T("季節を試す: ", "Try a season: ") + L.MonthName(e.PreviewMonth);
        }

        void MakeButton(string text, float x, float y, float w, Action click)
        {
            UIButton b = detail.AddUIComponent<UIButton>();
            b.text = text;
            b.textScale = 0.8f;
            b.normalBgSprite = "ButtonMenu";
            b.hoveredBgSprite = "ButtonMenuHovered";
            b.pressedBgSprite = "ButtonMenuPressed";
            b.size = new Vector2(w, 28f);
            b.relativePosition = new Vector3(x, y);
            b.eventClicked += delegate(UIComponent c, UIMouseEventParameter p) { click(); };
        }

        // The game blurs the screen behind menus (pause menu, options) with one panel, the "modal effect".
        // Our panels go right under it: on top of the game's own UI, but blurred like it while a menu is open.
        static void UnderModalBlur(UIComponent c)
        {
            if (c == null) return;
            UIView v = c.GetUIView();
            UIComponent fx = v != null ? v.panelsLibraryModalEffect : null;
            if (fx == null || fx.parent != c.parent) { c.BringToFront(); return; }
            if (c.zOrder > fx.zOrder) c.zOrder = fx.zOrder;   // fx moves one up, c takes its place
            else c.zOrder = fx.zOrder - 1;
        }

        static void KeepUnderBlur(UIComponent c)
        {
            if (c == null || !c.isVisible) return;
            UIView v = c.GetUIView();
            UIComponent fx = v != null ? v.panelsLibraryModalEffect : null;
            if (fx != null && fx.parent == c.parent && c.zOrder > fx.zOrder) UnderModalBlur(c);
        }

        void ToggleDetail()
        {
            if (detail == null) return;
            detail.isVisible = !detail.isVisible;
            if (detail.isVisible)
            {
                UnderModalBlur(detail);
                RefreshDetail();
            }
        }

        void Update()
        {
            // the game may bring other things to the front; keep our panels under the menu blur
            KeepUnderBlur(small); KeepUnderBlur(detail); KeepUnderBlur(toast);
            List<string> shown = Notices.Flush();
            if (shown != null && shown.Count > 0 && toast != null && small != null)
            {
                toast.text = shown[shown.Count - 1];
                toast.isVisible = true;
                UnderModalBlur(toast);
                Vector3 a = small.absolutePosition;
                toast.absolutePosition = new Vector3(a.x, Mathf.Max(0f, a.y - toast.height - 4f));
                toastUntil = Time.realtimeSinceStartup + 10f;
            }
            if (toast != null && toast.isVisible && Time.realtimeSinceStartup > toastUntil) toast.isVisible = false;

            if (Time.realtimeSinceStartup < nextRefresh) return;
            nextRefresh = Time.realtimeSinceStartup + 0.5f;
            RefreshSmall();
            if (detail != null && detail.isVisible) RefreshDetail();
        }

        string WeatherWord()
        {
            WeatherManager wm = ColossalFramework.Singleton<WeatherManager>.instance;
            ClimateEngine e = ClimateEngine.Instance;
            if (wm.m_currentRain > 0.05f)
            {
                if (e != null && (e.WinterMap || e.SnowFalling)) return L.T("雪", "Snow");
                // The rain strength climbs slowly, so also go by where it is heading (a storm aims above 0.8).
                bool storm = wm.m_currentRain > 0.8f || (wm.m_targetRain > 0.8f && wm.m_currentRain > 0.3f);
                return storm ? L.T("雷雨", "Storm") : L.T("雨", "Rain");
            }
            if (wm.m_currentFog > 0.1f) return L.T("霧", "Fog");
            if (wm.m_currentCloud > 0.4f) return L.T("曇り", "Cloudy");
            return L.T("晴れ", "Clear");
        }

        void RefreshSmall()
        {
            ClimateEngine e = ClimateEngine.Instance;
            if (smallLabel == null || e == null || e.City == null) return;
            string text = L.SeasonName(e.Season) + " · " + L.Temp(e.CurrentTemperature) + " · " + WeatherWord();
            if (Settings.I.Warming) text += " · " + L.Delta(e.WarmNow);
            if (e.In(PeriodKind.Tsuyu)) text += " · " + L.T("梅雨", "Tsuyu");
            smallLabel.text = text;
            small.width = Mathf.Max(120f, smallLabel.width + 26f);
            if (!userPlaced && Settings.I.LabelX < 0f) PlaceDefault(UIView.GetAView());
        }

        void RefreshDetail()
        {
            ClimateEngine e = ClimateEngine.Instance;
            if (e == null || e.City == null) return;
            Settings s = Settings.I;
            CityClimate c = e.City;
            StringBuilder sb = new StringBuilder();

            int m = Mathf.Clamp((int)Mathf.Floor(e.Pos), 0, 11);
            sb.Append(L.T("季節: ", "Season: ")).Append(L.SeasonName(e.Season)).Append("  (").Append(L.MonthName(m)).Append(")");
            if (e.In(PeriodKind.Tsuyu)) sb.Append(L.T("  梅雨", "  Tsuyu"));
            if (e.In(PeriodKind.Typhoon)) sb.Append(L.T("  台風の季節", "  Typhoon season"));
            if (e.In(PeriodKind.Rainy)) sb.Append(L.T("  雨季", "  Rainy season"));
            if (e.In(PeriodKind.Dry)) sb.Append(L.T("  乾季", "  Dry season"));
            sb.Append('\n');
            sb.Append(L.T("今の気温: ", "Now: ")).Append(L.Temp1(e.CurrentTemperature)).Append("   ");
            sb.Append(L.T("平年の最高/最低: ", "Normal max/min: ")).Append(L.Temp1(e.NormalMax)).Append(" / ").Append(L.Temp1(e.NormalMin)).Append('\n');
            if (s.Warming)
            {
                sb.Append(L.T("世界の温暖化: ", "World warming: ")).Append(L.Delta(e.Warming));
                sb.Append(L.T("  上限 ", "  cap ")).Append(L.Delta(s.WarmingCap)).Append('\n');
                sb.Append(L.T("この都市: 緯度の係数 ", "This city: latitude factor ")).Append(s.GetLatFactor(c).ToString("0.0"));
                sb.Append(L.T("、今の季節は ", ", this season ")).Append(L.Delta(e.WarmNow)).Append('\n');
                sb.Append(L.T("汚染の強さ: ", "Pollution level: ")).Append(Mathf.RoundToInt(e.PollutionIndex * 100f)).Append(L.T("%(100%で1年に+1℃)", "% (100% = +1°C a year)")).Append('\n');
            }
            else sb.Append(L.T("温暖化: 切", "Warming: off")).Append('\n');
            sb.Append(L.T("猛暑の基準: ", "Heatwave: ")).Append(L.Temp1(e.HeatwaveLine)).Append(L.T(" 以上(一番暑い月の平年の最高 +5℃)", " or more (hottest month's normal max +5°C)")).Append('\n');
            if (s.Cooling && !PatchState.Active)
                sb.Append(L.T("冷房: 「Harmony」Modがないため切れています", "Air conditioning: off, the \"Harmony\" mod is missing")).Append('\n');
            else if (s.Cooling)
                sb.Append(L.T("冷房による電気の増加: +", "Extra power for air conditioning: +")).Append(Mathf.RoundToInt((e.CoolingFactor - 1f) * 100f)).Append("%\n");
            if (e.ClimateControlPresent)
                sb.Append(L.T("Climate Control が入っているので、気温と天候はそちらに任せています", "Climate Control is active: it controls temperature and weather")).Append('\n');
            detailText.text = sb.ToString();

            RefreshGraph(e);

            StringBuilder h = new StringBuilder();
            h.Append(L.T("温暖化の推移(年末の値): ", "Warming at the end of each year: "));
            int start = Mathf.Max(0, e.History.Count - 12);
            if (e.History.Count == 0) h.Append(L.T("まだ記録がありません", "no data yet"));
            for (int i = start; i < e.History.Count; i++)
            {
                if (i > start) h.Append("  ");
                h.Append(L.Delta(e.History[i]));
            }
            h.Append("\n\n").Append(L.T("お知らせの履歴:", "Recent notices:")).Append('\n');
            int ns = Mathf.Max(0, Notices.History.Count - 6);
            for (int i = Notices.History.Count - 1; i >= ns; i--)
                h.Append(Notices.History[i].When).Append("  ").Append(Notices.History[i].Text).Append('\n');
            historyText.text = h.ToString();
        }

        void RefreshGraph(ClimateEngine e)
        {
            CityClimate c = e.City;
            float lo = 100f, hi = -100f;
            float[] warm = new float[12];
            for (int i = 0; i < 12; i++)
            {
                warm[i] = c.Max[i] + e.WarmingAt(i + 0.5f);
                lo = Mathf.Min(lo, c.Max[i]);
                hi = Mathf.Max(hi, warm[i]);
            }
            lo = Mathf.Floor(lo / 5f) * 5f - 5f;
            hi = Mathf.Ceil(hi / 5f) * 5f + 5f;
            float span = Mathf.Max(5f, hi - lo);
            float slot = PlotW / 12f;
            int cur = Mathf.Clamp((int)Mathf.Floor(e.Pos), 0, 11);

            // background, the current month as a faint band, a grid line every 5 C, the axes
            Color32 bg = new Color32(20, 25, 30, 0);
            for (int i = 0; i < chartPx.Length; i++) chartPx[i] = bg;
            int bandL = Mathf.RoundToInt(cur * slot), bandR = Mathf.RoundToInt((cur + 1) * slot);
            Fill(bandL, 0, bandR - 1, PlotH - 1, new Color32(255, 220, 90, 28));
            int tick = 0;
            for (float v = lo; v <= hi + 0.01f; v += 5f, tick++)
            {
                int y = Mathf.RoundToInt((v - lo) / span * (PlotH - 1));
                Fill(0, y, PlotW - 1, y, new Color32(255, 255, 255, 40));
                UILabel tl;
                if (tick < tickLabels.Count) tl = tickLabels[tick];
                else
                {
                    tl = graph.AddUIComponent<UILabel>();
                    tl.textScale = 0.6f;
                    tl.autoSize = true;
                    tickLabels.Add(tl);
                }
                tl.isVisible = true;
                tl.text = Mathf.RoundToInt(v).ToString();
                // texture y is measured from the bottom, UI y from the top
                tl.relativePosition = new Vector3(PlotX - 6f - tl.width, PlotY + (PlotH - 1 - y) - 6f);
            }
            for (int i = tick; i < tickLabels.Count; i++) tickLabels[i].isVisible = false;
            Fill(0, 0, 1, PlotH - 1, new Color32(220, 220, 220, 255));       // vertical axis
            Fill(0, 0, PlotW - 1, 1, new Color32(220, 220, 220, 255));       // horizontal axis

            Color32 grey = new Color32(185, 195, 205, 255), orange = new Color32(245, 140, 60, 255);
            Polyline(c.Max, lo, span, slot, grey);
            Polyline(warm, lo, span, slot, orange);
            chartTex.SetPixels32(chartPx);
            chartTex.Apply(false);

            for (int i = 0; i < 12; i++)
                monthLabels[i].textColor = i == cur ? new Color32(255, 220, 90, 255) : new Color32(220, 220, 220, 255);
        }

        void Polyline(float[] v, float lo, float span, float slot, Color32 col)
        {
            int px = 0, py = 0;
            for (int i = 0; i < 12; i++)
            {
                int x = Mathf.RoundToInt((i + 0.5f) * slot);
                int y = Mathf.RoundToInt((v[i] - lo) / span * (PlotH - 1));
                if (i > 0)
                {
                    int n = Mathf.Max(Mathf.Abs(x - px), Mathf.Abs(y - py)) * 2 + 1;
                    for (int k = 0; k <= n; k++)
                    {
                        int qx = Mathf.RoundToInt(Mathf.Lerp(px, x, k / (float)n));
                        int qy = Mathf.RoundToInt(Mathf.Lerp(py, y, k / (float)n));
                        Fill(qx - 1, qy - 1, qx, qy, col);                       // 2 px wide
                    }
                }
                Fill(x - 2, y - 2, x + 2, y + 2, col);                             // a dot on each month
                px = x; py = y;
            }
        }

        void Fill(int x0, int y0, int x1, int y1, Color32 col)
        {
            x0 = Mathf.Max(0, x0); y0 = Mathf.Max(0, y0);
            x1 = Mathf.Min(PlotW - 1, x1); y1 = Mathf.Min(PlotH - 1, y1);
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    int i = y * PlotW + x;
                    if (col.a >= 255) { chartPx[i] = col; continue; }
                    Color32 b = chartPx[i];                                         // blend the faint grid and band
                    float a = col.a / 255f;
                    chartPx[i] = new Color32((byte)(b.r + (col.r - b.r) * a), (byte)(b.g + (col.g - b.g) * a),
                        (byte)(b.b + (col.b - b.b) * a), (byte)Mathf.Max(b.a, col.a));
                }
        }

        void OnDestroy()
        {
            if (small != null) Destroy(small.gameObject);
            if (toast != null) Destroy(toast.gameObject);
            if (detail != null) Destroy(detail.gameObject);
            if (chartTex != null) Destroy(chartTex);
        }
    }
}
