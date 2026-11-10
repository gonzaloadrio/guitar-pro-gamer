using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Godot;

namespace GuitarProGamer
{
    // ==================================================================== main menu
    public partial class MenuView : Control
    {
        public event Action<string> Action;
        Button _continue, _play; Label _contSub, _levelLbl, _xpLbl; ProgressBar _levelBar; string _title = "";
        readonly Label[] _statNum = new Label[3];

        public MenuView()
        {
            SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            AddChild(UiSkin.Aurora(0.55f));
            // dark band on the left so the menu reads over the aurora
            var shade = new ColorRect { MouseFilter = MouseFilterEnum.Ignore };
            var grad = new Gradient(); grad.SetColor(0, new Color(0.01f, 0.02f, 0.06f, 0.9f)); grad.SetColor(1, new Color(0.01f, 0.02f, 0.06f, 0f));
            shade.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            var gt = new TextureRect { Texture = new GradientTexture2D { Gradient = grad, FillFrom = new Vector2(0.25f, 0), FillTo = new Vector2(0.75f, 0) }, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.Scale, MouseFilter = MouseFilterEnum.Ignore };
            gt.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            AddChild(gt);

            var margin = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore }; margin.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            margin.AddThemeConstantOverride("margin_left", 72); margin.AddThemeConstantOverride("margin_right", 56);
            margin.AddThemeConstantOverride("margin_top", 44); margin.AddThemeConstantOverride("margin_bottom", 32);
            AddChild(margin);
            var cols = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            margin.AddChild(cols);

            // ---------- left: logo + menu
            var left = new VBoxContainer { CustomMinimumSize = new Vector2(460, 0), MouseFilter = MouseFilterEnum.Ignore }; left.AddThemeConstantOverride("separation", 6);
            cols.AddChild(left);
            var logo1 = UiSkin.Lbl("GUITAR PRO", 30, UiSkin.Cyan); logo1.AddThemeFontOverride("font", UiSkin.TitleFont);
            var logo2 = UiSkin.Lbl("GAMER", 76, Colors.White); logo2.AddThemeFontOverride("font", UiSkin.TitleFont);
            logo2.AddThemeColorOverride("font_outline_color", UiSkin.Accent.Darkened(0.25f)); logo2.AddThemeConstantOverride("outline_size", 10);
            logo2.AddThemeColorOverride("font_shadow_color", new Color(UiSkin.Violet, 0.7f)); logo2.AddThemeConstantOverride("shadow_offset_x", 5); logo2.AddThemeConstantOverride("shadow_offset_y", 5);
            logo2.AddThemeConstantOverride("line_spacing", -10);
            left.AddChild(logo1); left.AddChild(logo2);
            left.AddChild(UiSkin.Lbl(I18n.T("Learn songs with your real guitar"), 15, UiSkin.Dim));
            left.AddChild(new Control { CustomMinimumSize = new Vector2(0, 14) });

