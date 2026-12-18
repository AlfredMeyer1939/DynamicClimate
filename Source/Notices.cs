using System;
using System.Collections.Generic;
using ColossalFramework;
using ColossalFramework.Globalization;
using UnityEngine;

namespace DynamicClimate
{
    /// <summary>Japanese / English text. Follows the game's language unless the user picked one.</summary>
    public static class L
    {
        public static bool Ja
        {
            get
            {
                int l = Settings.I.Language;
                if (l == 1) return true;
                if (l == 2) return false;
                try
                {
                    LocaleManager lm = SingletonLite<LocaleManager>.instance;
                    return lm != null && lm.language != null && lm.language.StartsWith("ja");
                }
                catch (Exception)
                {
                    return false;
                }
            }
        }

        public static string T(string ja, string en)
        {
            return Ja ? ja : en;
        }

        public static bool Fahrenheit
        {
            get
            {
                int u = Settings.I.Unit;
                if (u == 1) return false;
                if (u == 2) return true;
                try
                {
                    SavedInt g = new SavedInt(global::Settings.temperatureUnit, global::Settings.gameSettingsFile, DefaultSettings.temperatureUnit, true);
                    return g.value == 1;
                }
                catch (Exception)
                {
                    return false;
                }
            }
        }

        public static string Temp(float c)
        {
            if (Fahrenheit) return Mathf.RoundToInt(c * 1.8f + 32f) + "°F";
            return Mathf.RoundToInt(c) + "°C";
        }

        public static string Temp1(float c)
        {
            if (Fahrenheit) return (c * 1.8f + 32f).ToString("0.0") + "°F";
            return c.ToString("0.0") + "°C";
        }

        public static string Delta(float c)
        {
            float v = Fahrenheit ? c * 1.8f : c;
            return (v >= 0f ? "+" : "") + v.ToString("0.0") + (Fahrenheit ? "°F" : "°C");
        }

        public static string SeasonName(SeasonKind k)
        {
            switch (k)
            {
                case SeasonKind.Spring: return T("春", "Spring");
                case SeasonKind.Summer: return T("夏", "Summer");
                case SeasonKind.Autumn: return T("秋", "Autumn");
                case SeasonKind.Winter: return T("冬", "Winter");
                case SeasonKind.Hot: return T("暑季", "Hot season");
                case SeasonKind.Wet: return T("雨季", "Wet season");
                default: return T("乾季", "Cool season");
            }
        }

        public static string MonthName(int m) // 0 = Jan
        {
            if (Ja) return (m + 1) + "月";
            string[] n = { "Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec" };
            return n[((m % 12) + 12) % 12];
        }
    }

    /// <summary>A chirp written by a citizen of the city. Shown in the chirper only (never saved).</summary>
    public class ClimateChirp : MessageBase
    {
        readonly uint sender;
        readonly string fromName;
        readonly string message;

        public ClimateChirp(uint sender, string senderName, string text)
        {
            this.sender = sender; fromName = senderName; message = text;
        }

        public override uint GetSenderID() { return sender; }
        public override string GetSenderName() { return fromName; }
        public override string GetText() { return message; }
    }

    public static class Notices
    {
        public class Entry
        {
            public string Text;
            public string When;
        }

        static readonly object sync = new object();
        static readonly List<string> pending = new List<string>();
        public static readonly List<Entry> History = new List<Entry>();
        static readonly System.Random rng = new System.Random();

        // ---------------------------------------------------------------- texts

        static string Pick(string[] ja, string[] en)
        {
            string[] a = L.Ja ? ja : en;
            return a[rng.Next(a.Length)];
        }

