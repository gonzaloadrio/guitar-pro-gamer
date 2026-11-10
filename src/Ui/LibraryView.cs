using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace GuitarProGamer
{
    /// <summary>“Songs” screen: search box with filters and sorting, song card and play button.</summary>
    public partial class LibraryView : Control
    {
        public event Action<string, int> PlaySong; public event Action BackPressed; public event Action<string> SongDeleted; public event Action OpenConverter, ManageLibrary, NewSong; public event Action<string> EditSong;
        static readonly string[] Sorts = { "Relevance / title A-Z", "Artist A-Z", "Tempo: slow first", "Tempo: fast first", "Most stars", "Most played", "Length: short first",
            "Notes per minute: fewest first", "Notes per minute: most first", "Chords: fewest first", "Chords: most first", "Difficulty: easiest first", "Difficulty: hardest first",
            "Recently added", "Year: newest first", "Tuning", "Length: long first" };
        static readonly string[] Speeds = { "Any speed", "Relaxed: under 150 notes/min", "Medium: 150–220 notes/min", "Fast: 220–280 notes/min", "Very fast: over 280 notes/min" };
        static readonly (double lo, double hi)[] SpeedRange = { (0, 1e9), (0.1, 150), (150, 220), (220, 280), (280, 1e9) };
        static readonly string[] ChordUse = { "Any chord use", "Single notes (under 10 % chords)", "Some chords (10–50 %)", "Mostly chords (over 50 %)" };
        static readonly (int lo, int hi)[] ChordRange = { (0, 101), (0, 10), (10, 50), (50, 101) };
        static readonly string[] Cols = { "Title", "Artist", "Tuning", "Notes/min", "Chords", "Length", "Best", "Difficulty" };
        static readonly string[] Levels = { "Any difficulty", "Very easy", "Easy", "Medium", "Hard", "Very hard" };
        static readonly string[] Sources = { "All", "Examples", "My Guitar Pro files", "Converted" };

        public Func<IEnumerable<string>> ExtraPaths;
        public bool InDialog;
        readonly string[] _modes;
        LineEdit _search; OptionButton _source, _sort, _mode, _tuning, _speed, _chords, _level; CheckBox _audio, _fav, _played, _new; Label _count;
        Tree _list; TextureRect _cover; Label _dTitle, _dArtist, _dInfo, _dBest, _dTracks, _dPlay; TextureRect _dStars;
        readonly List<string> _tuningKeys = new(); string _tuningSel = ""; bool _building; int _statsSeen = -1; double _poll;
        Button _favBtn, _playBtn, _delBtn, _folderBtn, _hideBtn, _editBtn; ConfirmationDialog _confirm; FileDialog _dirDlg;
        List<CatalogEntry> _entries = new(); readonly List<int> _shown = new();
        int _sel = -1; double _debounce;
        readonly Dictionary<string, Texture2D> _tex = new();

        public LibraryView(string[] modes, bool inDialog = false)
        {
            _modes = modes; InDialog = inDialog;
            SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            Build();
        }

        void Build()
        {
            if (!InDialog) AddChild(UiSkin.Aurora(0.3f));
            var margin = new MarginContainer(); margin.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            foreach (var s in new[] { "left", "right", "top", "bottom" }) margin.AddThemeConstantOverride("margin_" + s, InDialog ? 6 : 28);
            AddChild(margin);
            var root = new VBoxContainer(); root.AddThemeConstantOverride("separation", 12);
            margin.AddChild(root);
            // header
            var head = UiSkin.Row();
            head.AddChild(UiSkin.Btn(InDialog ? I18n.T("✕ Close") : I18n.T("← Menu"), () => BackPressed?.Invoke()));
            head.AddChild(UiSkin.Lbl(I18n.T("SONGS"), 26, UiSkin.Accent));
            head.AddChild(UiSkin.Spacer());
            head.AddChild(UiSkin.Btn(I18n.T("+ New song"), () => NewSong?.Invoke()).With(b => b.TooltipText = I18n.T("Write a song from scratch in the editor")));
            head.AddChild(UiSkin.Btn(I18n.T("+ Add folder with songs"), () => _dirDlg.PopupCenteredRatio(0.7f), "folder"));
            head.AddChild(UiSkin.Btn(I18n.T("CONVERT"), () => OpenConverter?.Invoke(), "convert"));
            head.AddChild(UiSkin.Btn(I18n.T("Manage library…"), () => ManageLibrary?.Invoke(), "gear"));
            _count = UiSkin.Lbl("", 14, UiSkin.Dim); _count.HorizontalAlignment = HorizontalAlignment.Right;
            root.AddChild(head);
            // search + filters
            _search = new LineEdit { PlaceholderText = I18n.T("Search by title, artist or album…   (also: npm<100  bpm>120  chords<20  chord:Em  year>2000)"), CustomMinimumSize = new Vector2(0, 42), ClearButtonEnabled = true };
            _search.TextChanged += _ => _debounce = 0.12;
            _search.TextSubmitted += _ => PlaySelected();
            _search.GuiInput += SearchKey;
            root.AddChild(_search);
            var filters = UiSkin.Row();
            OptionButton Drop(string[] items, int w)
            {
                var o = new OptionButton { FocusMode = FocusModeEnum.None, FitToLongestItem = false, ClipText = true, CustomMinimumSize = new Vector2(w, 36), SizeFlagsHorizontal = SizeFlags.ExpandFill };
                foreach (var s in items) o.AddItem(I18n.T(s));
                o.ItemSelected += _ => { SaveFilters(); Apply(); };
                return o;
            }
            _source = Drop(Sources, 120); _tuning = Drop(Array.Empty<string>(), 170); _speed = Drop(Speeds, 150); _chords = Drop(ChordUse, 150); _level = Drop(Levels, 140); _sort = Drop(Sorts, 190);
            _tuning.ItemSelected += i => _tuningSel = _tuningKeys[(int)i];
            _source.TooltipText = I18n.T("Where the song comes from"); _tuning.TooltipText = I18n.T("Tuning the song needs");
            _speed.TooltipText = I18n.T("Notes per minute of the full guitar track (the easier tracks have fewer)"); _chords.TooltipText = I18n.T("Share of chords in the guitar track that uses them most");
            filters.AddChild(_source); filters.AddChild(_tuning); filters.AddChild(_speed); filters.AddChild(_chords); filters.AddChild(_level);
            _level.AddThemeConstantOverride("icon_max_width", 70);
            for (int lv = 1; lv <= 5; lv++) { _level.SetItemIcon(lv, DifficultyStars.Strip(lv)); _level.GetPopup().SetItemIconMaxWidth(lv, 96); }
            _level.TooltipText = I18n.T("Estimated from the speed, how often the chords change, how hard their shapes are, their variety and how far up the neck it goes");
            filters.AddChild(UiSkin.Lbl(I18n.T("Sort"), 13, UiSkin.Dim)); filters.AddChild(_sort);
            root.AddChild(filters);
            var filters2 = UiSkin.Row();
            _audio = FilterCheck("With audio ♪"); _fav = FilterCheck("Favorites"); _played = FilterCheck("Played"); _new = FilterCheck("Not played yet");
            filters2.AddChild(_audio); filters2.AddChild(_fav); filters2.AddChild(_played); filters2.AddChild(_new);
            filters2.AddChild(UiSkin.Spacer());
            filters2.AddChild(_count);
            filters2.AddChild(UiSkin.Btn(I18n.T("Clear filters"), ClearFilters, "close"));
            root.AddChild(filters2);
            // list + card
            var split = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill }; split.AddThemeConstantOverride("separation", 16);
            root.AddChild(split);
            _list = new Tree { Columns = Cols.Length, HideRoot = true, SelectMode = Tree.SelectModeEnum.Row, ColumnTitlesVisible = true, AllowReselect = false,
                SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill, SizeFlagsStretchRatio = 1.9f };
            int[] colW = { 0, 0, 100, 74, 66, 54, 54, 108 };
            for (int c = 0; c < Cols.Length; c++)
            {
                _list.SetColumnTitle(c, I18n.T(Cols[c]));
                _list.SetColumnTitleAlignment(c, c >= 3 ? HorizontalAlignment.Right : HorizontalAlignment.Left);
                _list.SetColumnExpand(c, colW[c] == 0);
                if (colW[c] > 0) _list.SetColumnCustomMinimumWidth(c, colW[c]); else _list.SetColumnExpandRatio(c, c == 0 ? 3 : 2);
                _list.SetColumnClipContent(c, true);
            }
            _list.ItemSelected += () => { if (!_building && _list.GetSelected() is TreeItem it) { _sel = (int)it.GetMetadata(0); ShowDetail(_sel); } };
            _list.ItemActivated += PlaySelected;
            _list.ColumnTitleClicked += (col, btn) => { if (btn == (long)MouseButton.Left) SortByColumn((int)col); };
            split.AddChild(_list);
            var card = new PanelContainer { SizeFlagsVertical = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(410, 0) };
            split.AddChild(card);
            var cc = new VBoxContainer(); cc.AddThemeConstantOverride("separation", 8);
            card.AddChild(cc);
            _cover = new TextureRect { CustomMinimumSize = new Vector2(0, InDialog ? 84 : 120), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered };
            cc.AddChild(_cover);
            _cover.Visible = !InDialog;   // the in-game search window is short: the room goes to the song data
            _dTitle = UiSkin.Lbl("", 21, Colors.White); _dTitle.ClipText = true; _dTitle.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            _dArtist = UiSkin.Lbl("", 17, UiSkin.Accent);
            _dInfo = UiSkin.Lbl("", 13, UiSkin.Dim); _dInfo.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            _dPlay = UiSkin.Lbl("", 13, UiSkin.Text); _dPlay.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            _dTracks = UiSkin.Lbl("", 12, UiSkin.Dim); _dTracks.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            _dBest = UiSkin.Lbl("", 14, UiSkin.Gold); _dBest.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            cc.AddChild(_dTitle); cc.AddChild(_dArtist);
            // everything else scrolls, so a long song card never pushes the play button off the screen
            var tscroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 60), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
            var tcol = UiSkin.Col(6); tcol.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            _dTracks.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            _dStars = new TextureRect { ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspect, CustomMinimumSize = DifficultyStars.SizeFor(64), SizeFlagsHorizontal = SizeFlags.ShrinkBegin };
            foreach (var l in new Control[] { _dInfo, _dStars, _dPlay, _dBest, _dTracks }) tcol.AddChild(l);
            tscroll.AddChild(tcol);
            cc.AddChild(tscroll);
            var r1 = UiSkin.Row();
            _favBtn = UiSkin.Btn("", ToggleFav); _favBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill; _favBtn.ClipText = true;
            _folderBtn = UiSkin.IconBtn("folder", I18n.T("Show in folder"), () => { if (_sel >= 0) OS.ShellOpen(_entries[_sel].Path.GetBaseDir()); });
            _delBtn = UiSkin.IconBtn("trash", I18n.T("Delete"), AskDelete);
            _hideBtn = UiSkin.IconBtn("close", I18n.T("Remove from library"), HideSelected);
            _editBtn = UiSkin.Btn(I18n.T("✎ Edit"), () => { if (_sel >= 0) EditSong?.Invoke(_entries[_sel].Path); });
            _editBtn.TooltipText = I18n.T("Edit the notes or add music to this song");
            r1.AddChild(_favBtn); r1.AddChild(_editBtn); r1.AddChild(_folderBtn); r1.AddChild(_delBtn); r1.AddChild(_hideBtn);
            cc.AddChild(r1);
            _mode = new OptionButton { FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(0, 40) };
            foreach (var m in _modes) _mode.AddItem(I18n.T(m));
            _mode.Select(Math.Clamp(Cfg.GetI("lib_mode", 0), 0, Math.Max(_modes.Length - 1, 0)));
            _mode.ItemSelected += i => Cfg.Set("lib_mode", (int)i);
            cc.AddChild(_mode);
            _playBtn = UiSkin.Btn(I18n.T("▶ PLAY"), PlaySelected);
            _playBtn.CustomMinimumSize = new Vector2(0, 52);
            _playBtn.AddThemeFontSizeOverride("font_size", 20);
            _playBtn.AddThemeStyleboxOverride("normal", UiSkin.Box(UiSkin.Accent.Darkened(0.35f), UiSkin.Accent, 12, 2));
            _playBtn.AddThemeStyleboxOverride("hover", UiSkin.Box(UiSkin.Accent.Darkened(0.15f), UiSkin.Accent, 12, 2));
            cc.AddChild(_playBtn);
            // footer
            _confirm = new ConfirmationDialog { Title = I18n.T("Delete song"), OkButtonText = I18n.T("Delete"), CancelButtonText = I18n.T("Cancel") };
            _confirm.Confirmed += DoDelete;
            AddChild(_confirm);
            _dirDlg = new FileDialog { FileMode = FileDialog.FileModeEnum.OpenDir, Access = FileDialog.AccessEnum.Filesystem, Title = I18n.T("Folder with songs (.gp3 .gp4 .gp5 .gpx .gp .rsong)") };
            _dirDlg.DirSelected += p =>
            {
                var dirs = Cfg.GetStrList("song_dirs");
                if (!dirs.Contains(p)) { dirs.Add(p); Cfg.SetList("song_dirs", dirs); }
                Refresh();
            };
            AddChild(_dirDlg);
            _speed.Select(Math.Clamp(Cfg.GetI("lib_speed", 0), 0, Speeds.Length - 1)); _level.Select(Math.Clamp(Cfg.GetI("lib_level", 0), 0, Levels.Length - 1)); _chords.Select(Math.Clamp(Cfg.GetI("lib_chords", 0), 0, ChordUse.Length - 1));
            _tuningSel = Cfg.GetS("lib_tuning", "");
            _source.Select(Math.Clamp(Cfg.GetI("lib_source", 0), 0, Sources.Length - 1));
            _sort.Select(Math.Clamp(Cfg.GetI("lib_sort", 0), 0, Sorts.Length - 1));
            _audio.SetPressedNoSignal(Cfg.GetB("lib_audio")); _fav.SetPressedNoSignal(Cfg.GetB("lib_fav"));
            _played.SetPressedNoSignal(Cfg.GetB("lib_played")); _new.SetPressedNoSignal(Cfg.GetB("lib_new"));
            VisibilityChanged += () => { if (Visible && IsInsideTree()) { Refresh(); _search.CallDeferred("grab_focus"); } };
        }

        CheckBox FilterCheck(string t)
        {
            var c = new CheckBox { Text = I18n.T(t), FocusMode = FocusModeEnum.None };
            c.Toggled += _ => { SaveFilters(); Apply(); };
            return c;
        }

        void SaveFilters()
        {
            Cfg.Set("lib_source", _source.Selected, false); Cfg.Set("lib_sort", _sort.Selected, false);
            Cfg.Set("lib_speed", _speed.Selected, false); Cfg.Set("lib_level", _level.Selected, false); Cfg.Set("lib_chords", _chords.Selected, false); Cfg.Set("lib_tuning", _tuningSel, false);
            Cfg.Set("lib_audio", _audio.ButtonPressed, false); Cfg.Set("lib_fav", _fav.ButtonPressed, false);
            Cfg.Set("lib_played", _played.ButtonPressed, false); Cfg.Set("lib_new", _new.ButtonPressed, false);
            Cfg.SaveSettings();
        }

        public override void _Process(double dt)
        {
            if (_debounce > 0.0) { _debounce -= dt; if (_debounce <= 0.0) Apply(); }
            if (!IsVisibleInTree()) return;
            // songs are analyzed in the background the first time: show them as their data arrives
            _poll -= dt;
            if (_poll <= 0.0 && _statsSeen != SongCatalog.StatsVersion) { _poll = 1.5; Apply(); }
        }

        void ClearFilters()
        {
            _search.Text = ""; _tuningSel = "";
            foreach (var o in new[] { _source, _speed, _chords, _level }) o.Select(0);
            foreach (var c in new[] { _audio, _fav, _played, _new }) c.SetPressedNoSignal(false);
            SaveFilters(); Apply();
        }

        /// <summary>Clicking a column title sorts by it; clicking again flips the order where there is one.</summary>
        void SortByColumn(int col)
        {
            int cur = _sort.Selected;
            int next = col switch { 0 => 0, 1 => 1, 2 => 15, 3 => cur == 7 ? 8 : 7, 4 => cur == 9 ? 10 : 9, 5 => cur == 6 ? 16 : 6, 7 => cur == 11 ? 12 : 11, _ => 4 };
            _sort.Select(next); SaveFilters(); Apply();
        }

        List<int> GuitarTuning() { var g = Cfg.GetIntList("guitar_tuning"); return g.Count == 6 ? g : new List<int> { 40, 45, 50, 55, 59, 64 }; }

        /// <summary>Tuning choices come from the songs you actually have, most common first.</summary>
        void FillTunings()
        {
            var counts = new Dictionary<string, (int n, List<int> midis)>();
            foreach (var e in _entries)
                if (e.Stats is SongStats st && st.Tuning.Count == 6) { counts.TryGetValue(st.TuningKey, out var v); counts[st.TuningKey] = (v.n + 1, st.Tuning); }
            _tuningKeys.Clear(); _tuning.Clear();
            _tuningKeys.Add(""); _tuning.AddItem(I18n.T("Any tuning"));
            var mine = GuitarTuning();
            _tuningKeys.Add("mine"); _tuning.AddItem(I18n.F("My guitar: %s", Chords.TuningShort(mine)));
            foreach (var kv in counts.OrderByDescending(k => k.Value.n))
            {
                _tuningKeys.Add(kv.Key); _tuning.AddItem($"{Chords.TuningLabel(kv.Value.midis)}  ·  {kv.Value.n}");
            }
            int i = _tuningKeys.IndexOf(_tuningSel);
            if (i < 0) { i = 0; if (!SongCatalog.Analyzing) _tuningSel = ""; }
            _tuning.Select(i);
        }

        /// <summary>Splits “npm&lt;100 chord:Em metallica” into numeric conditions, required chords and plain words.</summary>
        static (List<(string f, char op, double v)> num, List<string> chords, string[] words) ParseQuery(string q)
        {
            var num = new List<(string, char, double)>(); var chords = new List<string>(); var words = new List<string>();
            foreach (var tok in q.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var m = System.Text.RegularExpressions.Regex.Match(tok, @"^(npm|bpm|chords|acordes|year|año|ano|min|fret|traste)([<>=])(\d+(?:[.,]\d+)?)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                if (m.Success)
                {
                    string f = m.Groups[1].Value.ToLowerInvariant() switch { "acordes" => "chords", "año" or "ano" => "year", "traste" => "fret", var x => x };
                    num.Add((f, m.Groups[2].Value[0], double.Parse(m.Groups[3].Value.Replace(',', '.'), System.Globalization.CultureInfo.InvariantCulture)));
                    continue;
                }
                int c = tok.IndexOf(':');
                if (c > 0 && c < tok.Length - 1 && tok.Substring(0, c).ToLowerInvariant() is "chord" or "acorde") { chords.Add(tok.Substring(c + 1)); continue; }
                words.Add(tok);
            }
            return (num, chords, SongCatalog.Fold(string.Join(" ", words)).Split(' ', StringSplitOptions.RemoveEmptyEntries));
        }

        static bool Test(double x, char op, double v) => op == '<' ? x < v : op == '>' ? x > v : Math.Abs(x - v) < 0.5;

        static bool NumOk(CatalogEntry e, (string f, char op, double v) c)
        {
            var st = e.Stats;
            switch (c.f)
            {
                case "bpm": return e.Bpm > 0 && Test(e.Bpm, c.op, c.v);
                case "year": return double.TryParse(e.Year, out var y) && Test(y, c.op, c.v);
                case "min": return e.Duration > 0 && Test(e.Duration / 60.0, c.op, c.v);
                case "npm": return st != null && st.NpmMax > 0 && Test(st.NpmMax, c.op, c.v);
                case "chords": return st != null && st.Tracks.Count > 0 && Test(st.ChordMax, c.op, c.v);
                case "fret": return st != null && st.Tracks.Count > 0 && Test(st.MaxFret, c.op, c.v);
            }
            return true;
        }

        void SearchKey(InputEvent e)
        {
            if (e is InputEventKey k && k.Pressed && k.Keycode == Key.Down)
            {
                if (_shown.Count > 0) _list.GrabFocus();
                AcceptEvent();
            }
        }

        public void FocusSearch() { _search.GrabFocus(); _search.SelectAll(); }

        public void Refresh()
        {
            _entries = SongCatalog.Scan(ExtraPaths?.Invoke());
            Apply();
        }

        List<string> Favs() => Cfg.GetStrList("favs");

        void Apply()
        {
            _statsSeen = SongCatalog.StatsVersion;
            FillTunings();
            var (numQ, chordQ, terms) = ParseQuery(_search.Text.Trim());
            var favs = Favs();
            var mine = string.Join(",", GuitarTuning());
            var speed = SpeedRange[Math.Max(_speed.Selected, 0)]; var chordR = ChordRange[Math.Max(_chords.Selected, 0)];
            var rows = new List<(int i, int score)>();
            for (int i = 0; i < _entries.Count; i++)
            {
                var e = _entries[i];
                switch (_source.Selected)
                {
                    case 1 when e.Source != "example": continue;
                    case 2 when e.Source != "gp": continue;
                    case 3 when e.Source != "converted": continue;
                }
                if (_audio.ButtonPressed && !e.Audio) continue;
                if (_fav.ButtonPressed && !favs.Contains(e.Key)) continue;
                if (_played.ButtonPressed && e.Best.Plays == 0) continue;
                if (_new.ButtonPressed && e.Best.Plays > 0) continue;
                var st = e.Stats;
                if (_tuningSel != "" && (st == null || st.TuningKey != (_tuningSel == "mine" ? mine : _tuningSel))) continue;
                if (_speed.Selected > 0 && (st == null || st.NpmMax < speed.lo || st.NpmMax >= speed.hi)) continue;
                if (_chords.Selected > 0 && (st == null || st.Tracks.Count == 0 || st.ChordMax < chordR.lo || st.ChordMax >= chordR.hi)) continue;
                if (_level.Selected > 0 && (st == null || st.Tracks.Count == 0 || (int)Math.Round(st.Difficulty) != _level.Selected)) continue;
                if (numQ.Any(q => !NumOk(e, q))) continue;
                if (chordQ.Any(q => st == null || !st.Chords.Any(n => string.Equals(n, q, StringComparison.OrdinalIgnoreCase)))) continue;
                int score = 0; bool ok = true;
                string tf = SongCatalog.Fold(e.Title), af = SongCatalog.Fold(e.Artist);
                foreach (var t in terms)
                {
                    if (!e.Fold.Contains(t)) { ok = false; break; }
                    if (tf.StartsWith(t)) score += 0;
                    else if (tf.Contains(" " + t)) score += 1;
                    else if (tf.Contains(t)) score += 2;
                    else if (af.Contains(t)) score += 3;
                    else score += 4;
                }
                if (ok) rows.Add((i, score));
            }
            int key = _sort.Selected;
            // songs still being analyzed go last in the sorts that need their data
            static int ByStat(SongStats a, SongStats b, Func<SongStats, double> f, bool desc)
            {
                if (a == null || b == null) return (a == null ? 1 : 0) - (b == null ? 1 : 0);
                return desc ? f(b).CompareTo(f(a)) : f(a).CompareTo(f(b));
            }
            int Cmp((int i, int score) a, (int i, int score) b)
            {
                var ea = _entries[a.i]; var eb = _entries[b.i];
                int c = 0;
                switch (key)
                {
                    case 1: c = string.CompareOrdinal(SongCatalog.Fold(ea.Artist), SongCatalog.Fold(eb.Artist)); break;
                    case 2: c = ea.Bpm.CompareTo(eb.Bpm); break;
                    case 3: c = eb.Bpm.CompareTo(ea.Bpm); break;
                    case 4: c = eb.Best.Stars.CompareTo(ea.Best.Stars); if (c == 0) c = eb.Best.Acc.CompareTo(ea.Best.Acc); break;
                    case 5: c = eb.Best.Plays.CompareTo(ea.Best.Plays); break;
                    case 6: c = ea.Duration.CompareTo(eb.Duration); break;
                    case 7: c = ByStat(ea.Stats, eb.Stats, s => s.NpmMax, false); break;
                    case 8: c = ByStat(ea.Stats, eb.Stats, s => s.NpmMax, true); break;
                    case 9: c = ByStat(ea.Stats, eb.Stats, s => s.ChordMax, false); break;
                    case 10: c = ByStat(ea.Stats, eb.Stats, s => s.ChordMax, true); break;
                    case 11: c = ByStat(ea.Stats, eb.Stats, s => s.Difficulty, false); break;
                    case 12: c = ByStat(ea.Stats, eb.Stats, s => s.Difficulty, true); break;
                    case 13: c = eb.Mtime.CompareTo(ea.Mtime); break;
                    case 14: c = string.CompareOrdinal(eb.Year, ea.Year); break;
                    case 15: c = string.CompareOrdinal(ea.Stats != null ? Chords.TuningShort(ea.Stats.Tuning) : "~", eb.Stats != null ? Chords.TuningShort(eb.Stats.Tuning) : "~"); break;
                    case 16: c = eb.Duration.CompareTo(ea.Duration); break;
                    default: c = a.score.CompareTo(b.score); break;
                }
                if (c != 0) return c;
                return string.CompareOrdinal(SongCatalog.Fold(ea.Title), SongCatalog.Fold(eb.Title));
            }
            rows.Sort(Cmp);
            string keepKey = _sel >= 0 && _sel < _entries.Count ? _entries[_sel].Key : "";
            _building = true;
            _shown.Clear(); _list.Clear();
            var rootItem = _list.CreateItem();
            TreeItem reselect = null, firstItem = null;
            foreach (var r in rows)
            {
                var e = _entries[r.i]; var st = e.Stats;
                var it = _list.CreateItem(rootItem);
                it.SetMetadata(0, r.i);
                it.SetText(0, $"{(favs.Contains(e.Key) ? "★ " : "")}{e.Title}{(e.Audio ? "  ♪" : "")}");
                it.SetText(1, e.Artist != "" ? e.Artist : "?");
                it.SetCustomColor(1, UiSkin.Dim);
                if (st != null && st.Tracks.Count > 0)
                {
                    it.SetText(2, Chords.TuningShort(st.Tuning));
                    it.SetCustomColor(2, st.TuningKey == mine ? UiSkin.Green : UiSkin.Orange);
                    it.SetText(3, st.NpmMax > 0 ? Math.Round(st.NpmMax).ToString() : "—");
                    it.SetText(4, $"{st.ChordMax} %");
                    int dl = (int)Math.Round(st.Difficulty);
                    it.SetIcon(7, DifficultyStars.Strip(dl)); it.SetIconMaxWidth(7, 98);
                    it.SetTooltipText(7, I18n.T(DifficultyStars.Names[dl - 1]));
                }
                else { it.SetText(2, "…"); it.SetText(3, "…"); it.SetText(4, "…"); }
                it.SetText(5, e.Duration > 0 ? $"{(int)e.Duration / 60}:{(int)e.Duration % 60:D2}" : "");
                it.SetText(6, e.Best.Plays > 0 ? UiSkin.Stars(e.Best.Stars) : "");
                it.SetCustomColor(6, UiSkin.Gold);
                for (int c = 3; c < 7; c++) it.SetTextAlignment(c, HorizontalAlignment.Right);
                it.SetTooltipText(0, $"{e.Path.GetFile()} · {(e.Source == "converted" ? I18n.T("Converted song") : "Guitar Pro")}");
                _shown.Add(r.i);
                firstItem ??= it;
                if (e.Key == keepKey) reselect = it;
            }
            // mark the sorted column
            int sortCol = key switch { 0 => 0, 1 => 1, 15 => 2, 7 or 8 => 3, 9 or 10 => 4, 6 or 16 => 5, 4 => 6, 11 or 12 => 7, _ => -1 };
            bool desc = key is 8 or 10 or 16 or 4 or 12;
            for (int c = 0; c < Cols.Length; c++) _list.SetColumnTitle(c, I18n.T(Cols[c]) + (c == sortCol ? (desc ? " ▼" : " ▲") : ""));
            int pend = SongCatalog.StatsPending;
            _count.Text = I18n.F("%d of %d songs", _shown.Count, _entries.Count) + (pend > 0 ? "  ·  " + I18n.F("analyzing %d songs…", pend) : "");
            var pick = reselect ?? firstItem;
            if (pick == null) { _sel = -1; ShowDetail(-1); }
            else
            {
                pick.Select(0);
                _sel = (int)pick.GetMetadata(0); ShowDetail(_sel);
                _list.CallDeferred(Tree.MethodName.ScrollToItem, pick);
            }
            _building = false;
        }

        void ShowDetail(int idx)
        {
            bool has = idx >= 0;
            _playBtn.Disabled = !has; _favBtn.Disabled = !has; _folderBtn.Disabled = !has; _editBtn.Disabled = !has;
            _delBtn.Visible = has && _entries[idx].Source == "converted";
            _hideBtn.Visible = has && _entries[idx].Source == "gp";
            if (!has)
            {
                _dTitle.Text = I18n.T("Nothing to show"); _dArtist.Text = I18n.T("Try another search or remove a filter.");
                _dInfo.Text = ""; _dTracks.Text = ""; _dBest.Text = ""; _dPlay.Text = ""; _dStars.Texture = null; _cover.Texture = null; _favBtn.Text = I18n.T("☆ Favorite");
                return;
            }
            var e = _entries[idx];
            _dTitle.Text = e.Title; _dArtist.Text = e.Artist;
            var bits = new List<string>();
            if (e.Album != "") bits.Add(e.Album + (e.Year != "" ? $" ({e.Year})" : ""));
            if (e.Bpm > 0) bits.Add(I18n.F("%d bpm", Math.Round(e.Bpm)));
            if (e.Duration > 0) bits.Add($"{(int)e.Duration / 60}:{(int)e.Duration % 60:D2}");
            bits.Add(e.Source == "converted" ? I18n.T("Converted song") : e.Source == "example" ? I18n.T("Example") : "Guitar Pro");
            bits.Add(e.Audio ? I18n.T("with audio ♪") : I18n.T("no audio"));
            _dInfo.Text = string.Join(" · ", bits);
            var st = e.Stats;
            if (st == null || st.Tracks.Count == 0)
            {
                _dPlay.Text = st == null ? I18n.T("Analyzing the song…") : ""; _dStars.Texture = null;
                _dTracks.Text = I18n.F("Tracks (%d): %s", e.Tracks.Count, string.Join(", ", e.Tracks.Select(n => I18n.Data(n))));
            }
            else
            {
                var mine = GuitarTuning();
                var pl = new List<string>();
                if (st.Tuning.Count == 6) pl.Add(I18n.F("Tuning: %s", Chords.TuningLabel(st.Tuning)) + (st.Tuning.SequenceEqual(mine) ? "  ✔" : "  ✖ " + I18n.T("retune needed")));
                int dl = (int)Math.Round(st.Difficulty);
                pl.Add(I18n.F("Difficulty (estimated): %s", I18n.T(DifficultyStars.Names[dl - 1])) + (st.MaxFret > 0 ? "  ·  " + I18n.F("up to fret %d", st.MaxFret) : ""));
                _dStars.Texture = DifficultyStars.Strip(dl);
                if (st.NChords > 0) pl.Add(I18n.F("Chords (%d): %s", st.NChords, string.Join(" ", st.Chords.Take(12))) + (st.NChords > 12 ? " …" : ""));
                _dPlay.Text = string.Join("\n", pl);
                var lines = new List<string>();
                for (int i = 0; i < e.Tracks.Count; i++)
                {
                    string nm = I18n.Data(e.Tracks[i]);
                    if (i < st.Tracks.Count && st.Tracks[i].Notes > 0)
                    {
                        var ts = st.Tracks[i];
                        int tl = (int)Math.Round(ts.Difficulty);
                        string shape = ts.ChordPct < 5 ? "" : " · " + I18n.T(ts.Hard < 0.25 ? "open chords" : ts.Hard < 0.7 ? "power chords" : "barre chords");
                        lines.Add(new string('★', tl) + new string('☆', 5 - tl) + "  " + I18n.F("%s — %d notes/min · %d %% chords", nm, (int)Math.Round(ts.Npm), ts.ChordPct)
                            + (ts.ChordPct >= 5 ? " · " + I18n.F("%d changes/min", (int)Math.Round(ts.ChangesPm)) : "") + shape);
                    }
                    else lines.Add(nm);
                }
                _dTracks.Text = string.Join("\n", lines);
            }
            var b = e.Best;
            _dBest.Text = b.Plays > 0 ? I18n.F("Your best: %s%s  %d %% · %d pts · %d plays", new string('★', b.Stars), new string('☆', 3 - b.Stars), b.Acc, b.Score, b.Plays) : I18n.T("You haven't played it yet.");
            _favBtn.Text = Favs().Contains(e.Key) ? I18n.T("★ Remove from favorites") : I18n.T("☆ Mark as favorite");
            _cover.Texture = Tex(e.CoverPath);
        }

        Texture2D Tex(string path)
        {
            if (path == "" || !Godot.FileAccess.FileExists(path)) return null;
            if (!_tex.TryGetValue(path, out var t))
            {
                var img = Image.LoadFromFile(path);
                _tex[path] = t = img != null ? ImageTexture.CreateFromImage(img) : null;
            }
            return t;
        }

        void ToggleFav()
        {
            if (_sel < 0) return;
            var favs = Favs(); string k = _entries[_sel].Key;
            if (!favs.Remove(k)) favs.Add(k);
            Cfg.SetList("favs", favs);
            Apply();
        }

        void PlaySelected() { if (_sel >= 0) PlaySong?.Invoke(_entries[_sel].Path, _mode.Selected); }

        void HideSelected()
        {
            if (_sel < 0) return;
            var h = Cfg.GetStrList("hidden_songs");
            h.Add(_entries[_sel].Path);
            Cfg.SetList("hidden_songs", h);
            _sel = -1;
            Refresh();
        }

        void AskDelete()
        {
            if (_sel < 0 || _entries[_sel].Source != "converted") return;
            _confirm.DialogText = I18n.F("Delete “%s” and its converted files (notes, audio and cover)?\nThe original .psarc is untouched; you can convert it again.", _entries[_sel].Title);
            _confirm.PopupCentered();
        }

        void DoDelete()
        {
            if (_sel < 0) return;
            string p = _entries[_sel].Path, dir = p.GetBaseDir();
            foreach (var f in DirAccess.GetFilesAt(dir)) DirAccess.RemoveAbsolute(dir.PathJoin(f));
            DirAccess.RemoveAbsolute(dir);
            _sel = -1;
            SongDeleted?.Invoke(p);
            Refresh();
        }
    }
}
