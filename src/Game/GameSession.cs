using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace GuitarProGamer
{
    public class GradeInfo
    {
        public string Label; public Color Color; public int Points; public double Weight;
        public GradeInfo(string l, string c, int p, double w) { Label = l; Color = new Color(c); Points = p; Weight = w; }
    }

    public class NoteResult { public string Grade; public double? Dt, Cents; public List<int> Extras = new(); }

    public class Popup
    {
        public string Label, Detail;
        public Color Color;
        public double T;
        public int Points;
    }

    /// <summary>Pending highway effect. Capture the combo before another note can change it in the same frame.</summary>
    public class FxEvent { public int Idx; public string Grade = ""; public double T; public int Combo; public bool Restart, Free; }

    public class RunSummary
    {
        public double Acc; public int Stars, Score, MaxCombo; public Dictionary<string, int> Counts = new();
        public bool Record; public int LevelUp;
        public string Title = "", Artist = "", Track = "";
        public int PrevAcc; public List<(int number, int pct)> Meas = new();
        public long XpBefore, XpAfter; public int Lvl, LvlLo, LvlHi;
        public bool Learning, Practice; public int FirstTry, Completed, Total;
        public bool Full;      // full pass (result screen) vs. looped block (only an on-screen summary)
    }

    /// <summary>Result of the current pass: graded notes, score, combo and notices.</summary>
    public class GameSession
    {
        public static readonly Dictionary<string, GradeInfo> Grades = new()
        {
            ["perfect"] = new("PERFECT", "#4cc94c", 100, 1.0),
            ["good"] = new("GOOD", "#9ad84c", 70, 0.75),
            ["ok"] = new("OK", "#f2d43a", 40, 0.5),
            ["wrong"] = new("WRONG NOTE", "#e8504a", 0, 0.0),
            ["miss"] = new("MISS", "#8a8a8a", 0, 0.0),
        };
        public static readonly string[] Order = { "miss", "wrong", "ok", "good", "perfect" };

        public readonly HashSet<int> Retried = new();
        public int Completed => Counts["perfect"] + Counts["good"] + Counts["ok"];
        public int FirstTry { get; private set; }
        public static bool Ranked(int mode, bool loop, bool partial, int difficulty, double speed) =>
            mode == 2 && !loop && !partial && difficulty == 0 && speed >= 1.0;
        public Dictionary<int, NoteResult> Results = new();
        public int Score, Combo, MaxCombo;
        public Dictionary<string, int> Counts = new();
        public Popup LastPopup { get; private set; }
        public FxEvent Milestone { get; private set; }
        public (int Count, double Time) LostCombo { get; private set; }
        public RunSummary Summary;
        public double SummaryUntil;
        public string BannerText = ""; public double BannerUntil;
        public readonly List<FxEvent> Fx = new();

        public static string TierTiming(double dtMs)
        {
            double a = Math.Abs(dtMs);
            return a <= 60.0 ? "perfect" : a <= 120.0 ? "good" : a <= 200.0 ? "ok" : "";
        }
        public static string TierCents(double c)
        {
            double a = Math.Abs(c);
            return a <= 15.0 ? "perfect" : a <= 30.0 ? "good" : a <= 45.0 ? "ok" : "";
        }
        public static string Worst(string a, string b)
        {
            if (a == "" || b == "") return "wrong";
            return Array.IndexOf(Order, a) < Array.IndexOf(Order, b) ? a : b;
        }
        public static int Multiplier(int c) => 1 + Math.Min(c / 10, 3);
        public static bool IsMilestone(int combo) => combo is 5 or 25 || (combo > 0 && combo % 10 == 0);
        public static int StarsFor(double acc) => acc >= 92.0 ? 3 : acc >= 80.0 ? 2 : acc >= 60.0 ? 1 : 0;

        public GameSession() { Reset(); }

        public void Reset()
        {
            Summary = null; SummaryUntil = 0; BannerText = ""; BannerUntil = 0;
            NewPass();
        }

        public void NewPass()
        {
            FirstTry = 0; Retried.Clear(); Results = new(); Score = 0; Combo = 0; MaxCombo = 0;
            Counts = new() { ["perfect"] = 0, ["good"] = 0, ["ok"] = 0, ["wrong"] = 0, ["miss"] = 0 };
            LastPopup = null; Milestone = null; LostCombo = default;
            Fx.Clear();
            Fx.Add(new FxEvent { Restart = true });
        }

        public void Retry(int idx, double now)
        {
            Retried.Add(idx);
            Milestone = null;
            LastPopup = null;
            Fx.Add(new FxEvent { Idx = idx, Grade = "wrong", T = now });
        }

        public void Add(int idx, string grade, double? dt = null, double? cents = null, List<int> extras = null)
        {
            if (Results.ContainsKey(idx)) return;
            extras ??= new();
            if (extras.Count > 0 && grade == "perfect") grade = "good";
            var g = Grades[grade];
            int previous = Combo, points = g.Points * Multiplier(previous);
            if (g.Points > 0)
            {
                if (!Retried.Contains(idx)) FirstTry++;
                Score += points;
                Combo++;
                MaxCombo = Math.Max(MaxCombo, Combo);
            }
            else { Combo = 0; Milestone = null; }
            Counts[grade]++;
            double now = Time.GetTicksMsec() / 1000.0;
            var fx = new FxEvent { Idx = idx, Grade = grade, T = now, Combo = Combo };
            Fx.Add(fx);
            if (IsMilestone(Combo)) { Milestone = fx; LostCombo = default; }
            if (points == 0 && previous > 0) LostCombo = (previous, now);
            Results[idx] = new NoteResult { Grade = grade, Dt = dt, Cents = cents, Extras = extras };
            var extra = new List<string>();
            if (dt != null && (grade is "perfect" or "good" or "ok"))
            {
                if (Math.Abs(dt.Value) > 40.0) extra.Add(I18n.T(dt < 0 ? "EARLY" : "LATE"));
                else extra.Add(I18n.T("On time"));
                extra.Add(I18n.Sprintf("%+.0f ms", dt.Value));
            }
            // right note but badly tuned: say so instead of a plain "wrong note"
            bool outOfTune = grade == "wrong" && cents != null && Math.Abs(cents.Value) <= 100.0;
            if (cents != null && Math.Abs(cents.Value) > 12.0 && (grade is "good" or "ok" || outOfTune))
            {
                extra.Add(I18n.T(cents > 0 ? "sharp" : "flat"));
                if (outOfTune) extra.Add(I18n.Sprintf("%+.0f cents", cents.Value));
            }
            if (extras.Count > 0)
                extra.Add(I18n.F(extras.Count == 1 ? "extra string %s" : "extra strings %s", string.Join(", ", extras)));
            LastPopup = new Popup
            {
                Label = I18n.T(outOfTune ? "OUT OF TUNE" : g.Label),
                Detail = string.Join(" · ", extra),
                Color = outOfTune ? new Color("#ff9a3c") : grade == "miss" ? new Color("#ff526c") : g.Color,
                T = now, Points = points
            };
        }

        /// <summary>% accuracy: weighted average of what was graded (or over n notes).</summary>
        public double Accuracy(int n = 0)
        {
            if (Results.Count == 0) return 0.0;
            double total = Results.Values.Sum(r => Grades[r.Grade].Weight);
            return 100.0 * total / (n > 0 ? n : Results.Count);
        }
    }
}
