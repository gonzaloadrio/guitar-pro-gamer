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
        readonly Main app;
        readonly List<Button> _items = new();
        readonly Label _hint, _levelLbl, _xpLbl, _stats, _eyebrow, _title, _detail;
        readonly Button _primary, _signal;
        readonly ProgressBar _levelBar;
        double _hintT;
        bool resume;

        public MenuView(Main main)
        {
            app = main;
            SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            AddChild(UiSkin.Aurora(1));
            var art = new TextureRect { Texture = GuitarArt(), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, MouseFilter = MouseFilterEnum.Ignore,
                AnchorLeft = 0.51f, AnchorRight = 0.97f, AnchorTop = 0.075f, AnchorBottom = 0.768f };
            AddChild(art);
            var col = UiSkin.Col(12);
            col.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            col.AnchorLeft = .055f; col.AnchorRight = .945f; col.AnchorTop = .05f; col.AnchorBottom = .96f;
            AddChild(col);
            Label Heading(string text, int size, Color ink)
            {
                var l = UiSkin.Lbl(text, size, ink);
                l.AddThemeFontOverride("font", UiSkin.TitleFont);
                return l;
            }
            Button Item(string text, string icon, string act)
            {
                var b = UiSkin.Btn(I18n.T(text), () => Action?.Invoke(act == "start" ? (resume ? "continue" : "lesson") : act), icon);
                b.FocusMode = FocusModeEnum.All;
                b.CustomMinimumSize = new Vector2(0, 46);
                b.AddThemeConstantOverride("h_separation", 10);
                b.AddThemeStyleboxOverride("normal", UiSkin.Box(new Color("#102338ee"), new Color("#284057"), 12));
                b.SetMeta("act", act);
                _items.Add(b);
                return b;
            }
            _levelLbl = Heading("", 18, UiSkin.Gold);
            _xpLbl = UiSkin.Lbl("", 13, UiSkin.Text);
            _levelBar = new ProgressBar { ShowPercentage = false, CustomMinimumSize = new Vector2(214, 7) };
            var brand = UiSkin.Row(Heading("GUITAR PRO", 23, Colors.White), Heading("GAMER", 23, UiSkin.Accent));
            col.AddChild(UiSkin.Row(brand, UiSkin.Spacer(), UiSkin.Col(5, UiSkin.Row(_levelLbl, UiSkin.Spacer(), _xpLbl), _levelBar)));
            Control Space() => new Control { SizeFlagsVertical = SizeFlags.ExpandFill };
            col.AddChild(Space());
            _eyebrow = UiSkin.Lbl("", 16, UiSkin.Cyan);
            _title = Heading("", 54, Colors.White);
            _title.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            _title.MaxLinesVisible = 2;
            _title.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            _detail = UiSkin.Lbl("", 17, UiSkin.Text);
            _detail.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            _primary = Item("", "play", "start");
            _primary.CustomMinimumSize = new Vector2(195, 58);
            _primary.AddThemeFontSizeOverride("font_size", 18);
            _primary.AddThemeStyleboxOverride("normal", UiSkin.Box(UiSkin.Accent, null, 12));
            _primary.AddThemeStyleboxOverride("hover", UiSkin.Box(UiSkin.Cyan, null, 12));
            _primary.AddThemeStyleboxOverride("focus", UiSkin.Box(Colors.Transparent, Colors.White, 12, 3));
            foreach (string state in new[] { "normal", "hover", "focus" })
            {
                _primary.AddThemeColorOverride("icon_" + state + "_color", UiSkin.Bg);
                _primary.AddThemeColorOverride(state == "normal" ? "font_color" : "font_" + state + "_color", UiSkin.Bg);
            }
            var library = Item("Library", "folder", "library");
            library.CustomMinimumSize = new Vector2(170, 58);
            library.AddThemeFontSizeOverride("font_size", 18);
            var hero = UiSkin.Col(10, _eyebrow, _title, _detail, new Control(), UiSkin.Row(_primary, library));
            hero.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
            col.AddChild(hero);
            void ResizeHero()
            {
                hero.CustomMinimumSize = new Vector2(Size.X * 0.46f, 0);
                _title.AddThemeFontSizeOverride("font_size", (int)Math.Clamp(Size.X * .046, 38, 68));
            }
            Resized += ResizeHero;
            ResizeHero();
            col.AddChild(Space());
            _signal = Item("Check input", "gear", "settings");
            _stats = UiSkin.Lbl("", 15, UiSkin.Cyan);
            col.AddChild(UiSkin.Row(_signal, UiSkin.Spacer(), _stats));
            var dock = UiSkin.Row();
            foreach (var b in new[] { Item("Tuner", "tuner", "tuner"), Item("Chord trainer", "trainer", "trainer"),
                Item("Amp", "amp", "amp"), Item("Song options", "menu", "opts"), Item("Settings", "gear", "settings"), Item("Quit", "power", "quit") })
            {
                b.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                b.CustomMinimumSize = new Vector2(0, 56);
                dock.AddChild(b);
            }
            col.AddChild(dock);
            _hint = UiSkin.Lbl("", 14, UiSkin.Dim.Lightened(0.32f));
            col.AddChild(_hint);
            SetHint();
        }

        // Resolution independent illustration. The string runs and fret spacing follow the neck.
        static Texture2D GuitarArt()
        {
            var svg = new System.Text.StringBuilder("""
                <svg xmlns="http://www.w3.org/2000/svg" width="600" height="600" viewBox="0 0 600 600">
                <defs>
                <linearGradient id="finish" x2="0.85" y2="1">
                <stop stop-color="#bffbff"/><stop offset=".13" stop-color="#30dcf2"/><stop offset=".38" stop-color="#167fba"/>
                <stop offset=".8" stop-color="#13284e"/><stop offset="1" stop-color="#0a112c"/></linearGradient>
                </defs>
                <g transform="translate(300 300) rotate(34) translate(-300 -300)">
                <path d="M288 115 L259 83 L266 28 Q273 -6 319 -10 Q335 -10 329 15 L314 115 Z" fill="#122945" stroke="#81f6ff" stroke-width="3"/>
                <path d="M278 378 C242 361 242 303 249 272 Q253 244 233 253 C172 280 190 350 194 383 C204 425 138 437 153 526 C170 630 407 645 440 549 C470 461 392 436 401 391 Q418 313 389 314 C367 313 386 385 323 378Z" fill="url(#finish)" stroke="#071831" stroke-width="11"/>
                <path d="M233 260 C182 294 201 356 201 387 C199 439 127 453 174 548" stroke="#9ef7ff" stroke-width="4" fill="none"/>
                <path d="M282 387 Q321 404 373 372 C362 421 393 465 409 498 Q414 524 378 518 L269 475 L245 409 L255 335Z" fill="#09182e" stroke="#81bdd3" stroke-width="2"/>
                <path d="M285 108 H315 L323 396 H277Z" fill="#112239" stroke="#080f21" stroke-width="6"/>
                <path d="M284 109 H316" stroke="#f8ebc7" stroke-width="6"/>
                <rect x="266" y="406" width="68" height="21" rx="5" fill="#b9dae5"/>
                <rect x="266" y="447" width="68" height="21" rx="5" fill="#b9dae5"/>
                <rect x="265" y="483" width="70" height="14" rx="3" fill="#080f21" stroke="#b9dae5" stroke-width="3"/>
                <g fill="#071126" stroke="#b9dae5" stroke-width="3"><circle cx="359" cy="454" r="10"/><circle cx="381" cy="488" r="10"/></g>
                """);
            for (int i = 1; i <= 22; i++)
            {
                int y = 110 + (int)(393 * (1 - Math.Pow(2, -i / 12.0)));
                int w = 15 + (y - 110) / 36;
                svg.Append($"<path d='M{300-w} {y}h{w*2}' stroke='#a6bfce' stroke-width='2'/>");
                if (i is 3 or 5 or 7 or 9 or 12 or 15 or 17 or 19 or 21) svg.Append($"<circle cx='300' cy='{y-6}' r='3' fill='#d2fdff'/>");
            }
            for (int i = 0; i < 6; i++)
            {
                int y = 10 + i * 14, x = 278 - i * 2;
                svg.Append($"<circle cx='{x-15}' cy='{y}' r='7' fill='#ddebf4' stroke='#081831' stroke-width='3'/><circle cx='{x}' cy='{y}' r='5' fill='#adbfc9'/>");
                svg.Append($"<path d='M{x} {y} L{288+i*5} 110 L{280+i*8} 491' fill='none' stroke='#ebfcff' stroke-width='1' opacity='.72'/>");
            }
            svg.Append("</g></svg>");
            using var image = new Image();
            image.LoadSvgFromString(svg.ToString(), 2);
            return ImageTexture.CreateFromImage(image);
        }

        void SetHint()
        {
            _hint.Text = I18n.T("↑ ↓  Move      Enter  Select      F11  Fullscreen");
            if (Cfg.GetB("guitar_nav", true)) _hint.Text += "\n" + I18n.T("With the guitar:  1st string ↑      6th string ↓      strum all the strings = select");
            _hint.AddThemeColorOverride("font_color", UiSkin.Dim.Lightened(.32f));
        }

        public override void _Process(double dt)
        {
            if (!IsVisibleInTree()) return;
            bool signal = app.Eng.Running && app.Eng.InPeak > 0.002;
            _signal.Text = I18n.T(!app.Eng.Running ? "Audio off" : signal ? "Input detected" : "Check input");
            _signal.Modulate = signal ? UiSkin.Green : Colors.White;
            if (_hintT > 0 && (_hintT -= dt) <= 0) SetHint();
        }

        /// <summary>Menu driven by the guitar: 1st string = up, 6th string = down, strum = select.</summary>
        public void GuitarMove(GuitarNav.Move m)
        {
            if (!Visible) return;
            var vis = _items.Where(b => b.Visible).ToList();
            int i = vis.FindIndex(b => b.HasFocus());
            if (m == GuitarNav.Move.Enter)
            {
                if (i < 0) return;
                // a stray strum must not close the game: Quit is only for the keyboard and the mouse
                if (vis[i].GetMeta("act").AsString() == "quit") { Flash(I18n.T("To quit, press Enter or click.")); return; }
                Flash(I18n.T("♪ Strum: select"));
                vis[i].EmitSignal(BaseButton.SignalName.Pressed);
                return;
            }
            int n = vis.Count;
            int j = i < 0 ? 0 : (i + (m == GuitarNav.Move.Next ? 1 : -1) + n) % n;
            vis[j].GrabFocus();
            Flash(m == GuitarNav.Move.Next ? I18n.T("♪ 6th string: down") : I18n.T("♪ 1st string: up"));
        }

        void Flash(string t) { _hint.Text = t + "\n "; _hint.AddThemeColorOverride("font_color", UiSkin.Gold); _hintT = 1.2; }

        public void Refresh()
        {
            var p = app.Player;
            resume = app.Song != null && p.Track != null && !p.Finished &&
                (Cfg.GetStrList("recent_songs").Contains(SongCatalog.KeyFor(app.Song.Path)) || p.Pos > p.Track.Measures[0].Start);
            _eyebrow.Text = I18n.T(resume ? "LAST SESSION" : "FIRST LESSON");
            _title.Text = resume ? app.Song.Title : I18n.T("Play your first note");
            _title.TooltipText = _title.Text;
            _detail.Text = resume ? I18n.F("Bar %d of %d", Math.Max(1, p.Track.Measures.FindLastIndex(m => m.Start <= p.Pos) + 1), p.Track.Measures.Count)
                + $"   ·   {app.SpeedPct:0} %   ·   " + I18n.T(new[] { "Listen", "Learn", "Challenge" }[app.Mode])
                : I18n.T("Start with open strings. The song waits for you.");
            _primary.Text = I18n.T(resume ? "Resume" : "Start lesson");
            var lv = Cfg.LevelOf(Cfg.Xp);
            _levelLbl.Text = I18n.F("LEVEL %d", lv.lvl);
            _levelBar.MaxValue = lv.hi - lv.lo; _levelBar.Value = Cfg.Xp - lv.lo;
            _xpLbl.Text = $"{Cfg.Xp:N0} XP";
            int plays = 0;
            var best = new Dictionary<string, int>();
            foreach (var kv in Cfg.Songs())
            {
                if (kv.Value is not JsonObject e || Cfg.EI(e, "plays") <= 0) continue;
                plays += Cfg.EI(e, "plays");
                string key = kv.Key.Split('#')[0];
                best[key] = Math.Max(best.GetValueOrDefault(key), Cfg.EI(e, "stars"));
            }
            _stats.Text = plays > 0 ? I18n.F("%d songs played · %d plays · %d stars earned", best.Count, plays, best.Values.Sum()) : "";
            SetHint();
            _primary.CallDeferred("grab_focus");
        }
    }

    // ==================================================================== results
    public partial class ResultView : Control
    {
        public event Action Retry, ChooseSong, GoMenu;
        public event Action<int, int> Review;
        readonly Label title, song, rank, breakdown, progress, advice;
        readonly Label[] stats = new Label[3], captions = new Label[3];
        readonly Button retry, review;
        readonly Control heat;
        readonly ProgressBar xp;
        RunSummary summary;
        int selected;

        public ResultView()
        {
            SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            Visible = false; MouseFilter = MouseFilterEnum.Stop;
            AddChild(new ColorRect { Color = new Color("#030912df") }.With(c => c.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect)));
            var center = new CenterContainer(); center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect); AddChild(center);
            var card = new PanelContainer { CustomMinimumSize = new Vector2(670, 0) };
            card.AddThemeStyleboxOverride("panel", UiSkin.Box(new Color("#0c1729"), new Color("#284559"), 20, 1, new Vector4(30, 24, 30, 24)));
            center.AddChild(card);
            var col = UiSkin.Col(12); card.AddChild(col);
            title = UiSkin.Lbl("", 29, UiSkin.Text);
            title.AddThemeFontOverride("font", UiSkin.TitleFont);
            rank = UiSkin.Lbl("", 26, UiSkin.Gold);
            col.AddChild(UiSkin.Row(title, UiSkin.Spacer(), rank));
            song = UiSkin.Lbl("", 16, UiSkin.Cyan); song.ClipText = true;
            col.AddChild(song);
            var row = UiSkin.Row();
            for (int i = 0; i < 3; i++)
            {
                stats[i] = UiSkin.Lbl("", 35, UiSkin.Text);
                captions[i] = UiSkin.Lbl("", 14, UiSkin.Cyan);
                var cell = UiSkin.Col(0, stats[i], captions[i]); cell.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                row.AddChild(cell);
            }
            col.AddChild(row);
            breakdown = UiSkin.Lbl("", 15, UiSkin.Text); col.AddChild(breakdown);
            progress = UiSkin.Lbl("", 15, UiSkin.Gold); col.AddChild(progress);
            xp = new ProgressBar { ShowPercentage = false, CustomMinimumSize = new Vector2(0, 8) }; col.AddChild(xp);
            advice = UiSkin.Lbl("", 17, UiSkin.Text); col.AddChild(advice);
            heat = new Control { CustomMinimumSize = new Vector2(0, 40), MouseDefaultCursorShape = CursorShape.PointingHand };
            heat.Draw += DrawHeat;
            heat.GuiInput += e =>
            {
                if (e is InputEventMouseButton m && m.Pressed && m.ButtonIndex == MouseButton.Left && summary.Meas.Count > 0)
                    SelectBar(Math.Clamp((int)(m.Position.X / heat.Size.X * summary.Meas.Count), 0, summary.Meas.Count - 1));
            };
            col.AddChild(heat);
            Button ActionButton(string name, Action act)
            {
                var b = UiSkin.Btn(I18n.T(name), act);
                b.FocusMode = FocusModeEnum.All; b.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                b.CustomMinimumSize = new Vector2(0, 44);
                return b;
            }
            review = ActionButton("Review", () => Review?.Invoke(Math.Max(1, selected), Math.Min(summary.Meas.Count, selected + 2)));
            review.AddThemeStyleboxOverride("normal", UiSkin.Box(UiSkin.Accent));
            review.AddThemeColorOverride("font_color", UiSkin.Bg);
            review.AddThemeColorOverride("font_focus_color", UiSkin.Bg);
            review.AddThemeColorOverride("font_hover_color", UiSkin.Bg);
            review.AddThemeStyleboxOverride("hover", UiSkin.Box(UiSkin.Cyan));
            review.AddThemeStyleboxOverride("focus", UiSkin.Box(Colors.Transparent, Colors.White, 10, 3));
            col.AddChild(review);
            retry = ActionButton("↻ Retry", () => Retry?.Invoke());
            col.AddChild(UiSkin.Row(retry, ActionButton("Songs", () => ChooseSong?.Invoke()), ActionButton("Menu", () => GoMenu?.Invoke())));
        }

        public void ShowSummary(RunSummary d)
        {
            summary = d; Show();
            title.Text = I18n.T(d.Practice ? "Practice complete" : "SONG COMPLETE!");
            song.Text = $"{d.Title}  ·  {d.Artist}  ·  {d.Track}";
            rank.Text = d.Practice ? "" : UiSkin.Stars(d.Stars);
            string[] names = d.Learning ? new[] { "Completed", "First try", "Skipped" } : new[] { "ACCURACY", "SCORE", "MAX COMBO" };
            string[] values = d.Learning ? new[] { $"{d.Completed}/{d.Total}", $"{d.FirstTry}", $"{d.Total - d.Completed}" } :
                new[] { $"{d.Acc:0} %", $"{d.Score:N0}", $"{d.MaxCombo}" };
            for (int i = 0; i < 3; i++) { captions[i].Text = I18n.T(names[i]); stats[i].Text = values[i]; }
            var c = d.Counts;
            breakdown.Visible = !d.Learning;
            breakdown.Text = I18n.F("%d perfect · %d good · %d ok · %d missed", c["perfect"], c["good"], c["ok"], c["wrong"] + c["miss"]);
            progress.Text = (d.Record ? I18n.T("NEW RECORD!") + "   " : "") +
                I18n.F(d.LevelUp > 0 ? "LEVEL UP: %d!  +%d XP" : "Level %d · +%d XP", d.Lvl, d.Score);
            xp.MaxValue = Math.Max(1, d.LvlHi - d.LvlLo); xp.Value = d.XpAfter - d.LvlLo;
            int worst = d.Meas.FindIndex(m => m.pct >= 0);
            for (int i = 0; i < d.Meas.Count; i++)
                if (d.Meas[i].pct >= 0 && d.Meas[i].pct < d.Meas[worst].pct) worst = i;
            SelectBar(worst >= 0 && d.Meas[worst].pct < 80 ? worst : -1);
            (review.Visible ? review : retry).GrabFocus();
        }

        void SelectBar(int i)
        {
            selected = i; review.Visible = i >= 0;
            advice.Text = i < 0 ? I18n.T("No weak bars: great job!") : I18n.F("Review bar %d", i + 1);
            review.Text = I18n.F("Practice bars %d–%d", Math.Max(1, i), Math.Min(summary.Meas.Count, i + 2));
            heat.QueueRedraw();
        }

        void DrawHeat()
        {
            if (summary == null || summary.Meas.Count == 0) return;
            float w = heat.Size.X / summary.Meas.Count;
            for (int i = 0; i < summary.Meas.Count; i++)
            {
                int p = summary.Meas[i].pct;
                float h = p < 0 ? 4 : 9 + p * 0.25f;
                Color ink = p < 0 ? UiSkin.Border : p < 70 ? UiSkin.Red : p < 90 ? UiSkin.Gold : UiSkin.Accent;
                heat.DrawRect(new Rect2(i*w, 36-h, Math.Max(1, w-2), h), ink);
                if (i == selected) heat.DrawRect(new Rect2(i*w, 0, Math.Max(1, w-1), 40), Colors.White, false, 2);
            }
        }
    }

    // ==================================================================== in-game song search
    public partial class SearchDialog : ModalWindow
    {
        public LibraryView Lib;
        public SearchDialog(Main a) : base(a, I18n.T("Search songs"), new Vector2(910, 0))
        {
            Lib = new LibraryView(Main.Modes, true) { CustomMinimumSize = new Vector2(850, 495) };
            Lib.SetAnchorsAndOffsetsPreset(LayoutPreset.TopLeft);
            Lib.ExtraPaths = () => app.Songs.Library.Select(e => e.Path);
            Lib.BackPressed += Close;
            Lib.OpenConverter += () => { Close(); app.Dialogs.Conv.Open(); };
            Lib.ManageLibrary += () => app.Dialogs.Manager.Open();
            Lib.PlaySong += (p, m, t) => { Close(); app.PlayFromLibrary(p, m, t); };
            Lib.TunerRequested += t => app.Dialogs.Tuner.OpenTuner(t);
            Lib.SongDeleted += app.Songs.OnSongDeleted;
            Lib.EditSong += p => { Close(); if (app.Songs.LoadSongFile(p) == "") app.Editor.OpenCurrent("game"); };
            Lib.NewSong += () => { Close(); app.Songs.AddNew(SongEdit.NewSong(I18n.T("New song"))); app.Editor.OpenCurrent("game"); };
            Body.AddChild(Lib);
            Lib.Visible = false;
        }

        public override void OnOpen() { Lib.Visible = true; Lib.FocusSearch(); }
    }
}