        static string UpcomingSeason(SeasonKind k)
        {
            switch (k)
            {
                case SeasonKind.Spring:
                    return Pick(new string[] { "もうすぐ春。日差しがやわらかくなってきた", "春が近い。花見の季節が待ち遠しい", "少しずつ暖かくなってきた。春はもうすぐ" },
                                new string[] { "Spring is almost here. The sun already feels softer.", "Can't wait for spring. Almost there!", "It's slowly warming up. Spring is close." });
                case SeasonKind.Summer:
                    return Pick(new string[] { "もうすぐ夏。冷房で電気が足りなくならないといいけど", "来月から夏本番らしい。今年も暑くなりそう…", "そろそろ夏の気配。扇風機を出しておかないと" },
                                new string[] { "Summer is around the corner. Hope the grid can handle all the ACs.", "Summer starts next month. Another hot one, I bet...", "Feels like summer is almost here. Time to dust off the fan." });
                case SeasonKind.Autumn:
                    return Pick(new string[] { "朝晩が少し涼しくなってきた。もうすぐ秋だね", "そろそろ秋。冷房の出番も終わりかな", "空が高くなってきた。秋はすぐそこ" },
                                new string[] { "Mornings are getting cooler. Autumn's on its way.", "Autumn soon. The AC can finally take a break.", "The sky looks higher these days. Autumn is near." });
                case SeasonKind.Winter:
                    return Pick(new string[] { "もうすぐ冬。暖かい服を出しておこう", "冬が近づいてきた。今年は雪が降るかな", "風が冷たくなってきた。冬支度をしないと" },
                                new string[] { "Winter's coming. Time to dig out the warm coats.", "It's getting colder. Will we see snow this year?", "The wind has turned cold. Better get ready for winter." });
                case SeasonKind.Hot:
                    return Pick(new string[] { "もうすぐ暑季。一年でいちばん暑い時期がくる", "来月から暑季。冷房の電気が心配" },
                                new string[] { "The hot season starts soon. The hottest weeks of the year are ahead.", "Hot season next month. Worried about the power bill already." });
                case SeasonKind.Wet:
                    return Pick(new string[] { "もうすぐ雨季。スコールに備えて傘を持ち歩こう", "来月から雨季。排水がちゃんと流れるといいけど" },
                                new string[] { "The wet season starts next month. Keep an umbrella handy.", "The wet season is coming. Hope the drains are ready." });
                default:
                    return Pick(new string[] { "もうすぐ乾季。過ごしやすい季節になる", "雨季もそろそろ終わり。乾いた季節がくる" },
                                new string[] { "The cool, dry season is near. Finally some comfortable weather.", "The wet season is nearly over. Dry days ahead." });
            }
        }

        static string PeriodText(PeriodKind k, int phase) // 0 = upcoming, 1 = started, 2 = ended
        {
            switch (k)
            {
                case PeriodKind.Tsuyu:
                    if (phase == 0) return Pick(new string[] { "そろそろ梅雨入りかな。洗濯物が乾かない季節がくる", "来月は梅雨。じめじめした日が続きそう" },
                                                new string[] { "The rainy season (tsuyu) is about to begin. Long, damp weeks ahead.", "Tsuyu is coming. Say goodbye to dry laundry." });
                    if (phase == 1) return Pick(new string[] { "梅雨入りしたみたい。しとしと雨の毎日", "梅雨に入った。紫陽花がきれいな季節" },
                                                new string[] { "Tsuyu has started. Day after day of gentle rain.", "The rainy season is here. At least the hydrangeas look lovely." });
                    return Pick(new string[] { "梅雨明け！ いよいよ夏本番", "やっと梅雨が明けた。ここから一気に暑くなる" },
                                new string[] { "Tsuyu is over! Summer's here for real.", "The rainy season has ended. Now comes the heat." });
                case PeriodKind.Typhoon:
                    return Pick(new string[] { "台風の季節が近づいてきた。備えはできてる？", "そろそろ台風シーズン。雷雨にも気をつけて" },
                                new string[] { "Typhoon season is near. Is the city ready?", "Typhoon season soon. Watch out for thunderstorms." });
                case PeriodKind.Rainy:
                    if (phase == 0) return Pick(new string[] { "もうすぐモンスーン。大雨の季節がくる", "雨季が近い。道路が冠水しないといいけど" },
                                                new string[] { "The monsoon is coming. Heavy rain ahead.", "Rainy season soon. Hope the roads don't flood." });
                    return Pick(new string[] { "雨季が始まった。急な大雨に注意", "モンスーンが来た。雷もすごい" },
                                new string[] { "The monsoon has arrived. Expect sudden downpours.", "Monsoon's here. And so is the thunder." });
                default:
                    return Pick(new string[] { "もうすぐ乾季。雨がほとんど降らなくなる", "乾季が近い。水を大切に使おう" },
                                new string[] { "The dry season is near. Rain will be rare for months.", "Dry season soon. Let's not waste water." });
            }
        }

        static string HeatText(float t)
        {
            string s = Pick(new string[] { "今日は{0}！ 熱中症に気をつけて", "外は{0}。冷房なしではいられない", "{0}の猛暑日。発電所はフル回転だろうな" },
                            new string[] { "It's {0} out there! Stay hydrated.", "{0} today. Can't live without the AC.", "Scorching {0}. The power plants must be running flat out." });
            return string.Format(s, L.Temp(t));
        }