            Button Item(string text, string sub, string icon, string act, Color accent, bool big = false)
            {
                var b = new Button { CustomMinimumSize = new Vector2(460, big ? 70 : 50), FocusMode = FocusModeEnum.All, Text = "", ClipContents = true };
                StyleBoxFlat Sb(Color bg, Color bar, int bw) { var st = UiSkin.Box(bg, bar, 8, 0, Vector4.Zero); st.BorderWidthLeft = bw; return st; }
                var hi = Sb(new Color(accent.Darkened(0.55f), 0.85f), accent, 6);
                b.AddThemeStyleboxOverride("normal", Sb(new Color(0.04f, 0.06f, 0.14f, big ? 0.7f : 0.4f), new Color(accent, 0.35f), 3));
                b.AddThemeStyleboxOverride("hover", hi); b.AddThemeStyleboxOverride("focus", hi);
                b.AddThemeStyleboxOverride("pressed", Sb(accent.Darkened(0.25f), Colors.White, 6));
                b.AddThemeStyleboxOverride("hover_pressed", Sb(accent.Darkened(0.25f), Colors.White, 6));
                var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore }; row.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
                row.OffsetLeft = 20; row.AddThemeConstantOverride("separation", 16);
                int isz = big ? 34 : 24;
                row.AddChild(new TextureRect { Texture = UiSkin.Icon(icon), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, CustomMinimumSize = new Vector2(isz, isz), Modulate = accent, MouseFilter = MouseFilterEnum.Ignore });
                var title = UiSkin.Lbl(text, big ? 30 : 20, Colors.White); title.AddThemeFontOverride("font", UiSkin.TitleFont); title.MouseFilter = MouseFilterEnum.Ignore;
                title.SizeFlagsVertical = SizeFlags.ShrinkCenter;
                row.AddChild(title);
                var subL = UiSkin.Lbl(sub, 13, UiSkin.Dim); subL.MouseFilter = MouseFilterEnum.Ignore; subL.ClipText = true; subL.SizeFlagsHorizontal = SizeFlags.ExpandFill; subL.SizeFlagsVertical = SizeFlags.ShrinkCenter;
                subL.HorizontalAlignment = HorizontalAlignment.Right;
                row.AddChild(subL);
                row.AddChild(new Control { CustomMinimumSize = new Vector2(8, 0), MouseFilter = MouseFilterEnum.Ignore });
                b.AddChild(row);
                b.SetMeta("sub", subL);
                void Slide(float x) { if (b.IsInsideTree()) b.CreateTween().SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out).TweenProperty(row, "offset_left", x, 0.14); }
                b.FocusEntered += () => { Slide(34); subL.AddThemeColorOverride("font_color", UiSkin.Text); };
                b.FocusExited += () => { Slide(20); subL.AddThemeColorOverride("font_color", UiSkin.Dim); };
                b.Pressed += () => Action?.Invoke(act);
                b.MouseEntered += () => b.GrabFocus();
                left.AddChild(b);
                return b;
            }
            _play = Item(I18n.T("PLAY"), I18n.T("Pick a song"), "play", "library", UiSkin.Accent, true);
            _continue = Item(I18n.T("CONTINUE"), " ", "skip", "continue", UiSkin.Green);
            _contSub = (Label)_continue.GetMeta("sub").AsGodotObject();
            Item(I18n.T("TUNER"), I18n.T("Tune your guitar"), "tuner", "tuner", UiSkin.Gold);
            Item(I18n.T("CHORDS"), I18n.T("Change-speed trainer"), "trainer", "trainer", UiSkin.Violet);
            Item(I18n.T("AMP"), I18n.T("Tone and presets"), "amp", "amp", UiSkin.Orange);
            Item(I18n.T("CONVERT"), I18n.T("Import .psarc songs"), "convert", "convert", UiSkin.Cyan);
            Item(I18n.T("OPTIONS"), I18n.T("Display and difficulty"), "menu", "opts", UiSkin.Text);
            Item(I18n.T("SETTINGS"), I18n.T("Audio devices, language"), "gear", "settings", UiSkin.Text);
            Item(I18n.T("QUIT"), I18n.T("Back to the desktop"), "power", "quit", UiSkin.Red);
            left.AddChild(new Control { SizeFlagsVertical = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore });
            left.AddChild(UiSkin.Lbl(I18n.T("↑ ↓  Move      Enter  Select      F11  Fullscreen"), 12, UiSkin.Dim));

            cols.AddChild(UiSkin.Spacer());

            // ---------- right: player card
            var right = new VBoxContainer { CustomMinimumSize = new Vector2(340, 0), MouseFilter = MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.End };
            cols.AddChild(right);
            var card = new PanelContainer();
            card.AddThemeStyleboxOverride("panel", UiSkin.Box(new Color(0.04f, 0.06f, 0.14f, 0.82f), new Color(UiSkin.Gold, 0.55f), 14, 1, new Vector4(20, 16, 20, 16)));
            right.AddChild(card);
            var cv = UiSkin.Col(8); card.AddChild(cv);
            _levelLbl = UiSkin.Lbl("", 30, UiSkin.Gold); _levelLbl.AddThemeFontOverride("font", UiSkin.TitleFont);
            _levelBar = new ProgressBar { ShowPercentage = false, CustomMinimumSize = new Vector2(300, 12) };
            _levelBar.AddThemeStyleboxOverride("fill", UiSkin.Box(UiSkin.Gold, null, 7, 0, Vector4.Zero));
            _xpLbl = UiSkin.Lbl("", 12, UiSkin.Dim);
            cv.AddChild(_levelLbl); cv.AddChild(_levelBar); cv.AddChild(_xpLbl);
            var stats = new HBoxContainer(); stats.AddThemeConstantOverride("separation", 0);
            cv.AddChild(new Control { CustomMinimumSize = new Vector2(0, 4) });
            cv.AddChild(stats);
            string[] caps = { "SONGS", "PLAYS", "STARS" };
            for (int i = 0; i < 3; i++)
            {
                var sv = UiSkin.Col(0); sv.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                _statNum[i] = UiSkin.Lbl("0", 26, i == 2 ? UiSkin.Gold : Colors.White, HorizontalAlignment.Center); _statNum[i].AddThemeFontOverride("font", UiSkin.TitleFont);
                sv.AddChild(_statNum[i]);
                sv.AddChild(UiSkin.Lbl(I18n.T(caps[i]), 11, UiSkin.Dim, HorizontalAlignment.Center));
                stats.AddChild(sv);
            }
            VisibilityChanged += () => { if (Visible && IsInsideTree()) { Refresh(); _play.CallDeferred("grab_focus"); } };
        }

        /// <summary>title: currently open song ("" if none).</summary>
        public void Refresh(string title = "")
        {
            if (title != "") _title = title;
            _continue.Visible = _title != "";
            _contSub.Text = _title;
            long xp = Cfg.Xp; var lv = Cfg.LevelOf(xp);
            _levelLbl.Text = I18n.F("LEVEL %d", lv.lvl);
            _levelBar.MaxValue = lv.hi - lv.lo; _levelBar.Value = xp - lv.lo;
            _xpLbl.Text = I18n.F("%d / %d XP to the next level", (int)(xp - lv.lo), (int)(lv.hi - lv.lo));
            int plays = 0, stars = 0; var best = new Dictionary<string, int>();
            foreach (var kv in Cfg.Songs())
            {
                if (kv.Value is not JsonObject e || Cfg.EI(e, "plays") <= 0) continue;
                plays += Cfg.EI(e, "plays");
                int h = kv.Key.LastIndexOf('#');
                string bs = h > 0 ? kv.Key.Substring(0, h) : kv.Key;
                best[bs] = Math.Max(best.GetValueOrDefault(bs), Cfg.EI(e, "stars"));
            }
            foreach (var b in best.Values) stars += b;
            _statNum[0].Text = best.Count.ToString(); _statNum[1].Text = plays.ToString(); _statNum[2].Text = $"★ {stars}";
        }
    }

    // ==================================================================== results
    public partial class ResultView : Control
    {
        public event Action Retry, ChooseSong, GoMenu;
        RunSummary _d;
        PanelContainer _card; Label[] _stars = new Label[3]; Label _acc, _score, _combo, _rank, _title, _sub, _weak, _xpLbl, _badge;
        ColorRect[] _fills = new ColorRect[4]; Label[] _counts = new Label[4]; Control _heat, _confCanvas; ProgressBar _xp; Button _retryBtn;
        readonly List<(Vector2 p, Vector2 v, Color c, float r, float w)> _conf = new(); double _confT; bool _confOn;
        readonly Control[] _barTracks = new Control[4];

        public ResultView()
        {
            SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect); Visible = false; MouseFilter = MouseFilterEnum.Stop;
            AddChild(new ColorRect { Color = new Color(0.01f, 0.02f, 0.06f, 0.86f) }.With(c => c.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect)));
            var center = new CenterContainer(); center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect); AddChild(center);
            _card = new PanelContainer { CustomMinimumSize = new Vector2(640, 0) };
            _card.AddThemeStyleboxOverride("panel", UiSkin.Box(new Color(0.06f, 0.08f, 0.17f, 0.98f), UiSkin.Gold, 20, 2, new Vector4(28, 22, 28, 24)));
            center.AddChild(_card);
            var col = new VBoxContainer(); col.AddThemeConstantOverride("separation", 10); _card.AddChild(col);
            _title = UiSkin.Lbl("", 30, UiSkin.Gold, HorizontalAlignment.Center); col.AddChild(_title);
            _sub = UiSkin.Lbl("", 15, UiSkin.Dim, HorizontalAlignment.Center); col.AddChild(_sub);
            var starRow = UiSkin.Row(); starRow.Alignment = BoxContainer.AlignmentMode.Center;
            for (int i = 0; i < 3; i++) { _stars[i] = UiSkin.Lbl("★", 64, Colors.White, HorizontalAlignment.Center); _stars[i].PivotOffset = new Vector2(32, 36); starRow.AddChild(_stars[i]); }
            col.AddChild(starRow);
            _rank = UiSkin.Lbl("", 18, UiSkin.Text, HorizontalAlignment.Center); col.AddChild(_rank);
            _badge = UiSkin.Lbl("", 15, UiSkin.Green, HorizontalAlignment.Center); col.AddChild(_badge);
            var stats = UiSkin.Row(); stats.Alignment = BoxContainer.AlignmentMode.Center; stats.AddThemeConstantOverride("separation", 44);
            (_acc, var a) = Stat(I18n.T("ACCURACY")); (_score, var b) = Stat(I18n.T("SCORE")); (_combo, var c) = Stat(I18n.T("MAX COMBO"));
            stats.AddChild(a); stats.AddChild(b); stats.AddChild(c); col.AddChild(stats);
            var names = new[] { ("PERFECT", UiSkin.Green), ("GOOD", new Color("#9ad84c")), ("OK", UiSkin.Gold), ("MISSED", UiSkin.Red) };
            for (int i = 0; i < 4; i++)
            {
                var row = UiSkin.Row();
                row.AddChild(UiSkin.Lbl(I18n.T(names[i].Item1), 13, UiSkin.Dim).With(l => l.CustomMinimumSize = new Vector2(90, 0)));
                var track = new Control { CustomMinimumSize = new Vector2(380, 14), SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter };
                track.AddChild(new ColorRect { Color = new Color(1, 1, 1, 0.06f) }.With(r => r.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect)));
                _fills[i] = new ColorRect { Color = names[i].Item2, Size = new Vector2(0, 14) };
                track.AddChild(_fills[i]);
                _barTracks[i] = track;
                row.AddChild(track);
                _counts[i] = UiSkin.Lbl("0", 14, UiSkin.Text, HorizontalAlignment.Right); _counts[i].CustomMinimumSize = new Vector2(46, 0);
                row.AddChild(_counts[i]);
                col.AddChild(row);
            }
            col.AddChild(UiSkin.Lbl(I18n.T("Bars"), 13, UiSkin.Dim));
            _heat = new Control { CustomMinimumSize = new Vector2(0, 26) }; _heat.Draw += DrawHeat; col.AddChild(_heat);
            _weak = UiSkin.Lbl("", 14, UiSkin.Orange); _weak.AutowrapMode = TextServer.AutowrapMode.WordSmart; col.AddChild(_weak);
            _xpLbl = UiSkin.Lbl("", 14, UiSkin.Text); col.AddChild(_xpLbl);
            _xp = new ProgressBar { ShowPercentage = false, CustomMinimumSize = new Vector2(0, 12) }; col.AddChild(_xp);
            var btns = UiSkin.Row(); btns.Alignment = BoxContainer.AlignmentMode.Center;
            _retryBtn = UiSkin.Btn(I18n.T("↻ Retry"), () => Retry?.Invoke()); _retryBtn.CustomMinimumSize = new Vector2(150, 46);
            btns.AddChild(_retryBtn);
            btns.AddChild(UiSkin.Btn(I18n.T("Songs"), () => ChooseSong?.Invoke()).With(x => x.CustomMinimumSize = new Vector2(130, 46)));
            btns.AddChild(UiSkin.Btn(I18n.T("Menu"), () => GoMenu?.Invoke()).With(x => x.CustomMinimumSize = new Vector2(130, 46)));
            col.AddChild(btns);
            _confCanvas = new Control { MouseFilter = MouseFilterEnum.Ignore }; _confCanvas.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            _confCanvas.Draw += DrawConfetti; AddChild(_confCanvas);
        }

        (Label, Control) Stat(string caption)
        {
            var v = new VBoxContainer(); v.AddThemeConstantOverride("separation", 0);
            var val = UiSkin.Lbl("0", 38, Colors.White, HorizontalAlignment.Center);
            v.AddChild(val); v.AddChild(UiSkin.Lbl(caption, 12, UiSkin.Dim, HorizontalAlignment.Center));
            return (val, v);
        }

        public void ShowSummary(RunSummary d)
        {
            _d = d; Visible = true;
            _title.Text = I18n.T("SONG COMPLETE!");
            _sub.Text = $"{d.Title} — {d.Artist} · {d.Track}";
            int st = d.Stars;
            _rank.Text = new[] { I18n.T("Keep practicing: every pass counts"), I18n.T("Nice! You're on the right track"), I18n.T("Great! Almost perfect"), I18n.T("PERFECT! Mastered") }[st];
            var badges = new List<string>();
            if (d.Record) badges.Add(I18n.T("NEW RECORD!"));
            if (d.PrevAcc > 0 && d.Acc > d.PrevAcc) badges.Add(I18n.F("+%d %% over your best accuracy", Math.Round(d.Acc - d.PrevAcc)));
            _badge.Text = string.Join("  ·  ", badges); _badge.Visible = badges.Count > 0;
            var c = d.Counts;
            int[] vals = { c["perfect"], c["good"], c["ok"], c["wrong"] + c["miss"] };
            int total = Math.Max(1, vals.Sum());
            for (int i = 0; i < 3; i++) { _stars[i].Modulate = new Color(0.3f, 0.32f, 0.4f, 0.7f); _stars[i].Scale = Vector2.One; }
            _acc.Text = "0 %"; _score.Text = "0"; _combo.Text = "0";
            for (int i = 0; i < 4; i++) { _fills[i].Size = new Vector2(0, 14); _counts[i].Text = "0"; }
            var weak = d.Meas.Where(m => m.pct >= 0 && m.pct < 70).OrderBy(m => m.pct).ToList();
            if (weak.Count == 0) { _weak.Text = I18n.T("No weak bars: great job!"); _weak.AddThemeColorOverride("font_color", UiSkin.Green); }
            else
            {
                _weak.Text = I18n.F("To review: bar %s%s   (use “Repeat bars” in Options)", string.Join(", ", weak.Take(6).Select(m => m.number)), weak.Count > 6 ? "…" : "");
                _weak.AddThemeColorOverride("font_color", UiSkin.Orange);
            }
            _heat.QueueRedraw();
            double lo = d.LvlLo, hi = d.LvlHi;
            _xp.MaxValue = hi - lo; _xp.Value = Math.Clamp(d.XpBefore - lo, 0, hi - lo);
            _xpLbl.Text = d.LevelUp > 0 ? I18n.F("LEVEL UP: %d!  +%d XP", d.LevelUp, d.Score) : I18n.F("Level %d · +%d XP", d.Lvl, d.Score);
            var tw = CreateTween().SetParallel(true);
            _card.Modulate = new Color(1, 1, 1, 0);
            _card.PivotOffset = _card.Size * 0.5f; _card.Scale = new Vector2(0.92f, 0.92f);
            tw.TweenProperty(_card, "modulate:a", 1.0, 0.25);
            tw.TweenProperty(_card, "scale", Vector2.One, 0.3).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
            tw.TweenMethod(Callable.From<double>(v => _acc.Text = $"{(int)Math.Round(v)} %"), 0.0, d.Acc, 1.2).SetDelay(0.3);
            tw.TweenMethod(Callable.From<double>(v => _score.Text = ((int)v).ToString()), 0.0, (double)d.Score, 1.2).SetDelay(0.3);
            tw.TweenMethod(Callable.From<double>(v => _combo.Text = ((int)v).ToString()), 0.0, (double)d.MaxCombo, 1.0).SetDelay(0.3);
            for (int i = 0; i < 4; i++)
            {
                int ii = i; double trW = _barTracks[i].Size.X > 10 ? _barTracks[i].Size.X : 380;
                double target = trW * vals[i] / total;
                tw.TweenMethod(Callable.From<double>(v => _fills[ii].Size = new Vector2((float)v, 14)), 0.0, target, 0.8).SetDelay(0.4 + i * 0.12).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
                int cv = vals[i];
                tw.TweenMethod(Callable.From<double>(v => _counts[ii].Text = ((int)v).ToString()), 0.0, (double)cv, 0.8).SetDelay(0.4 + i * 0.12);
            }
            double xpTo = Math.Clamp(d.XpAfter - lo, 0, hi - lo);
            if (d.LevelUp > 0) { xpTo = (hi - lo) * 0.05; _xp.Value = 0; }
            tw.TweenProperty(_xp, "value", xpTo, 1.2).SetDelay(0.8).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
            for (int i = 0; i < 3; i++)
                if (i < st)
                {
                    var star = _stars[i];
                    tw.TweenCallback(Callable.From(() => PopStar(star))).SetDelay(0.7 + i * 0.35);
                }
            if (st >= 3) GetTree().CreateTimer(1.9).Timeout += StartConfetti;
            _retryBtn.GrabFocus();
        }

        void PopStar(Label star)
        {
            star.Modulate = new Color(1f, 0.82f, 0.25f, 1f); star.Scale = new Vector2(2.2f, 2.2f);
            CreateTween().TweenProperty(star, "scale", Vector2.One, 0.35).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        }

        void StartConfetti()
        {
            if (!Visible) return;
            _conf.Clear();
            var cols = new[] { UiSkin.Gold, UiSkin.Green, UiSkin.Accent, UiSkin.Red, UiSkin.Violet };
            for (int i = 0; i < 160; i++)
                _conf.Add((new Vector2(Size.X * 0.5f + (float)GD.RandRange(-80, 80), Size.Y * 0.3f), new Vector2((float)GD.RandRange(-460, 460), (float)GD.RandRange(-660, -120)), cols[GD.Randi() % 5], (float)GD.RandRange(0, Mathf.Tau), (float)GD.RandRange(-8, 8)));
            _confOn = true; _confT = 0;
        }

        public override void _Process(double dt)
        {
            if (!_confOn) return;
            _confT += dt;
            for (int i = 0; i < _conf.Count; i++)
            {
                var c = _conf[i];
                c.v.Y += (float)(700 * dt); c.v.X *= (float)(1 - 0.6 * dt); c.p += c.v * (float)dt; c.r += c.w * (float)dt;
                _conf[i] = c;
            }
            if (_confT > 3.5) { _confOn = false; _conf.Clear(); }
            _confCanvas.QueueRedraw();
        }

        void DrawConfetti()
        {
            foreach (var c in _conf)
            {
                float a = (float)Math.Clamp(1.0 - (_confT - 2.5) / 1.0, 0, 1);
                var dir = Vector2.FromAngle(c.r) * 6f;
                _confCanvas.DrawLine(c.p - dir, c.p + dir, new Color(c.c, a), 4f);
            }
        }

        void DrawHeat()
        {
            if (_d == null || _d.Meas.Count == 0) return;
            float w = _heat.Size.X, cw = w / _d.Meas.Count;
            for (int i = 0; i < _d.Meas.Count; i++)
            {
                int pct = _d.Meas[i].pct;
                var col = pct >= 90 ? UiSkin.Green : pct >= 80 ? new Color("#9ad84c") : pct >= 70 ? UiSkin.Gold : pct >= 0 ? UiSkin.Red : UiSkin.Border;
                _heat.DrawRect(new Rect2(i * cw + 0.5f, 0, Math.Max(cw - 1f, 1f), _heat.Size.Y), new Color(col, pct >= 0 ? 0.9f : 0.4f));
            }
        }

        public override void _GuiInput(InputEvent e) { AcceptEvent(); }
    }

    // ==================================================================== in-game song search
    public partial class SearchDialog : ModalWindow
    {
        public LibraryView Lib;
        public SearchDialog(Main a) : base(a, I18n.T("Search songs"), new Vector2(1140, 700))
        {
            Lib = new LibraryView(Main.Modes, true) { CustomMinimumSize = new Vector2(1100, 630) };
            Lib.SetAnchorsAndOffsetsPreset(LayoutPreset.TopLeft);
            Lib.ExtraPaths = () => app.Songs.Library.Select(e => e.Path);
            Lib.BackPressed += Close;
            Lib.OpenConverter += () => { Close(); app.Dialogs.Conv.Open(); };
            Lib.ManageLibrary += () => app.Dialogs.Manager.Open();
            Lib.PlaySong += (p, m) => { Close(); app.PlayFromLibrary(p, m); };
            Lib.SongDeleted += app.Songs.OnSongDeleted;
            Lib.EditSong += p => { Close(); if (app.Songs.LoadSongFile(p) == "") app.Editor.OpenCurrent("game"); };
            Lib.NewSong += () => { Close(); app.Songs.AddNew(SongEdit.NewSong(I18n.T("New song"))); app.Editor.OpenCurrent("game"); };
            Body.AddChild(Lib);
            Lib.Visible = false;
        }

        public override void OnOpen() { Lib.Visible = true; Lib.Refresh(); Lib.FocusSearch(); }
    }
}
