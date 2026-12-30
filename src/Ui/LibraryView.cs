using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace GuitarProGamer
{
    /// <summary>“Songs” screen: search box with filters and sorting, song card and play button.</summary>
    public partial class LibraryView : Control
    {
        public event Action<string, int, int> PlaySong; public event Action BackPressed; public event Action<string> SongDeleted; public event Action OpenConverter, ManageLibrary, NewSong; public event Action<List<int>> TunerRequested; public event Action<string> EditSong;
        static readonly string[] Sorts = { "Relevance / title A-Z", "Artist A-Z", "Tempo: slow first", "Tempo: fast first", "Most stars", "Most played", "Length: short first",
            "Notes per minute: fewest first", "Notes per minute: most first", "Chords: fewest first", "Chords: most first", "Difficulty: easiest first", "Difficulty: hardest first",
            "Recently added", "Year: newest first", "Tuning", "Length: long first" };
        static readonly string[] Speeds = { "Any speed", "Relaxed: under 150 notes/min", "Medium: 150–220 notes/min", "Fast: 220–280 notes/min", "Very fast: over 280 notes/min" };
        static readonly (double lo, double hi)[] SpeedRange = { (0, 1e9), (0.1, 150), (150, 220), (220, 280), (280, 1e9) };
        static readonly string[] ChordUse = { "Any chord use", "Single notes (under 10 % chords)", "Some chords (10–50 %)", "Mostly chords (over 50 %)" };
        static readonly (int lo, int hi)[] ChordRange = { (0, 101), (0, 10), (10, 50), (50, 101) };
        static readonly string[] TabNames = { "All", "Recent", "Favorites", "For my guitar", "Not played yet", "Start here" };
        static readonly string[] ModeNames = { "Listen", "Learn", "Play" };
        Button _filterButton;
        VBoxContainer _filters;
        Label _modeHint, _emptyLabel;
        Control _card, _empty, _diagrams;
        TrackStat _currentTrack;
        string _deletePath;
        AcceptDialog _error;
        HashSet<string> _favorites = new();
        readonly List<Texture2D> _art = new();
        static readonly string[] Levels = { "Any difficulty", "Very easy", "Easy", "Medium", "Hard", "Very hard" };
        static readonly string[] Sources = { "All", "Guitar Pro", "Converted", "Playable", "Not converted" };

        readonly RocksmithCatalog _rocksmith = new();
        Task<List<CatalogEntry>> _scan, _catalog;
        bool _refreshAgain, _importing;
        bool _rescan;
        int _playableCount;
        Control _playCard, _packageCard;
        Label _packageTitle, _packageArtist, _packageInfo, _packageFile, _packageStatus;
        Button _convertPackage;

        public bool InDialog;
        readonly Main _app;
        Button _previewBtn, _listenBtn;
        readonly AudioStreamPlayer _recording = new();
        Task<(AudioStream audio, double start)> _recordingLoad;
        string _recordingPath;
        double _listenDelay;
        internal bool Listening => _recordingPath != null;
        VBoxContainer _middle, _details;
        internal SongPreview Preview { get; private set; }
        LineEdit _search; OptionButton _source, _sort, _tuning, _speed, _chords, _level, _trackBox; CheckBox _audio; Label _count; int _tab, _modeSel; readonly List<Button> _tabBtns = new(); readonly Button[] _modeBtns = new Button[3]; HSlider _spd; Label _spdL, _tuneLbl; OptionButton _cntBox; Button _tuneBtn;
        Tree _list; TextureRect _cover; Label _dTitle, _dArtist, _dInfo, _dBest, _dTracks, _dPlay;
        readonly List<string> _tuningKeys = new(); string _tuningSel = ""; bool _building; int _statsSeen = -1; double _poll;
        readonly List<Button> _skills = new();
        readonly Dictionary<int, int> _chosen = new(), _automatic = new();
        int _skill;
        MenuButton _actions;
        Button _favBtn, _playBtn; ConfirmationDialog _confirm; FileDialog _dirDlg, _filesDlg;
        List<CatalogEntry> _entries = new();
        readonly List<(TreeItem item, int index, CatalogEntry entry)> _shown = new();
        int _sel = -1; double _debounce; bool _fillingTracks;
        readonly Dictionary<string, Texture2D> _tex = new();
        readonly Queue<string> _coverOrder = new();

        public LibraryView(Main app, bool inDialog = false)
        {
            _app = app; InDialog = inDialog;
            SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            Build();
        }

        void Build()
        {
            if (!InDialog) AddChild(Stage.Backdrop(.79f));
            var margin = new MarginContainer(); margin.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            foreach (var s in new[] { "left", "right", "top", "bottom" }) margin.AddThemeConstantOverride("margin_" + s, InDialog ? 4 : 30);
            AddChild(margin);
            var root = new VBoxContainer(); root.AddThemeConstantOverride("separation", 12);
            margin.AddChild(root);
            _count = UiSkin.Lbl("", 14, Stage.Mint);
            if (!InDialog)
            {
                var title = Stage.Heading(I18n.T("Library"), 42);
                var add = new MenuButton { Text = "+ " + I18n.T("Add songs"), Flat = false, FocusMode = FocusModeEnum.All };
                var popup = add.GetPopup();
                popup.AddIconItem(UiSkin.Icon("folder"), I18n.T("Add files…"), 3);
                popup.AddIconItem(UiSkin.Icon("folder"), I18n.T("Add folder"), 0);
                popup.AddIconItem(UiSkin.Icon("convert"), I18n.T("Import .psarc songs"), 1);
                popup.AddIconItem(UiSkin.Icon("save"), I18n.T("+ New song"), 2);
                popup.AboutToPopup += () =>
                {
                    popup.SetItemDisabled(popup.GetItemIndex(0), _importing);
                    popup.SetItemDisabled(popup.GetItemIndex(3), _importing);
                };
                popup.IdPressed += id =>
                {
                    if (id == 0) { StopPreview(); _dirDlg.PopupCenteredRatio(0.7f); }
                    else if (id == 3) { StopPreview(); _filesDlg.PopupCenteredRatio(0.7f); }
                    else if (id == 1) OpenConverter?.Invoke();
                    else NewSong?.Invoke();
                };
                Stage.ActionStyle(add, 20);
                root.AddChild(UiSkin.Row(Stage.Mark(46), title, UiSkin.Spacer(), UiSkin.Btn(I18n.T("← Menu"), () => BackPressed?.Invoke()), add,
                    UiSkin.Btn(I18n.T("Manage"), () => ManageLibrary?.Invoke(), "gear")));
            }
            var split = UiSkin.Row();
            split.SizeFlagsVertical = SizeFlags.ExpandFill;
            split.AddThemeConstantOverride("separation", InDialog ? 12 : 22);
            root.AddChild(split);
            var browser = UiSkin.Col(InDialog ? 6 : 12);
            browser.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            split.AddChild(browser);
            _search = new LineEdit { PlaceholderText = I18n.T("Title, artist or album"), CustomMinimumSize = new Vector2(0, 46),
                SizeFlagsHorizontal = SizeFlags.ExpandFill, ClearButtonEnabled = true, TooltipText = I18n.T("Search by title, artist or album…   (also: npm<100  bpm>120  chords<20  chord:Em  year>2000)") };
            _search.RightIcon = UiSkin.Icon("search");
            _search.TextChanged += _ => _debounce = 0.12;
            _search.TextSubmitted += _ => { _debounce = 0; Apply(); PlaySelected(); };
            _search.GuiInput += SearchKey;
            _filterButton = UiSkin.Btn(I18n.T("Filters"), () => _filters.Visible = !_filters.Visible, "sliders", true);
            browser.AddChild(UiSkin.Row(_search, _filterButton));
            _filters = UiSkin.Col(6);
            _filters.Visible = false;
            OptionButton Drop(string[] items, int w)
            {
                var o = new OptionButton { FocusMode = FocusModeEnum.All, FitToLongestItem = false, ClipText = true, CustomMinimumSize = new Vector2(w, 36), SizeFlagsHorizontal = SizeFlags.ExpandFill };
                foreach (var s in items) o.AddItem(I18n.T(s));
                o.ItemSelected += i =>
                {
                    if (o == _tuning) _tuningSel = _tuningKeys[(int)i];
                    SaveFilters(); Apply();
                };
                return o;
            }
            _source = Drop(InDialog ? Sources[..3] : Sources, 100); _tuning = Drop(Array.Empty<string>(), 115); _speed = Drop(Speeds, 100);
            _chords = Drop(ChordUse, 100); _level = Drop(Levels, 110); _sort = Drop(Sorts, 150);
            _source.TooltipText = I18n.T("Where the song comes from");
            _tuning.TooltipText = I18n.T("Tuning the song needs");
            _audio = FilterCheck("With audio ♪");
            _filters.AddChild(UiSkin.Row(_tuning, _level, _source));
            _filters.AddChild(UiSkin.Row(_speed, _chords, _audio));
            _filters.AddChild(UiSkin.Row(UiSkin.Btn(I18n.T("Clear filters"), ClearFilters, "close")));
            // quick tabs: the usual ways of looking for something to play
            var tabsRow = UiSkin.Row(); tabsRow.AddThemeConstantOverride("separation", 6);
            var tg = new ButtonGroup();
            for (int i = 0; i < TabNames.Length; i++)
            {
                int k = i;
                var tb = new Button { ToggleMode = true, ButtonGroup = tg, FocusMode = FocusModeEnum.All, Text = I18n.T(TabNames[i]), CustomMinimumSize = new Vector2(0, 38) };
                tb.AddThemeConstantOverride("h_separation", 6);
                tb.Pressed += () => { _tab = k; SaveFilters(); Apply(); };
                tb.AddThemeStyleboxOverride("normal", UiSkin.Box(Stage.Surface, null, 3, 0, new Vector4(10,6,10,6)));
                tb.AddThemeFontSizeOverride("font_size", 14);
                _tabBtns.Add(tb);
                if (i < 3 || i == 5) tabsRow.AddChild(tb);
                else _filters.GetChild<HBoxContainer>(2).AddChild(tb);
            }
            _tabBtns[2].TooltipText = I18n.T("Songs you marked with a star");
            _tabBtns[3].TooltipText = I18n.T("Tuning the song needs");
            tabsRow.MoveChild(_tabBtns[5], 1);
            _tabBtns[5].TooltipText = I18n.T("Single notes up to fret 5, at most 100 notes/min");
            tabsRow.AddChild(UiSkin.Spacer());
            if (!InDialog) tabsRow.AddChild(_sort);
            _sort.SizeFlagsHorizontal = SizeFlags.Fill;
            _sort.CustomMinimumSize = new Vector2(246, 36);
            browser.AddChild(tabsRow);
            browser.AddChild(_filters);
            if (InDialog) browser.AddChild(UiSkin.Row(_count, _sort)); else browser.AddChild(_count);
            _count.SizeFlagsHorizontal = SizeFlags.ExpandFill; _count.ClipText = true;
            _list = new Tree { Columns = 1, HideRoot = true, SelectMode = Tree.SelectModeEnum.Row, AllowReselect = true,
                SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
            _list.AddThemeConstantOverride("v_separation", 1);
            _list.AddThemeStyleboxOverride("panel", UiSkin.Box(new Color("#0a111cbd"), null, 3, 0, Vector4.Zero));
            _list.AddThemeConstantOverride("item_margin", 0);
            _list.AddThemeStyleboxOverride("focus", UiSkin.Box(new Color(0,0,0,0), Stage.Mint, 3, 1, Vector4.Zero));
            var active = UiSkin.Box(new Color("#332426"), Stage.Flame, 3, 1);
            active.BorderWidthLeft = 5;
            _list.AddThemeStyleboxOverride("selected", active);
            _list.AddThemeStyleboxOverride("selected_focus", active);
            _list.AddThemeStyleboxOverride("hovered", UiSkin.Box(Stage.Field, null, 3));
            _list.SetColumnClipContent(0, true);
            _list.ItemSelected += () =>
            {
                if (_building || _list.GetSelected() is not TreeItem it) return;
                _sel = (int)it.GetMetadata(0);
                ShowDetail(_sel);
                // A filter refresh also selects a row, but shouldn't start music.
                if (Preview == null && !Listening && _entries[_sel].Audio) Listen();
            };
            _list.ItemActivated += PlaySelected;
            browser.AddChild(_list);
            _emptyLabel = Stage.Heading("", 31);
            var clear = UiSkin.Btn(I18n.T("Clear filters"), ClearFilters, "close");
            clear.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
            Stage.ActionStyle(clear, 21);
            _emptyLabel.HorizontalAlignment = HorizontalAlignment.Center;
            var empty = UiSkin.Col(18, Stage.Mark(72), _emptyLabel, clear);
            empty.Alignment = BoxContainer.AlignmentMode.Center;
            empty.SizeFlagsVertical = SizeFlags.ExpandFill;
            _empty = empty; browser.AddChild(empty);
            var card = new PanelContainer { SizeFlagsVertical = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(InDialog ? 400 : 450, 0) };
            card.AddThemeStyleboxOverride("panel", Stage.Panel(InDialog ? new Vector4(14,12,14,12) : new Vector4(22,20,22,20)));
            _card = card; split.AddChild(card);
            var cc = UiSkin.Col(InDialog ? 5 : 7);
            _playCard = cc;
            card.AddChild(cc);
            if (!InDialog) BuildPackageCard(card);
            _cover = new TextureRect { CustomMinimumSize = Vector2.One * (InDialog ? 64 : 94), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered };
            _dTitle = Stage.Heading("", InDialog ? 21 : 24);
            _dTitle.Uppercase = false;
            _dTitle.AutowrapMode = TextServer.AutowrapMode.WordSmart; _dTitle.MaxLinesVisible = 2;
            _dTitle.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            _dArtist = UiSkin.Lbl("", 15, Stage.Mint); _dArtist.ClipText = true;
            var titleCol = UiSkin.Col(0, _dTitle, _dArtist); titleCol.SizeFlagsHorizontal = SizeFlags.ExpandFill; titleCol.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            _favBtn = UiSkin.Btn("☆", ToggleFav);
            _favBtn.AddThemeFontSizeOverride("font_size", 22);
            _favBtn.AddThemeColorOverride("font_color", Stage.Gold);
            _favBtn.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            _actions = new MenuButton { Text = "•••", TooltipText = I18n.T("Song options"), Flat = false, SizeFlagsVertical = SizeFlags.ShrinkCenter };
            var actions = _actions.GetPopup();
            actions.AddItem(I18n.T("✎ Edit"), 0);
            actions.AddIconItem(UiSkin.Icon("folder"), I18n.T("Show in folder"), 1);
            actions.AddItem(I18n.T("Remove from library"), 2);
            actions.AddIconItem(UiSkin.Icon("trash"), I18n.T("Move to Trash"), 3);
            // Analysis and pending search filters may rebuild the list while
            // this menu is open. Keep the identity of the song that opened it.
            string menuPath = "";
            actions.AboutToPopup += () => menuPath = _sel >= 0 ? _entries[_sel].Path : "";
            actions.IdPressed += id =>
            {
                if (InDialog || menuPath == "") return;
                if (id == 1) { ShowInFolder(menuPath); return; }
                if (_sel < 0 || _entries[_sel].Path != menuPath) return;
                switch (id)
                {
                    case 0: EditSong?.Invoke(_entries[_sel].Path); break;
                    case 2: HideSelected(); break;
                    case 3: StopPreview(); AskDelete(); break;
                }
            };
            _actions.Visible = !InDialog;
            cc.AddChild(UiSkin.Row(_cover, titleCol, UiSkin.Col(4, _favBtn, _actions)));
            _dInfo = UiSkin.Lbl("", 14, Stage.Muted.Lightened(.32f)); _dInfo.ClipText = true;
            _dInfo.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            _previewBtn = UiSkin.Btn(I18n.T("Preview"), TogglePreview, "play");
            _previewBtn.FocusMode = FocusModeEnum.All;
            _previewBtn.AddThemeColorOverride("font_color", Stage.Mint);
            _listenBtn = UiSkin.IconBtn("play", I18n.T("Listen to recording"), () =>
            {
                if (Listening) StopListening();
                else Listen();
            }, w: 38, h: 36);
            _listenBtn.FocusMode = FocusModeEnum.All;
            _recording.Finished += StopListening;
            AddChild(_recording);
            cc.AddChild(UiSkin.Row(_dInfo, _listenBtn, _previewBtn));
            _middle = UiSkin.Col(0);
            _middle.SizeFlagsVertical = SizeFlags.ExpandFill;
            cc.AddChild(_middle);
            _details = UiSkin.Col(InDialog ? 5 : 7);
            _details.SizeFlagsVertical = SizeFlags.ExpandFill;
            _middle.AddChild(_details);
            if (!InDialog)
            {
                _details.AddChild(new HSeparator());
                _details.AddChild(Stage.Heading(I18n.T("My level"), 18, Stage.Mint));
            }
            var skills = UiSkin.Row();
            skills.AddThemeConstantOverride("separation", 4);
            var skillGroup = new ButtonGroup();
            foreach (string name in new[] { "Beginner player", "Intermediate", "Advanced" })
            {
                int index = _skills.Count;
                var b = UiSkin.Btn(I18n.T(name), () =>
                {
                    _skill = index;
                    Cfg.Set("lib_skill", index);
                    Apply();
                }, toggle: true);
                b.ButtonGroup = skillGroup;
                b.CustomMinimumSize = new Vector2(0, 36);
                b.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                b.AddThemeFontSizeOverride("font_size", 14);
                b.AddThemeConstantOverride("h_separation", 4);
                _skills.Add(b);
                skills.AddChild(b);
            }
            _details.AddChild(skills);
            _trackBox = new OptionButton { FocusMode = FocusModeEnum.All, CustomMinimumSize = new Vector2(0, 40), ClipText = true, FitToLongestItem = false, TooltipText = I18n.T("Which version of the song to play: instrument and difficulty") };
            _trackBox.ItemSelected += i =>
            {
                if (_sel < 0 || _fillingTracks) return;
                Cfg.Set(ManualKey(_entries[_sel]), (int)i-1);
                Apply();
            };
            _details.AddChild(_trackBox);
            var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 42), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
            _dPlay = UiSkin.Lbl("", 16, Stage.Paper);
            _dTracks = UiSkin.Lbl("", 14, Stage.Muted.Lightened(.4f));
            _dBest = UiSkin.Lbl("", 14, Stage.Gold);
            foreach (var l in new[] { _dPlay, _dTracks, _dBest }) l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            _diagrams = new Control { CustomMinimumSize = new Vector2(0, 115), MouseFilter = MouseFilterEnum.Ignore };
            _diagrams.Draw += DrawChords;
            var info = UiSkin.Col(InDialog ? 2 : 5, _dPlay, _dTracks, _diagrams, _dBest);
            info.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            scroll.AddChild(info);
            _details.AddChild(scroll);

            cc.AddChild(new HSeparator());
            // how to play it, right here: mode, speed and count-in, so TOCAR starts straight away
            var seg = UiSkin.Row(); seg.AddThemeConstantOverride("separation", 4);
            var mg = new ButtonGroup();
            foreach (int i in new[] { 1, 2, 0 })
            {
                var mb = new Button { ToggleMode = true, ButtonGroup = mg, FocusMode = FocusModeEnum.All, Text = I18n.T(ModeNames[i]), TooltipText = I18n.T(Main.Modes[i]), SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 38) };
                mb.Pressed += () => { _modeSel = i; UpdateMode(); Cfg.Set("lib_play_style", i); };
                _modeBtns[i] = mb; seg.AddChild(mb);
            }
            _modeSel = Math.Clamp(Cfg.GetI("lib_play_style", 1), 0, ModeNames.Length - 1); _modeBtns[_modeSel].SetPressedNoSignal(true);
            cc.AddChild(seg);
            _modeHint = UiSkin.Lbl("", 14, Stage.Mint);
            cc.AddChild(_modeHint);
            _spd = UiSkin.Slider(30, 120, Cfg.GetD("speed", 100), 5, 120); _spd.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            _spdL = UiSkin.Lbl($"{(int)_spd.Value} %", 13, Stage.Paper); _spdL.CustomMinimumSize = new Vector2(44, 0);
            _spd.ValueChanged += v => { _spdL.Text = $"{(int)v} %"; Cfg.Set("speed", v); };
            _cntBox = new OptionButton { FocusMode = FocusModeEnum.All, CustomMinimumSize = new Vector2(150, 36), TooltipText = I18n.T("Count-in") };
            foreach (var t in new[] { "No count-in", "One bar", "Two bars" }) _cntBox.AddItem(I18n.T(t));
            _cntBox.Visible = _modeSel != 1;
            _cntBox.Select(Math.Clamp(Cfg.GetI("countin", 1), 0, 2));
            _cntBox.ItemSelected += i => Cfg.Set("countin", (int)i);
            cc.AddChild(UiSkin.Row(UiSkin.Lbl(I18n.T("Speed"), 13, Stage.Muted), _spd, _spdL, _cntBox));
            _tuneLbl = UiSkin.Lbl("", 13, Stage.Paper); _tuneLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill; _tuneLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            _tuneBtn = UiSkin.Btn(I18n.T("Tuner"), () => { if (_sel >= 0) TunerRequested?.Invoke(SelectedTuning(_entries[_sel])); }, "tuner");
            cc.AddChild(UiSkin.Row(_tuneLbl, _tuneBtn));
            _playBtn = UiSkin.Btn("", PlaySelected, "play");
            _playBtn.CustomMinimumSize = new Vector2(0, InDialog ? 46 : 54);
            Stage.ActionStyle(_playBtn, 24);
            cc.AddChild(_playBtn);
            _spd.ValueChanged += _ => UpdateMode();
            UpdateMode();
            foreach (var b in FindChildren("*", "Button", true, false).OfType<Button>()) b.FocusMode = FocusModeEnum.All;
            _error = new AcceptDialog();
            AddChild(_error);
            // footer
            _confirm = new ConfirmationDialog { Title = I18n.T("Delete song"), OkButtonText = I18n.T("Move to Trash"), CancelButtonText = I18n.T("Cancel") };
            _confirm.Confirmed += DoDelete;
            AddChild(_confirm);
            _dirDlg = new FileDialog { FileMode = FileDialog.FileModeEnum.OpenDir, Access = FileDialog.AccessEnum.Filesystem, Title = I18n.T("Add the songs of a folder") };
            _dirDlg.DirSelected += p => ImportSongs(() => SongFolder.Files(p).ToList());
            AddChild(_dirDlg);
            _filesDlg = new FileDialog { FileMode = FileDialog.FileModeEnum.OpenFiles, Access = FileDialog.AccessEnum.Filesystem, Title = I18n.T("Add songs"),
                Filters = new[] { "*.gp3,*.gp4,*.gp5,*.gpx,*.gp,*.rsong ; " + I18n.T("Guitar Pro and converted songs") } };
            _filesDlg.FilesSelected += paths => ImportSongs(() => paths);
            AddChild(_filesDlg);
            _speed.Select(Math.Clamp(Cfg.GetI("lib_speed", 0), 0, Speeds.Length - 1)); _level.Select(Math.Clamp(Cfg.GetI("lib_level", 0), 0, Levels.Length - 1)); _chords.Select(Math.Clamp(Cfg.GetI("lib_chords", 0), 0, ChordUse.Length - 1));
            _tuningSel = Cfg.GetS("lib_tuning", "");
            int source = Cfg.GetI("lib_source", 0);
            _source.Select(source >= 0 && source < _source.ItemCount ? source : 0);
            _sort.Select(Math.Clamp(Cfg.GetI("lib_sort", 11), 0, Sorts.Length - 1));
            if (OS.GetEnvironment("GPG_TEST") == "1" && OS.GetCmdlineUserArgs().Contains("--filters"))
            {
                _filters.Visible = true;
                _filterButton.SetPressedNoSignal(true);
            }
            _audio.SetPressedNoSignal(Cfg.GetB("lib_audio"));
            _tab = Math.Clamp(Cfg.GetI("lib_tab", 0), 0, TabNames.Length - 1); _tabBtns[_tab].SetPressedNoSignal(true);
            VisibilityChanged += () =>
            {
                if (!IsVisibleInTree()) StopPreview();
                else { Refresh(); _search.CallDeferred("grab_focus"); }
            };
        }

        void BuildPackageCard(PanelContainer card)
        {
            _packageTitle = Stage.Heading("", 32);
            _packageTitle.Uppercase = false;
            _packageArtist = UiSkin.Lbl("", 19, Stage.Mint);
            _packageInfo = UiSkin.Lbl("", 15, Stage.Muted);
            _packageStatus = UiSkin.Lbl("", 16, Stage.Paper);
            _packageFile = UiSkin.Lbl("", 14, Stage.Muted);
            foreach (var l in new[] { _packageTitle, _packageArtist, _packageInfo, _packageStatus, _packageFile })
            {
                l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                l.MaxLinesVisible = 3;
                l.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            }
            _convertPackage = UiSkin.Btn(I18n.T("Convert"), () =>
            {
                if (_sel < 0 || _entries[_sel].Source != "psarc") return;
                string path = _entries[_sel].Path;
                OpenConverter?.Invoke();
                _app.Dialogs.Conv.AddFiles(new[] { path });
            }, "convert");
            Stage.ActionStyle(_convertPackage, 21);
            var folder = UiSkin.Btn(I18n.T("Show in folder"), () =>
            {
                if (_sel >= 0 && _entries[_sel].Unconverted) ShowInFolder(_entries[_sel].Path);
            }, "folder");
            var gap = new Control { SizeFlagsVertical = SizeFlags.ExpandFill };
            _packageCard = UiSkin.Col(12, Stage.Heading("Rocksmith", 18, Stage.Mint),
                _packageTitle, _packageArtist, _packageInfo, new HSeparator(),
                Stage.Heading(I18n.T("Not converted"), 23, Stage.Gold), _packageStatus,
                gap, _packageFile, folder, _convertPackage);
            _packageCard.Hide();
            card.AddChild(_packageCard);
        }

        CheckBox FilterCheck(string t)
        {
            var c = new CheckBox { Text = I18n.T(t), FocusMode = FocusModeEnum.All };
            c.Toggled += _ => { SaveFilters(); Apply(); };
            return c;
        }

        void SaveFilters()
        {
            Cfg.Set("lib_source", _source.Selected, false); Cfg.Set("lib_sort", _sort.Selected, false);
            Cfg.Set("lib_speed", _speed.Selected, false); Cfg.Set("lib_level", _level.Selected, false); Cfg.Set("lib_chords", _chords.Selected, false); Cfg.Set("lib_tuning", _tuningSel, false);
            Cfg.Set("lib_audio", _audio.ButtonPressed, false); Cfg.Set("lib_tab", _tab, false);
            Cfg.SaveSettings();
        }

        public override void _Process(double dt)
        {
            // Defer rebuilding the tree while the converter covers it.
            if (!IsVisibleInTree() || _app.Dialogs.Conv.Visible) return;
            if (Listening) UpdateListening(dt);
            if (_catalog != null)
            {
                if (_catalog.IsCompleted) FinishRefresh();
                return;
            }
            if (_debounce > 0.0) { _debounce -= dt; if (_debounce <= 0.0) Apply(); }
            if (_scan is { IsCompleted: true } scan)
            {
                _scan = null;
                if (scan.IsFaulted) GD.PushWarning(scan.Exception.GetBaseException().Message);
                if (_rescan) StartPackageScan();
                else
                {
                    string keep = _sel >= 0 ? _entries[_sel].Path : "";
                    _entries.RemoveRange(_playableCount, _entries.Count - _playableCount);
                    if (scan.IsCompletedSuccessfully) _entries.AddRange(scan.Result);
                    _sel = _entries.FindIndex(e => e.Path == keep);
                    Apply();
                }
            }
            // songs are analyzed in the background the first time: show them as their data arrives
            _poll -= dt;
            if (_poll <= 0.0 && _statsSeen != SongCatalog.StatsVersion) { _poll = 1.5; Apply(); }
        }

        void ClearFilters()
        {
            _search.Text = ""; _tuningSel = "";
            foreach (var o in new[] { _source, _speed, _chords, _level }) o.Select(0);
            _audio.SetPressedNoSignal(false); _tab = 0; foreach (var b in _tabBtns) b.SetPressedNoSignal(false); _tabBtns[0].SetPressedNoSignal(true);
            SaveFilters(); Apply();
        }

        void UpdateMode()
        {
            _cntBox.Visible = _modeSel != 1;
            _modeHint.Text = I18n.T(_modeSel switch { 0 => "Follow the music without scoring.", 1 => "The song waits for each note.", _ => "Play in time to earn points." });
            _playBtn.Text = I18n.F(_modeSel switch { 0 => "Listen at %d %%", 1 => "Learn at %d %%", _ => "Play at %d %%" }, (int)_spd.Value).ToUpperInvariant();
        }

        List<int> GuitarTuning() { var g = Cfg.GetIntList("guitar_tuning"); return g.Count == 6 ? g : new List<int> { 40, 45, 50, 55, 59, 64 }; }

        /// <summary>Tuning choices come from the songs you actually have, most common first.</summary>
        void FillTunings()
        {
            var counts = new Dictionary<string, (int n, List<int> midis)>();
            foreach (var e in _entries)
            {
                if (e.Stats is not SongStats st) continue;
                var seen = new HashSet<string>();
                foreach (var t in st.Tracks)
                {
                    if (t.Notes == 0 || t.Tuning.Count != 6) continue;
                    string key = string.Join(",", t.Tuning);
                    if (!seen.Add(key)) continue;
                    counts.TryGetValue(key, out var v);
                    counts[key] = (v.n+1, t.Tuning);
                }
            }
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
            return (num, chords, LibraryTracks.SearchText(string.Join(" ", words)).Split(' ', StringSplitOptions.RemoveEmptyEntries));
        }

        static bool Test(double x, char op, double v) => op == '<' ? x < v : op == '>' ? x > v : Math.Abs(x - v) < 0.5;

        static bool NumOk(CatalogEntry e, TrackStat st, (string f, char op, double v) c)
        {
            switch (c.f)
            {
                case "bpm": return e.Bpm > 0 && Test(e.Bpm, c.op, c.v);
                case "year": return double.TryParse(e.Year, out var y) && Test(y, c.op, c.v);
                case "min": return e.Duration > 0 && Test(e.Duration / 60.0, c.op, c.v);
                case "npm": return st != null && st.Npm > 0 && Test(st.Npm, c.op, c.v);
                case "chords": return st != null && Test(st.ChordPct, c.op, c.v);
                case "fret": return st != null && Test(st.MaxFret, c.op, c.v);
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

        async void ImportSongs(Func<IEnumerable<string>> files)
        {
            if (_importing) return;
            _importing = true;
            _count.Text = I18n.T("Copying songs…");
            string dir = SongFolder.Dir();
            string error = "";
            try
            {
                int failed = await Task.Run(() => SongFolder.ImportMany(files(), dir));
                if (failed > 0) error = I18n.F("%d songs could not be copied.", failed);
            }
            catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException) { error = ex.Message; }
            finally { _importing = false; }
            if (!IsInstanceValid(this) || !IsInsideTree()) return;
            if (error != "") { _error.DialogText = error; _error.PopupCentered(); }
            if (IsVisibleInTree()) Refresh();
        }

        public void FocusSearch() { _search.GrabFocus(); _search.SelectAll(); }

        void StartPackageScan()
        {
            // Coalesce refreshes while the worker is reading manifest metadata.
            _rescan = _scan != null;
            if (_rescan || InDialog) return;
            var folders = new[] { SongFolder.Dir(), RocksmithCatalog.SteamDlc() }
                .Where(d => d.Length > 0).Distinct().ToArray();
            if (folders.Length == 0) return;
            string output = SongFolder.Dir();
            _scan = Task.Run(() => _rocksmith.Scan(folders, output));
        }

        public void Refresh()
        {
            if (_catalog != null && !_catalog.IsCompleted) { _refreshAgain = true; return; }
            _refreshAgain = false;
            _catalog = SongCatalog.ScanAsync();
            if (_catalog.IsCompleted && !_app.Dialogs.Conv.Visible) FinishRefresh();
            else _count.Text = I18n.T("Loading songs…");
        }

        void FinishRefresh()
        {
            var scan = _catalog;
            _catalog = null;
            if (scan.IsFaulted) GD.PushWarning(scan.Exception.GetBaseException().Message);
            if (_refreshAgain) { Refresh(); return; }
            if (!scan.IsCompletedSuccessfully) { Apply(); return; }
            SongCatalog.StartAnalysis(scan.Result);
            string keep = _sel >= 0 ? _entries[_sel].Path : "";
            // SongCatalog retains its list for background analysis. Only append packages to our own copy.
            var packages = _entries.Skip(_playableCount);
            _entries = scan.Result.ToList();
            _statsSeen = -1;
            _playableCount = _entries.Count;
            StartPackageScan();
            if (_scan != null) _entries.AddRange(packages);
            _skill = Math.Clamp(Cfg.GetI("lib_skill"), 0, 2);
            for (int i = 0; i < _skills.Count; i++) _skills[i].SetPressedNoSignal(i == _skill);
            _sel = _entries.FindIndex(e => e.Path == keep);
            _modeSel = Math.Clamp(Cfg.GetI("lib_play_style", 1), 0, ModeNames.Length - 1);
            for (int k = 0; k < _modeBtns.Length; k++) _modeBtns[k].SetPressedNoSignal(k == _modeSel);
            _spd.SetValueNoSignal(Cfg.GetD("speed", 100));
            _spdL.Text = $"{(int)_spd.Value} %";
            UpdateMode();
            _cntBox.Select(Math.Clamp(Cfg.GetI("countin", 1), 0, 2));
            Apply();
        }

        List<string> Favs() => Cfg.GetStrList("favs");

        Func<TrackStat, bool> _matches;
        void Apply()
        {
            if (_statsSeen != SongCatalog.StatsVersion)
            {
                _statsSeen = SongCatalog.StatsVersion;
                FillTunings();
            }
            // filters that are doing something are outlined, so it is clear why the list is short
            void Mark(OptionButton o, bool on) { if (on) o.AddThemeStyleboxOverride("normal", UiSkin.Box(Stage.Field, Stage.Mint, 10, 2)); else o.RemoveThemeStyleboxOverride("normal"); }
            Mark(_source, _source.Selected > 0); Mark(_tuning, _tuningSel != ""); Mark(_speed, _speed.Selected > 0); Mark(_chords, _chords.Selected > 0); Mark(_level, _level.Selected > 0);
            string query = _search.Text.Trim();
            bool packageFile = query.EndsWith(".psarc", StringComparison.OrdinalIgnoreCase);
            var (numQ, chordQ, terms) = ParseQuery(packageFile ? "" : query);
            var favs = Favs().ToHashSet();
            var mine = string.Join(",", GuitarTuning()); var recent = Cfg.GetStrList("recent_songs");
            var speed = SpeedRange[Math.Max(_speed.Selected, 0)]; var chordR = ChordRange[Math.Max(_chords.Selected, 0)];
            var rows = new List<(int i, int score)>(_entries.Count);
            var trackQueries = numQ.Where(q => q.f is "npm" or "chords" or "fret").ToList();
            numQ.RemoveAll(q => q.f is "npm" or "chords" or "fret");
            string tuning = _tuningSel == "mine" ? mine : _tuningSel;
            int level = _level.Selected;
            int source = _source.Selected;
            bool audioOnly = _audio.ButtonPressed;
            bool starter = _tab == 5, mineOnly = _tab == 3, bySpeed = _speed.Selected > 0, byChords = _chords.Selected > 0;
            bool constrained = starter || mineOnly || tuning != "" || bySpeed || byChords || level > 0 || trackQueries.Count > 0 || chordQ.Count > 0;
            _matches = t =>
            {
                if (t == null) return !constrained;
                if (t.Notes == 0 || (starter && !LibraryTracks.Starter(t))) return false;
                if (mineOnly || tuning != "")
                {
                    string key = string.Join(",", t.Tuning);
                    if ((mineOnly && key != mine) || (tuning != "" && key != tuning)) return false;
                }
                if (bySpeed && (t.Npm < speed.lo || t.Npm >= speed.hi)) return false;
                if (byChords && (t.ChordPct < chordR.lo || t.ChordPct >= chordR.hi)) return false;
                if (level > 0 && LibraryTracks.Level(t) != level) return false;
                foreach (var q in trackQueries) if (!NumOk(null, t, q)) return false;
                foreach (string chord in chordQ) if (!t.ChordNames.Contains(chord)) return false;
                return true;
            };
            _automatic.Clear(); _chosen.Clear();
            // Snapshot the selected stats for sorting. Background analysis can finish mid-sort.
            var selected = new TrackStat[_entries.Count];
            for (int i = 0; i < _entries.Count; i++)
            {
                var e = _entries[i];
                if (packageFile && (!e.Unconverted || !e.Path.GetFile().Equals(query.GetFile(), StringComparison.OrdinalIgnoreCase))) continue;
                switch (source)
                {
                    case 1 when e.Source != "gp": continue;
                    case 2 when e.Source != "converted": continue;
                    case 3 when e.Unconverted: continue;
                    case 4 when !e.Unconverted: continue;
                }
                if (audioOnly && !e.Audio) continue;
                if (_tab == 1 && !recent.Contains(e.Key)) continue;
                if (_tab == 2 && !favs.Contains(e.Key)) continue;
                if (_tab == 4 && e.Best.Plays > 0) continue;
                if (numQ.Count > 0 && numQ.Any(q => !NumOk(e, null, q))) continue;
                bool matchesText = true;
                foreach (var term in terms)
                    if (!e.Fold.Contains(term)) { matchesText = false; break; }
                if (!matchesText) continue;
                if (e.Unconverted)
                {
                    if (constrained || _tab != 0) continue;
                }
                else
                {
                    var st = e.Stats;
                    int auto = LibraryTracks.Choose(e.Tracks, st, _skill, _matches);
                    if (auto < 0) continue;
                    _automatic[i] = auto;
                    int manual = Cfg.GetI(ManualKey(e), -1);
                    int pickTrack = manual >= 0 && manual < e.Tracks.Count && _matches(st?.Tracks.ElementAtOrDefault(manual)) ? manual : auto;
                    _chosen[i] = pickTrack;
                    selected[i] = st?.Tracks.ElementAtOrDefault(pickTrack);
                }
                if (terms.Length == 0) { rows.Add((i, 0)); continue; }
                int score = 0;
                string tf = LibraryTracks.SearchText(e.Title), af = LibraryTracks.SearchText(e.Artist);
                foreach (var t in terms)
                {
                    if (tf.StartsWith(t)) score += 0;
                    else if (tf.Contains(" " + t)) score += 1;
                    else if (tf.Contains(t)) score += 2;
                    else if (af.Contains(t)) score += 3;
                    else score += 4;
                }
                rows.Add((i, score));
            }
            int key = _sort.Selected;
            // songs still being analyzed go last in the sorts that need their data
            static int ByStat(TrackStat a, TrackStat b, Func<TrackStat, double> f, bool desc)
            {
                if (a == null || b == null) return (a == null ? 1 : 0) - (b == null ? 1 : 0);
                return desc ? f(b).CompareTo(f(a)) : f(a).CompareTo(f(b));
            }
            int Cmp((int i, int score) a, (int i, int score) b)
            {
                var ea = _entries[a.i]; var eb = _entries[b.i];
                int c = 0;
                if (_tab == 1) { c = recent.IndexOf(ea.Key).CompareTo(recent.IndexOf(eb.Key)); if (c != 0) return c; }      // recent: the last one played first
                switch (key)
                {
                    case 1: c = string.CompareOrdinal(ea.SortArtist, eb.SortArtist); break;
                    case 2: c = ea.Bpm.CompareTo(eb.Bpm); break;
                    case 3: c = eb.Bpm.CompareTo(ea.Bpm); break;
                    case 4: c = eb.Best.Stars.CompareTo(ea.Best.Stars); if (c == 0) c = eb.Best.Acc.CompareTo(ea.Best.Acc); break;
                    case 5: c = eb.Best.Plays.CompareTo(ea.Best.Plays); break;
                    case 6: c = ea.Duration.CompareTo(eb.Duration); break;
                    case 7: c = ByStat(selected[a.i], selected[b.i], s => s.Npm, false); break;
                    case 8: c = ByStat(selected[a.i], selected[b.i], s => s.Npm, true); break;
                    case 9: c = ByStat(selected[a.i], selected[b.i], s => s.ChordPct, false); break;
                    case 10: c = ByStat(selected[a.i], selected[b.i], s => s.ChordPct, true); break;
                    case 11: c = ByStat(selected[a.i], selected[b.i], s => s.Difficulty, false); break;
                    case 12: c = ByStat(selected[a.i], selected[b.i], s => s.Difficulty, true); break;
                    case 13: c = eb.Mtime.CompareTo(ea.Mtime); break;
                    case 14: c = string.CompareOrdinal(eb.Year, ea.Year); break;
                    case 15: c = string.CompareOrdinal(selected[a.i] != null ? Chords.TuningShort(selected[a.i].Tuning) : "~", selected[b.i] != null ? Chords.TuningShort(selected[b.i].Tuning) : "~"); break;
                    case 16: c = eb.Duration.CompareTo(ea.Duration); break;
                    default: c = a.score.CompareTo(b.score); break;
                }
                if (c == 0 && key == 11 && selected[a.i] != null && selected[b.i] != null)
                {
                    c = selected[a.i].MaxFret.CompareTo(selected[b.i].MaxFret);
                    if (c == 0) c = selected[a.i].Npm.CompareTo(selected[b.i].Npm);
                }
                if (c != 0) return c;
                return string.CompareOrdinal(ea.SortTitle, eb.SortTitle);
            }
            rows.Sort(Cmp);
            string keepKey = _sel >= 0 && _sel < _entries.Count ? _entries[_sel].Path : "";
            _building = true;
            // Sorting or updating stats usually keeps the same number of rows.
            // Keep the native items and only rebind cells whose song changed.
            if (rows.Count < _shown.Count) { _shown.Clear(); _list.Clear(); }
            var rootItem = _list.GetRoot() ?? _list.CreateItem();
            var draw = Callable.From<TreeItem, Rect2>(DrawSong);
            TreeItem reselect = null;
            for (int pos = 0; pos < rows.Count; pos++)
            {
                int index = rows[pos].i;
                var e = _entries[index];
                if (pos == _shown.Count)
                {
                    var item = _list.CreateItem(rootItem);
                    item.CustomMinimumHeight = InDialog ? 64 : 92;
                    item.SetCellMode(0, TreeItem.TreeCellMode.Custom);
                    item.SetCustomDrawCallback(0, draw);
                    _shown.Add((item, -1, null));
                }
                var row = _shown[pos];
                if (row.index != index) row.item.SetMetadata(0, index);
                if (row.entry != e) row.item.SetTooltipText(0, $"{e.Title} · {e.Artist}\n{e.Path.GetFile()}");
                _shown[pos] = (row.item, index, e);
                if (e.Path == keepKey) reselect = row.item;
            }
            _list.QueueRedraw();
            _favorites = favs;
            int active = new[] { _source, _speed, _level, _chords, _tuning }.Count(o => o.Selected > 0) +
                (_audio.ButtonPressed ? 1 : 0) + (_tab is 3 or 4 ? 1 : 0);
            _filterButton.Text = I18n.T("Filters") + (active > 0 ? $" · {active}" : "");
            int pend = SongCatalog.StatsPending;
            _count.Text = I18n.F("%d of %d songs", _shown.Count, _entries.Count);
            if (_scan != null) _count.Text += "   ·   " + I18n.T("Checking Rocksmith…");
            else if (_entries.Count > _playableCount && _shown.Count > 0)
            {
                int raw = _shown.Count(row => row.entry.Unconverted);
                _count.Text += "   ·   " + I18n.F("%d playable · %d not converted", _shown.Count - raw, raw);
            }
            if (pend > 0) _count.Text += "   ·   " + I18n.F("analyzing %d songs…", pend);
            if (starter && pend == 0 && !InDialog && _entries.Count == _playableCount)
                _count.Text += "   ·   " + _tabBtns[5].TooltipText;
            if (_importing) _count.Text += "   ·   " + I18n.T("Copying songs…");
            _count.TooltipText = _count.Text;
            var pick = reselect ?? _shown.FirstOrDefault().item;
            if (pick == null)
            {
                _emptyLabel.Text = _scan != null ? I18n.T("Checking Rocksmith…") :
                    pend > 0 && constrained ? I18n.F("analyzing %d songs…", pend) : I18n.T("No matching songs");
                _sel = -1;
                ShowDetail(-1);
            }
            else
            {
                pick.Select(0);
                _sel = (int)pick.GetMetadata(0); ShowDetail(_sel);
                // A second filter change may free every TreeItem before deferred calls run.
                if (!_scrollQueued)
                {
                    _scrollQueued = true;
                    Callable.From(ScrollToSelection).CallDeferred();
                }
            }
            _building = false;
        }

        bool _scrollQueued;
        void ScrollToSelection()
        {
            _scrollQueued = false;
            if (_list.GetSelected() is TreeItem selected) _list.ScrollToItem(selected);
        }

        // A small, reusable collection of record sleeves for songs without artwork.
        Texture2D Sleeve(int index)
        {
            if (_art.Count == 0)
            {
                var sheet = GD.Load<Texture2D>("res://art/sleeves.png");
                var size = sheet.GetSize() / 2;
                for (int i = 0; i < 4; i++)
                    _art.Add(new AtlasTexture { Atlas = sheet,
                        Region = new Rect2(new Vector2(i % 2, i / 2) * size, size).Grow(-2), FilterClip = true });
            }
            return _art[index % _art.Count];
        }

        void DrawSong(TreeItem item, Rect2 rect)
        {
            int idx = (int)item.GetMetadata(0);
            var e = _entries[idx];
            var rid = _list.GetCustomDrawingCanvasItem();
            float side = InDialog ? 50 : 72;
            var center = rect.GetCenter();
            var pos = new Vector2(rect.Position.X + 14, center.Y - side/2);
            (Tex(e.CoverPath) ?? Sleeve(idx)).DrawRect(rid, new Rect2(pos, Vector2.One * side), false);
            float x = pos.X + side + 15;
            float w = rect.End.X - x - 12;
            bool wide = w > 385;
            string name = (_favorites.Contains(e.Key) ? "★  " : "") + e.Title;
            var detail = e.Artist;
            if (e.Bpm > 0) detail += $"   ·   {e.Bpm:0} BPM";
            if (e.Audio) detail += "   ♪";
            var track = e.Unconverted ? null : e.Stats?.Tracks.ElementAtOrDefault(_chosen[idx]);
            string level = e.Unconverted ? I18n.T("Not converted") : track == null ? "…" : I18n.T(Levels[LibraryTracks.Level(track)]);
            if (_tab == 5 && track != null)
                level = track.MaxFret == 0 ? I18n.T("Open string") : I18n.F("up to fret %d", track.MaxFret);
            if (wide && track != null && track.ChordPct == 0)
                detail += "   ·   " + (_tab == 5 ? I18n.F("%d notes/min", (int)Math.Round(track.Npm)) : I18n.T("Single notes"));
            if (!wide) detail = level + "   ·   " + detail;
            var font = Stage.Body;
            float labelWidth = wide ? Math.Max(90, Mathf.Ceil(font.GetStringSize(level, fontSize: 14).X) + 6) : 0;
            Stage.Display.DrawString(rid, new Vector2(x, center.Y - 2), name, HorizontalAlignment.Left, w - labelWidth - 8, InDialog ? 22 : 27, Stage.Paper);
            font.DrawString(rid, new Vector2(x, center.Y + 19), detail.Trim(' ', '·'), HorizontalAlignment.Left, w - labelWidth - 8, 14, Stage.Muted);
            if (wide)
            {
                font.DrawString(rid, new Vector2(x+w-labelWidth, center.Y + 2), level, HorizontalAlignment.Right, labelWidth, 14, e.Unconverted ? Stage.Gold : Stage.Mint);
                if (track != null)
                    for (int i = 0; i < 5; i++)
                        RenderingServer.CanvasItemAddRect(rid, new Rect2(x+w-70+i*14, center.Y-20, 11, 5),
                            i < LibraryTracks.Level(track) ? Stage.Mint : Stage.Rule);
                if (e.Best.Stars > 0) font.DrawString(rid, new Vector2(x+w-100, center.Y+22), UiSkin.Stars(e.Best.Stars), HorizontalAlignment.Right, 100, 13, Stage.Gold);
            }
        }

        void Listen()
        {
            if (_sel < 0 || !IsVisibleInTree()) return;
            var entry = _entries[_sel];
            if (!entry.Audio || entry.Unconverted) return;
            StopPreview();
            _recordingPath = entry.Path;
            _listenDelay = .12; // Skip intermediate rows during rapid navigation.
            _listenBtn.Icon = UiSkin.Icon("stop");
            _listenBtn.TooltipText = I18n.T("Stop");
        }

        void UpdateListening(double dt)
        {
            if (_recording.Stream != null || (_listenDelay -= dt) > 0) return;
            if (_recordingLoad == null)
            {
                string path = _recordingPath;
                _recordingLoad = Task.Run(() =>
                {
                    var (audio, start) = SongIO.RecordingInfo(path);
                    return (audio == "" ? null : AudioControl.LoadStream(audio), start);
                });
            }
            if (!_recordingLoad.IsCompleted) return;
            if (!_recordingLoad.IsCompletedSuccessfully || _recordingLoad.Result.audio == null)
            {
                StopListening();
                _listenBtn.Disabled = true;
                _listenBtn.TooltipText = I18n.T("Recording unavailable");
                return;
            }
            var (stream, start) = _recordingLoad.Result;
            _recording.Stream = stream;
            _recordingLoad = null;
            _recording.VolumeDb = Mathf.LinearToDb((float)Cfg.GetD("backing_vol", .8));
            _recording.Play(start < stream.GetLength() ? (float)start : 0f);
        }

        void StopListening()
        {
            if (!Listening) return;
            // Only the current task is polled. A late load cannot restart a previous song.
            _recordingPath = null;
            _recordingLoad = null;
            _recording.Stop();
            _recording.Stream = null;
            _listenBtn.Icon = UiSkin.Icon("play");
            _listenBtn.TooltipText = I18n.T("Listen to recording");
        }

        internal void TogglePreview()
        {
            if (Preview != null) { StopPreview(); return; }
            if (_sel < 0 || _entries[_sel].Unconverted || !IsVisibleInTree()) return;
            StopListening();
            _listenBtn.Hide();
            _details.Hide();
            _previewBtn.Text = I18n.T("Close");
            _previewBtn.Icon = UiSkin.Icon("close");
            Preview = new SongPreview(_app, _entries[_sel].Path, TrackIndex);
            _middle.AddChild(Preview);
        }

        internal void StopPreview()
        {
            StopListening();
            if (Preview == null) return;
            Preview.Stop();
            Preview.QueueFree();
            Preview = null;
            _details.Show();
            _listenBtn.Visible = _sel >= 0 && _entries[_sel].Audio;
            _previewBtn.Text = I18n.T("Preview");
            _previewBtn.Icon = UiSkin.Icon("play");
        }

        void ShowDetail(int idx)
        {
            bool has = idx >= 0;
            if (Listening && (!has || _entries[idx].Path != _recordingPath || !_entries[idx].Audio)) StopListening();
            if (Preview != null && (!has || !Preview.Matches(_entries[idx].Path, TrackIndex))) StopPreview();
            _list.Visible = _card.Visible = has;
            _empty.Visible = !has;
            _playBtn.Disabled = !has;
            if (!has) return;
            var e = _entries[idx];
            _playCard.Visible = !e.Unconverted;
            if (_packageCard != null) _packageCard.Visible = e.Unconverted;
            if (e.Unconverted)
            {
                _packageTitle.Text = _packageTitle.TooltipText = e.Title;
                _packageArtist.Text = e.Artist;
                _packageInfo.Text = string.Join("  ·  ", new[] { e.Album, e.Year }.Where(x => x != ""));
                _packageFile.Text = e.Path.GetFile();
                _packageFile.TooltipText = e.Path;
                _packageStatus.Text = I18n.T("Convert this package to play or preview the song.");
                return;
            }
            _listenBtn.Visible = e.Audio && Preview == null;
            _listenBtn.Disabled = false;
            if (!Listening) _listenBtn.TooltipText = I18n.T("Listen to recording");
            _dTitle.Text = _dTitle.TooltipText = e.Title;
            _dArtist.Text = e.Artist;
            var bits = new List<string>();
            if (e.Bpm > 0) bits.Add($"{e.Bpm:0} BPM");
            if (e.Duration > 0) bits.Add($"{(int)e.Duration / 60}:{(int)e.Duration % 60:D2}");
            bits.Add(I18n.T(e.Audio ? "Backing track" : "Guide notes"));
            if (e.Album != "") bits.Add(e.Album);
            if (e.Year != "") bits.Add(e.Year);
            _dInfo.Text = string.Join("  ·  ", bits.Take(3));
            _dInfo.TooltipText = string.Join("  ·  ", bits);
            var st = e.Stats;
            bool favorite = _favorites.Contains(e.Key);
            _favBtn.Text = favorite ? "★" : "☆";
            _favBtn.TooltipText = I18n.T(favorite ? "★ Remove from favorites" : "☆ Mark as favorite");
            // First entry returns to the recommended track for the selected level.
            _fillingTracks = true;
            _trackBox.Clear();
            int recommended = _automatic[idx];
            _trackBox.AddItem(I18n.F("Auto · %s", I18n.Data(e.Tracks[recommended])));
            for (int i = 0; i < e.Tracks.Count; i++)
            {
                string txt = I18n.Data(e.Tracks[i]);
                if (st != null && i < st.Tracks.Count && st.Tracks[i].Notes > 0)
                {
                    int tl = Math.Clamp((int)Math.Round(st.Tracks[i].Difficulty), 1, 5);
                    txt += "   ·   " + I18n.T(Levels[tl]);
                }
                _trackBox.AddItem(txt);
                _trackBox.SetItemDisabled(i+1, !_matches(st?.Tracks.ElementAtOrDefault(i)));
            }
            bool manual = Cfg.GetI(ManualKey(e), -1) == _chosen[idx];
            _trackBox.Select(manual ? _chosen[idx]+1 : 0);
            _trackBox.TooltipText = _trackBox.Text + "\n" + I18n.T("Which version of the song to play: instrument and difficulty");
            _trackBox.Visible = e.Tracks.Count > 1;
            _fillingTracks = false;
            _cover.Texture = Tex(e.CoverPath) ?? Sleeve(idx);
            ShowTrack(e);
        }

        string ManualKey(CatalogEntry e) => $"lib_track_{_skill}_{e.Key}";
        int TrackIndex => _chosen.GetValueOrDefault(_sel);
        List<int> SelectedTuning(CatalogEntry e) => e.Stats?.Tracks.ElementAtOrDefault(TrackIndex)?.Tuning ?? new List<int>();

        void ShowTrack(CatalogEntry e)
        {
            var st = e.Stats;
            var t = st?.Tracks.ElementAtOrDefault(TrackIndex);
            _currentTrack = t;
            _diagrams.Visible = !InDialog && t != null && (t.Shapes.Count > 0 || t.FretMask != 0);
            _diagrams.QueueRedraw();
            var tuning = SelectedTuning(e);
            _tuneLbl.Visible = _tuneBtn.Visible = tuning.Count == 6;
            if (_tuneLbl.Visible)
            {
                _tuneLbl.Text = I18n.F("Required tuning · %s", Chords.TuningShort(tuning));
                _tuneLbl.TooltipText = Chords.TuningLabel(tuning);
                _tuneLbl.AddThemeColorOverride("font_color", tuning.SequenceEqual(GuitarTuning()) ? Stage.Paper : UiSkin.Orange);
            }
            _dPlay.Text = t == null ? I18n.T("Analyzing the song…") :
                I18n.T(Levels[Math.Clamp((int)Math.Round(t.Difficulty), 1, 5)]) +
                (t.MaxFret > 0 ? "   ·   " + I18n.F("up to fret %d", t.MaxFret) : "");
            _dTracks.Text = t == null ? "" : t.ChordPct == 0
                ? I18n.F("Single notes · %d notes/min", (int)Math.Round(t.Npm))
                : I18n.F("%d notes/min · %d %% chords", (int)Math.Round(t.Npm), t.ChordPct);
            if (t != null && t.ChordPct > 0 && st.NChords > 0 && e.Tracks.Count == 1 && (InDialog || st.NChords > t.Shapes.Count))
                _dTracks.Text += "\n" + I18n.F("Chords (%d): %s", st.NChords, string.Join("  ", st.Chords.Take(10)));
            var b = Cfg.ProgEntry($"{e.Key}#{TrackIndex}");
            _dBest.Text = b == null || Cfg.EI(b, "plays") == 0 ? "" : Cfg.EI(b, "best_score") == 0 ?
                I18n.F("%d practice sessions", Cfg.EI(b,"plays")) :
                UiSkin.Stars(Cfg.EI(b, "stars")) + $"  {Cfg.EI(b, "best_acc")} %   ·   " + I18n.F("%d pts", Cfg.EI(b, "best_score"));
            _dBest.Visible = _dBest.Text != "";
        }

        void DrawChords()
        {
            if (_currentTrack == null) return;
            if (_currentTrack.Shapes.Count == 0)
            {
                _diagrams.DrawString(Stage.Body, new(0, 20), I18n.T("Frets you will use"), HorizontalAlignment.Left, -1, 15, Stage.Mint);
                int count = 0;
                for (int fret=0; fret<=24; fret++)
                {
                    if ((_currentTrack.FretMask & (1 << fret)) == 0) continue;
                    var pos = new Vector2(14 + (count%13)*27, 44 + (count/13)*29);
                    _diagrams.DrawCircle(pos, 12, Stage.Field);
                    _diagrams.DrawString(Stage.Body, pos+new Vector2(-13,5), fret.ToString(), HorizontalAlignment.Center, 26, 13, Stage.Paper);
                    count++;
                }
                if ((_currentTrack.FretMask & 1) != 0)
                    _diagrams.DrawString(Stage.Body, new(0, count>13 ? 108 : 80), I18n.T("0 means an open string. Do not press a fret."), HorizontalAlignment.Left, -1, 14, Stage.Muted.Lightened(.4f));
                return;
            }
            float w = (_diagrams.Size.X - 16) / 3;
            for (int i = 0; i < _currentTrack.Shapes.Count; i++)
                ChordCard.Draw(_diagrams, new Rect2(i * (w + 8), 0, w, 114), _currentTrack.Shapes[i], false, 0.72, menu: true);
        }

        public void GuitarMove(GuitarNav.Move move)
        {
            if (Window.GetFocusedWindow() is Godot.Popup || _confirm.Visible || _dirDlg.Visible || _filesDlg.Visible || _error.Visible || !IsVisibleInTree() || _sel < 0) return;
            if (move == GuitarNav.Move.Enter) { if (_debounce <= 0) PlaySelected(); return; }
            var row = _list.GetSelected();
            if (row == null) return;
            var to = move == GuitarNav.Move.Next ? row.GetNextVisible(true) : row.GetPrevVisible(true);
            if (to == null || to == _list.GetRoot()) return;
            _list.GrabFocus();
            to.Select(0);
            _list.ScrollToItem(to);
        }

        Texture2D Tex(string path)
        {
            if (path == "") return null;
            if (!_tex.TryGetValue(path, out var t))
            {
                if (!Godot.FileAccess.FileExists(path)) return null;
                if (_coverOrder.Count >= 128) _tex.Remove(_coverOrder.Dequeue());
                _coverOrder.Enqueue(path);
                using var img = Image.LoadFromFile(path);
                if (img != null && img.GetWidth() > 144)
                    img.Resize(144, Math.Max(1, img.GetHeight()*144/img.GetWidth()), Image.Interpolation.Bilinear);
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

        void PlaySelected() { if (_sel >= 0 && !_entries[_sel].Unconverted) PlaySong?.Invoke(_entries[_sel].Path, _modeSel, TrackIndex); }

        async void ShowInFolder(string path)
        {
            string file = ProjectSettings.GlobalizePath(path);
            if (System.IO.File.Exists(file))
            {
                if (await RevealFile(System.IO.Path.GetFullPath(file)) == Error.Ok) return;
            }
            if (!IsInstanceValid(this) || !IsVisibleInTree()) return;
            _error.DialogText = I18n.T("Could not show this song in the file manager.") + "\n\n" + file;
            _error.PopupCentered();
        }

        // Godot only selects the file natively on Windows and macOS. On Linux
        // ask the desktop file manager to select it using the standard D-Bus API.
        internal Func<string, Task<Error>> RevealFile = RevealLocalFile;

        static async Task<Error> RevealLocalFile(string file)
        {
            if (!OperatingSystem.IsLinux()) return OS.ShellShowInFileManager(file);
            string uri = new Uri(file).AbsoluteUri;
            string[] args = { "--user", "--timeout=2s", "call", "org.freedesktop.FileManager1",
                "/org/freedesktop/FileManager1", "org.freedesktop.FileManager1", "ShowItems", "ass", "1", uri, "" };
            if (await Task.Run(() => OS.Execute("busctl", args)) == 0) return Error.Ok;

            // Desktops without FileManager1 can still open the exact parent.
            string directory = System.IO.Path.GetDirectoryName(file);
            return System.IO.Directory.Exists(directory) ? OS.ShellOpen(new Uri(directory).AbsoluteUri) : Error.FileNotFound;
        }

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
            if (_sel < 0 || _entries[_sel].Unconverted || InDialog) return;
            _deletePath = _entries[_sel].Path;
            _confirm.DialogText = I18n.T("Move only this song file to Trash? Other files in its folder will be kept.") + "\n\n" + _deletePath;
            _confirm.PopupCentered();
        }

        internal static Error TrashSong(string path)
        {
            if (string.IsNullOrEmpty(path) || path.StartsWith("res://") || !SongLoader.Supported.Contains(path.GetExtension().ToLowerInvariant()))
                return Error.InvalidParameter;
            string absolute = ProjectSettings.GlobalizePath(path);
            if (!System.IO.File.Exists(absolute)) return Error.FileNotFound;
            // Folder contents may include other songs, original recordings or backups.
            return OS.MoveToTrash(absolute);
        }

        void DoDelete()
        {
            string path = _deletePath;
            _deletePath = null;
            if (TrashSong(path) != Error.Ok)
            {
                _error.DialogText = I18n.T("Could not move the file to Trash.");
                _error.PopupCentered();
                return;
            }
            _sel = -1;
            SongDeleted?.Invoke(path);
            Refresh();
        }
    }
}