        static string WarmingText(int step)
        {
            string s = Pick(new string[] { "この街、昔より{0}も暑くなったらしい。工場の煙のせいかな", "温暖化で平均気温が{0}上がったって。再生可能エネルギーに切り替えようよ" },
                            new string[] { "Our city is {0} warmer than it used to be. Is it the smokestacks?", "Average temperatures are up {0}. Time to switch to renewables?" });
            return string.Format(s, L.Delta(step));
        }

        // ---------------------------------------------------------------- events (simulation thread)

        static bool Crossed(float prev, float cur, float x)
        {
            x = ((x % 12f) + 12f) % 12f;
            if (cur >= prev) return x > prev && x <= cur;
            return x > prev || x <= cur;
        }

        public static void CheckEvents(ClimateEngine e, float prev, float cur)
        {
            float lead = Settings.I.NoticeLeadMonths;
            CityClimate c = e.City;

            // seasons
            // a season starts at the beginning of every month whose season differs from the month before
            for (int m = 0; m < 12; m++)
            {
                SeasonKind k = e.SeasonAt(m + 0.01f);
                if (k == e.SeasonAt(m - 0.99f + 12f)) continue;
                if (Crossed(prev, cur, m - lead)) Post(UpcomingSeason(k));
                if (Crossed(prev, cur, m)) ClimateBoard.RaiseSeasonChanged();
            }

            // special periods
            for (int i = 0; i < c.Periods.Count; i++)
            {
                Period p = c.Periods[i];
                if (c.Tropical && (p.Kind == PeriodKind.Rainy || p.Kind == PeriodKind.Dry)) continue; // the season notices cover them
                if (Crossed(prev, cur, p.Start - lead)) Post(PeriodText(p.Kind, 0));
                if ((p.Kind == PeriodKind.Tsuyu || p.Kind == PeriodKind.Rainy) && Crossed(prev, cur, p.Start)) Post(PeriodText(p.Kind, 1));
                if (p.Kind == PeriodKind.Tsuyu && Crossed(prev, cur, p.End)) Post(PeriodText(p.Kind, 2));
            }

            // heat
            if (e.Heatwave && e.HeatNoticeDue(cur))
            {
                e.MarkHeatNotice(cur);
                Post(HeatText(e.CurrentTemperature));
            }
        }

        public static void WarmingStep(ClimateEngine e, int step)
        {
            if (step >= 1) Post(WarmingText(step));
        }

        static void Post(string text)
        {
            lock (sync) pending.Add(text);
            ClimateBoard.RaiseNoticePosted();
        }

        // ---------------------------------------------------------------- delivery (main thread)

        public static bool ChirperHidden
        {
            get
            {
                ChirpPanel cp = ChirpPanel.instance;
                if (cp == null) return true;
                return !cp.gameObject.activeInHierarchy || cp.component == null || !cp.component.isVisible;
            }
        }

        public static bool ScreenNoticesOn
        {
            get
            {
                int m = Settings.I.ScreenNotices;
                if (m == 1) return true;
                if (m == 2) return false;
                return ChirperHidden;
            }
        }

        /// <summary>Called by the UI every frame. Returns the texts to show on screen.</summary>
        public static List<string> Flush()
        {
            List<string> texts;
            lock (sync)
            {
                if (pending.Count == 0) return null;
                texts = new List<string>(pending);
                pending.Clear();
            }
            string when = "";
            try
            {
                DateTime d = Singleton<SimulationManager>.instance.m_currentGameTime;
                when = d.ToString("yyyy-MM-dd");
            }
            catch (Exception) { }
            foreach (string t in texts)
            {
                Entry en = new Entry();
                en.Text = t; en.When = when;
                History.Add(en);
                if (History.Count > 30) History.RemoveAt(0);
                if (Settings.I.Chirps) Chirp(t);
            }
            return ScreenNoticesOn ? texts : null;
        }

        static void Chirp(string text)
        {
            try
            {
                ChirpPanel cp = ChirpPanel.instance;
                if (cp == null) return;
                uint id = Singleton<MessageManager>.instance.GetRandomResidentID();
                string name = id != 0 ? Singleton<CitizenManager>.instance.GetCitizenName(id) : null;
                if (string.IsNullOrEmpty(name)) name = "Dynamic Climate";
                cp.AddMessage(new ClimateChirp(id, name, text), true);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[DynamicClimate] chirp failed: " + ex.Message);
            }
        }

        public static void Clear()
        {
            lock (sync) pending.Clear();
            History.Clear();
        }
    }
}
