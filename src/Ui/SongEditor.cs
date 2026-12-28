using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace GuitarProGamer
{
    /// <summary>Song editor: a horizontal tablature where notes are typed, dragged and deleted, plus bars, tempo and the audio of the song.</summary>
    public partial class EditorScreen : Control
    {
        readonly Main app;
        public SSong Song; public STrack Tr;
        public int CurTick, CurString = 1, Grid = SongModel.TPQ / 2;
        public bool Dirty;
        readonly List<List<SEvent>> _undo = new(), _redo = new();
        List<SEvent> _clip;
        TabCanvas _canvas; HScrollBar _scroll; OptionButton _track, _snap; LineEdit _title, _artist; SpinBox _bpm; Label _status, _info;
        Button _playBtn, _undoBtn, _redoBtn; ConfirmationDialog _leave; bool _filling; string _leaveTo = "lib";
        static readonly (string name, int ticks)[] Grids = { ("1/4", 960), ("1/8", 480), ("1/16", 240), ("1/32", 120), ("1/8 triplet", 320), ("1/16 triplet", 160) };

        public EditorScreen(Main a) { app = a; Visible = false; SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect); Build(); }

        void Build()
        {
            AddChild(Stage.Backdrop(.84f));
            var margin = new MarginContainer(); margin.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            foreach (var s in new[] { "left", "right", "top", "bottom" }) margin.AddThemeConstantOverride("margin_" + s, 24);
            AddChild(margin);
            var root = UiSkin.Col(10); margin.AddChild(root);

            // ---------- header: song data and saving
            var head = UiSkin.Row();
            head.AddChild(UiSkin.Btn(I18n.T("← Back"), () => RequestBack()));
            head.AddChild(Stage.Mark(40));
            head.AddChild(Stage.Heading(I18n.T("EDITOR"), 34));
            _title = new LineEdit { PlaceholderText = I18n.T("Title"), CustomMinimumSize = new Vector2(240, 38), SizeFlagsHorizontal = SizeFlags.ExpandFill };
            _artist = new LineEdit { PlaceholderText = I18n.T("Artist"), CustomMinimumSize = new Vector2(180, 38), SizeFlagsHorizontal = SizeFlags.ExpandFill };
            _title.TextChanged += t => { if (!_filling && Song != null) { Song.Title = t; MarkDirty(); } };
            _artist.TextChanged += t => { if (!_filling && Song != null) { Song.Artist = t; MarkDirty(); } };
            _title.TextSubmitted += _ => _canvas.GrabFocus(); _artist.TextSubmitted += _ => _canvas.GrabFocus();
            head.AddChild(_title); head.AddChild(_artist);
            _track = new OptionButton { FocusMode = FocusModeEnum.None, FitToLongestItem = false, ClipText = true, CustomMinimumSize = new Vector2(230, 38) };
            _track.ItemSelected += i => SetTrack((int)i);
            head.AddChild(_track);
            var save = UiSkin.Btn(I18n.T("Save"), () => Save(), "save");
            save.TooltipText = "Ctrl+S";
            Stage.ActionStyle(save, 20);
            head.AddChild(save);
            root.AddChild(head);

            // ---------- tools
            var tools = UiSkin.Row();
            _playBtn = UiSkin.IconBtn("play", I18n.T("Play from the cursor / stop (Space)"), TogglePlay, false, 56, 38);
            Stage.ActionStyle(_playBtn, 19);
            tools.AddChild(_playBtn);
            _undoBtn = UiSkin.Btn(I18n.T("Undo"), Undo); _undoBtn.TooltipText = "Ctrl+Z";
            _redoBtn = UiSkin.Btn(I18n.T("Redo"), Redo); _redoBtn.TooltipText = "Ctrl+Y";
            tools.AddChild(_undoBtn); tools.AddChild(_redoBtn);
            tools.AddChild(UiSkin.Lbl(I18n.T("Grid"), 13, Stage.Muted));
            _snap = new OptionButton { FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(120, 36) };
            foreach (var g in Grids) _snap.AddItem(I18n.T(g.name));
            _snap.Select(1);
            _snap.ItemSelected += i => { Grid = Grids[(int)i].ticks; CurTick = SongEdit.Snap(Tr, CurTick, Grid); };
            tools.AddChild(_snap);
            tools.AddChild(UiSkin.Lbl(I18n.T("Zoom"), 13, Stage.Muted));
            var zoom = UiSkin.Slider(0.03, 0.4, 0.125, 0.005, 130);
            zoom.Value = 0.1;      // (set after the step: a value given before it is rounded to whole numbers)
            zoom.FocusMode = FocusModeEnum.None;
            zoom.ValueChanged += v => _canvas.SetZoom(v);
            tools.AddChild(zoom);
            tools.AddChild(UiSkin.Lbl(I18n.T("Tempo"), 13, Stage.Muted));
            _bpm = new SpinBox { MinValue = 20, MaxValue = 400, Step = 0.01, Value = 120, CustomMinimumSize = new Vector2(104, 0), TooltipText = I18n.T("Beats per minute. Changing it gives the whole song one constant tempo.") };
            _bpm.ValueChanged += v => { if (!_filling && Song != null) { SongEdit.SetBpm(Song, v); MarkDirty(); } };
            tools.AddChild(_bpm);
            tools.AddChild(UiSkin.Btn(I18n.T("+ Bar"), () => { SongEdit.AddMeasure(Song); AfterStructure(); }));
            tools.AddChild(UiSkin.Btn(I18n.T("− Bar"), () =>
            {
                if (SongEdit.RemoveLastMeasure(Song)) AfterStructure(); else Status(I18n.T("The last bar still has notes (in this or another track)."), true);
            }));
            tools.AddChild(UiSkin.Spacer());
            tools.AddChild(UiSkin.Btn(I18n.T("♪ Audio…"), () => app.Dialogs.AudioSync.Open()).With(b => b.TooltipText = I18n.T("Add music to the song and line it up with the bars")));
            root.AddChild(Stage.Group(tools));

            // ---------- tablature
            var panel = new PanelContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
            panel.AddThemeStyleboxOverride("panel", Stage.Panel(new Vector4(8, 8, 8, 8)));
            root.AddChild(panel);
            var pcol = UiSkin.Col(2); panel.AddChild(pcol);
            _canvas = new TabCanvas(this, app) { SizeFlagsVertical = SizeFlags.ExpandFill, FocusMode = FocusModeEnum.All };
            pcol.AddChild(_canvas);
            _scroll = new HScrollBar { CustomMinimumSize = new Vector2(0, 14) };
            _scroll.ValueChanged += v => { if (!_filling) _canvas.ScrollTick = v; };
            pcol.AddChild(_scroll);

            _info = UiSkin.Lbl("", 14, Stage.Paper);
            _status = UiSkin.Lbl("", 13, Stage.Muted); _status.ClipText = true;
            root.AddChild(_info); root.AddChild(_status);
            var help = UiSkin.Lbl(I18n.T("Click: place the cursor · 0–9: write the fret · Del: delete · drag: move a note · Shift+arrows: move it · + −: fret · [ ]: length · X: muted · T: tied · Ctrl+C / Ctrl+V: copy / paste the bar · wheel: scroll · Ctrl+wheel: zoom"), 12, Stage.Muted);
            help.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            root.AddChild(Stage.Group(help));

            _leave = new ConfirmationDialog { Title = I18n.T("Unsaved changes"), DialogText = I18n.T("The song has changes that are not saved."), OkButtonText = I18n.T("Save"), CancelButtonText = I18n.T("Keep editing") };
            _leave.AddButton(I18n.T("Discard"), true, "discard");
            _leave.Confirmed += () => { if (Save()) Leave(); };
            _leave.CustomAction += a => { if (a == "discard") { _leave.Hide(); app.Songs.ReloadCurrent(); Dirty = false; Leave(); } };
            AddChild(_leave);
        }

        // ================================================================ open / close
        /// <summary>Opens the editor on the current song of the game.</summary>
        public void OpenCurrent(string backTo)
        {
            if (app.Song == null) return;
            _leaveTo = backTo;
            Song = app.Song;
            _undo.Clear(); _redo.Clear(); Dirty = false;
            _filling = true;
            _title.Text = Song.Title; _artist.Text = Song.Artist; _bpm.Value = SongEdit.Bpm(Song);
            _track.Clear();
            for (int k = 0; k < Song.Tracks.Count; k++) _track.AddItem(I18n.F("Track %d: %s", k + 1, I18n.Data(Song.Tracks[k].Name)));
            int idx = Math.Clamp(app.Game.TrackBox.Selected, 0, Song.Tracks.Count - 1);
            _track.Select(idx);
            _filling = false;
            var p = app.Player;
            p.Pause(); p.WaitMode = false; p.SetLoop(-1, -1); p.Speed = 1.0; p.GuideOn = true; p.Metronome = Cfg.GetB("metronome", true);
            SetTrack(idx);
            Status(Song.Path.GetExtension().ToLowerInvariant() == "rsong" && !Song.Path.StartsWith("res://")
                ? I18n.T("Saving overwrites the song (a .bak copy of the original is kept).")
                : I18n.T("Guitar Pro files cannot be written: saving creates an editable copy in your converted songs."));
            app.ShowScreen("edit");
            _canvas.CallDeferred(Control.MethodName.GrabFocus);
        }

        void SetTrack(int idx)
        {
            app.Player.Pause();
            Tr = Song.Tracks[idx];
            _undo.Clear(); _redo.Clear();
            CurString = Math.Clamp(CurString, 1, Tr.Tuning.Count);
            CurTick = Tr.Measures[0].Start;
            app.Player.SetTrack(Tr);
            _canvas.ScrollTick = Tr.Measures[0].Start;
            RefreshUi();
        }

        public void RequestBack(string to = null)
        {
            if (to != null) _leaveTo = to;
            app.Player.Pause();
            if (Dirty) _leave.PopupCentered(); else Leave();
        }

        void Leave()
        {
            app.Player.Pause();
            app.Audio.Solo = false;
            int idx = Math.Max(_track.Selected, 0);
            app.Songs.AfterEdit(idx);
            app.ShowScreen(_leaveTo);
        }

        // ================================================================ editing
        void MarkDirty() { Dirty = true; RefreshUi(); }

        public void PushUndo()
        {
            _undo.Add(SongEdit.Snapshot(Tr));
            if (_undo.Count > 200) _undo.RemoveAt(0);
            _redo.Clear();
        }

        /// <summary>Runs an edit as one undo step; the step is dropped if nothing changed.</summary>
        public bool Edit(Func<bool> change)
        {
            PushUndo();
            if (!change()) { _undo.RemoveAt(_undo.Count - 1); return false; }
            AfterEdit();
            return true;
        }

        public void AfterEdit()
        {
            var p = app.Player;
            p.Pause();
            p.ReindexEvents();
            p.SeekTick(p.Pos);
            MarkDirty();
        }

        void AfterStructure()
        {
            double pos = app.Player.Pos;
            app.Player.SetTrack(Tr); app.Player.SeekTick(pos);
            CurTick = Math.Min(CurTick, Tr.EndTick - 1);
            MarkDirty();
        }

        void Undo()
        {
            if (_undo.Count == 0) return;
            _redo.Add(SongEdit.Snapshot(Tr));
            SongEdit.Restore(Tr, _undo[^1]); _undo.RemoveAt(_undo.Count - 1);
            AfterEdit();
        }

        void Redo()
        {
            if (_redo.Count == 0) return;
            _undo.Add(SongEdit.Snapshot(Tr));
            SongEdit.Restore(Tr, _redo[^1]); _redo.RemoveAt(_redo.Count - 1);
            AfterEdit();
        }

        public bool Save()
        {
            if (Song == null) return false;
            if (Song.Title.Trim() == "") { Status(I18n.T("Give the song a title before saving."), true); _title.GrabFocus(); return false; }
            string old = Song.Path;
            string err = SongEdit.Save(Song);
            if (err != "") { Status("⚠ " + err, true); return false; }
            Dirty = false;
            app.Songs.PathChanged(old, Song.Path);
            Status(I18n.F("Saved: %s", Song.Path), false);
            RefreshUi();
            return true;
        }

        public void Status(string t, bool warn = false)
        {
            _status.Text = t;
            _status.AddThemeColorOverride("font_color", warn ? UiSkin.Orange : Stage.Muted);
        }

        void TogglePlay()
        {
            var p = app.Player;
            if (p.Playing) { p.Pause(); return; }
            app.Audio.Solo = false;
            p.SeekTick(CurTick);
            p.Play(false);
        }

        void RefreshUi()
        {
            _undoBtn.Disabled = _undo.Count == 0; _redoBtn.Disabled = _redo.Count == 0;
            if (Tr == null) return;
            _filling = true;
            _scroll.MinValue = Tr.Measures[0].Start; _scroll.MaxValue = Tr.EndTick + SongModel.TPQ;
            _filling = false;
        }

        public override void _Process(double dt)
        {
            if (!Visible || Tr == null) return;
            var p = app.Player;
            string ico = p.Playing ? "pause" : "play";
            if (_playBtn.Icon != UiSkin.Icon(ico)) _playBtn.Icon = UiSkin.Icon(ico);
            _canvas.Follow();
            _filling = true;
            _scroll.Page = _canvas.VisibleTicks; _scroll.Value = _canvas.ScrollTick;
            _filling = false;
            var m = SongEdit.MeasureAt(Tr, CurTick);
            var n = SongEdit.NoteAt(Tr, CurTick, CurString);
            var ev = SongEdit.EventAt(Tr, CurTick);
            string cell = n != null ? I18n.F("fret %d (%s)", n.Fret, Chords.MidiName(n.Midi)) + (n.Kind == NoteKind.Dead ? " · " + I18n.T("muted") : n.Kind == NoteKind.Tie ? " · " + I18n.T("tied") : "") : I18n.T("empty");
            _info.Text = (Dirty ? "● " : "") + I18n.F("Bar %d · beat %.2f · string %d: %s", m.Number, 1.0 + (CurTick - m.Start) / (double)(SongModel.TPQ * 4 / m.Den), CurString, cell)
                + (ev != null && ev.Chord != "" ? "  ·  " + ev.Chord : "") + "    " + I18n.F("%d notes · %d bars", Tr.Events.Count, Tr.Measures.Count)
                + (Song.HasAudio ? "  ·  ♪" : "  ·  " + I18n.T("no audio"));
            _canvas.QueueRedraw();
        }

        // ================================================================ keyboard (sent by the canvas while it has the focus)
        double _digitT; int _digitTick = -1, _digitStr = -1;

        public bool Key(InputEventKey k)
        {
            if (Tr == null) return false;
            int n = Tr.Tuning.Count;
            bool thickTop = Cfg.GetB("thick_top", true);
            int up = thickTop ? 1 : -1;      // the string the Up key moves to
            bool ctrl = k.CtrlPressed, shift = k.ShiftPressed;
            var key = k.Keycode;
            if (ctrl)
            {
                switch (key)
                {
                    case Godot.Key.Z: if (shift) Redo(); else Undo(); return true;
                    case Godot.Key.Y: Redo(); return true;
                    case Godot.Key.S: Save(); return true;
                    case Godot.Key.C: _clip = SongEdit.CopyMeasure(Tr, SongEdit.MeasureAt(Tr, CurTick)); Status(I18n.F("Bar %d copied (%d notes).", SongEdit.MeasureAt(Tr, CurTick).Number, _clip.Count)); return true;
                    case Godot.Key.V:
                        if (_clip != null) Edit(() => { SongEdit.PasteMeasure(Tr, SongEdit.MeasureAt(Tr, CurTick), _clip); return true; });
                        return true;
                    case Godot.Key.Left: CurTick = Prev(SongEdit.MeasureAt(Tr, CurTick - 1).Start); _canvas.Reveal(CurTick); return true;
                    case Godot.Key.Right: { var m = SongEdit.MeasureAt(Tr, CurTick); CurTick = Math.Min(m.Start + m.Length, Tr.Measures[^1].Start); _canvas.Reveal(CurTick); return true; }
                }
                return false;
            }
            int digit = key >= Godot.Key.Key0 && key <= Godot.Key.Key9 ? (int)(key - Godot.Key.Key0) : key >= Godot.Key.Kp0 && key <= Godot.Key.Kp9 ? (int)(key - Godot.Key.Kp0) : -1;
            if (digit >= 0)
            {
                // a second digit typed right away on the same cell makes a two-digit fret (1 then 2 → 12)
                double now = Time.GetTicksMsec() / 1000.0;
                var cur = SongEdit.NoteAt(Tr, CurTick, CurString);
                int fret = digit;
                if (cur != null && now - _digitT < 0.9 && _digitTick == CurTick && _digitStr == CurString && cur.Fret * 10 + digit <= 24) fret = cur.Fret * 10 + digit;
                _digitT = now; _digitTick = CurTick; _digitStr = CurString;
                Edit(() => { SongEdit.SetNote(Tr, CurTick, CurString, fret, Grid); return true; });
                app.Synth.Note(Tr.Tuning[CurString - 1] + fret);
                return true;
            }
            switch (key)
            {
                case Godot.Key.Space: TogglePlay(); return true;
                case Godot.Key.Delete: case Godot.Key.Backspace: Edit(() => SongEdit.RemoveNote(Tr, CurTick, CurString)); return true;
                case Godot.Key.Left: case Godot.Key.Right:
                {
                    int dir = key == Godot.Key.Left ? -1 : 1;
                    int nt = SongEdit.Snap(Tr, Math.Clamp(CurTick + dir * Grid, Tr.Measures[0].Start, Tr.EndTick - 1), Grid);
                    if (nt == CurTick && dir > 0) { var m = SongEdit.MeasureAt(Tr, CurTick); if (m.Start + m.Length < Tr.EndTick) nt = m.Start + m.Length; }
                    if (shift) { int from = CurTick; if (Edit(() => SongEdit.MoveNote(Tr, from, CurString, nt, CurString))) CurTick = nt; }
                    else CurTick = nt;
                    _canvas.Reveal(CurTick);
                    return true;
                }
                case Godot.Key.Up: case Godot.Key.Down:
                {
                    int ns = Math.Clamp(CurString + (key == Godot.Key.Up ? up : -up), 1, n);
                    if (shift) { int from = CurString; if (Edit(() => SongEdit.MoveNote(Tr, CurTick, from, CurTick, ns))) CurString = ns; }
                    else CurString = ns;
                    return true;
                }
                case Godot.Key.Plus: case Godot.Key.KpAdd: case Godot.Key.Equal: case Godot.Key.Minus: case Godot.Key.KpSubtract:
                {
                    var cur = SongEdit.NoteAt(Tr, CurTick, CurString);
                    if (cur == null) return true;
                    int f = cur.Fret + (key is Godot.Key.Minus or Godot.Key.KpSubtract ? -1 : 1);
                    if (f < 0 || f > 24) return true;
                    Edit(() => { SongEdit.SetNote(Tr, CurTick, CurString, f, Grid); return true; });
                    app.Synth.Note(Tr.Tuning[CurString - 1] + f);
                    return true;
                }
                case Godot.Key.Bracketleft: Edit(() => SongEdit.ChangeDur(Tr, CurTick, -Grid)); return true;
                case Godot.Key.Bracketright: Edit(() => SongEdit.ChangeDur(Tr, CurTick, Grid)); return true;
                case Godot.Key.X: Edit(() => SongEdit.SetKind(Tr, CurTick, CurString, NoteKind.Dead)); return true;
                case Godot.Key.T: Edit(() => SongEdit.SetKind(Tr, CurTick, CurString, NoteKind.Tie)); return true;
                case Godot.Key.Home: CurTick = Tr.Measures[0].Start; _canvas.Reveal(CurTick); return true;
                case Godot.Key.End: CurTick = Tr.Measures[^1].Start; _canvas.Reveal(CurTick); return true;
            }
            return false;
        }

        int Prev(int tick) => Math.Max(tick, Tr.Measures[0].Start);
    }

    /// <summary>The tablature itself: strings as rows, time from left to right.</summary>
    public partial class TabCanvas : Control
    {
        const float Gutter = 56, Header = 34;
        readonly EditorScreen ed; readonly Main app;
        public double ScrollTick, Ppt = 0.1;      // pixels per tick
        (int tick, int str)? _drag; bool _dragMoved;

        public TabCanvas(EditorScreen e, Main a) { ed = e; app = a; CustomMinimumSize = new Vector2(400, 300); ClipContents = true; }

        STrack Tr => ed.Tr;
        int N => Tr.Tuning.Count;
        float RowH => Math.Clamp((Size.Y - Header - 16) / Math.Max(N, 1), 26, 58);
        float RowY(int s) => Header + 8 + RowH * ((Cfg.GetB("thick_top", true) ? N - s : s - 1) + 0.5f);
        float X(double tick) => Gutter + (float)((tick - ScrollTick) * Ppt);
        double TickAt(float x) => ScrollTick + (x - Gutter) / Ppt;
        public double VisibleTicks => Math.Max((Size.X - Gutter) / Ppt, 1);

        public void SetZoom(double ppt, float? aroundX = null)
        {
            float ax = aroundX ?? X(ed.CurTick);
            double t = TickAt(ax);
            Ppt = Math.Clamp(ppt, 0.03, 0.4);
            ScrollTick = t - (ax - Gutter) / Ppt;
            ClampScroll();
        }

        void ClampScroll()
        {
            if (Tr == null) return;
            double lo = Tr.Measures[0].Start - 40 / Ppt;
            ScrollTick = Math.Clamp(ScrollTick, lo, Math.Max(lo, Tr.EndTick + SongModel.TPQ - VisibleTicks));
        }

        /// <summary>Scrolls just enough to show the tick.</summary>
        public void Reveal(double tick)
        {
            float x = X(tick);
            if (x < Gutter + 30) ScrollTick = tick - 60 / Ppt;
            else if (x > Size.X - 60) ScrollTick = tick - (Size.X - Gutter - 120) / Ppt;
            ClampScroll();
        }

        /// <summary>While playing, the view follows the playhead.</summary>
        public void Follow()
        {
            if (Tr == null || !app.Player.Playing) return;
            float x = X(app.Player.Pos);
            if (x > Size.X * 0.85f || x < Gutter) ScrollTick = app.Player.Pos - VisibleTicks * 0.15;
            ClampScroll();
        }

        int StringAt(float y)
        {
            int row = (int)Math.Floor((y - Header - 8) / RowH);
            row = Math.Clamp(row, 0, N - 1);
            return Cfg.GetB("thick_top", true) ? N - row : row + 1;
        }

        (SEvent ev, SNote n)? Hit(Vector2 p)
        {
            if (p.Y < Header) return null;
            int s = StringAt(p.Y);
            (SEvent, SNote)? best = null; float bd = 15;
            foreach (var ev in Tr.Events)
            {
                float x = X(ev.Tick) + 11;
                if (x < Gutter - 30) continue;
                if (x > Size.X + 30) break;
                float d = Math.Abs(p.X - x);
                if (d >= bd) continue;
                var n = ev.Notes.FirstOrDefault(q => q.String == s);
                if (n != null) { best = (ev, n); bd = d; }
            }
            return best;
        }

        public override void _GuiInput(InputEvent e)
        {
            if (Tr == null) return;
            if (e is InputEventKey k && k.Pressed)
            {
                if (ed.Key(k)) AcceptEvent();
                return;
            }
            if (e is InputEventMouseButton mb)
            {
                if (mb.Pressed && mb.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
                {
                    bool upw = mb.ButtonIndex == MouseButton.WheelUp;
                    if (mb.CtrlPressed) SetZoom(Ppt * (upw ? 1.15 : 1 / 1.15), mb.Position.X);
                    else { ScrollTick += (upw ? -1 : 1) * 120 / Ppt; ClampScroll(); }
                    AcceptEvent(); return;
                }
                if (mb.ButtonIndex == MouseButton.Left)
                {
                    if (mb.Pressed)
                    {
                        GrabFocus();
                        if (mb.Position.X < Gutter) return;
                        if (mb.Position.Y < Header)
                        {
                            // the ruler moves the cursor and the playhead
                            ed.CurTick = SongEdit.Snap(Tr, TickAt(mb.Position.X), ed.Grid);
                            app.Player.Pause(); app.Player.SeekTick(ed.CurTick);
                            return;
                        }
                        var h = Hit(mb.Position);
                        if (h != null)
                        {
                            ed.CurTick = h.Value.ev.Tick; ed.CurString = h.Value.n.String;
                            _drag = (ed.CurTick, ed.CurString); _dragMoved = false;
                            if (h.Value.n.Playable) app.Synth.Note(h.Value.n.Target, bend: h.Value.n.Bend);
                        }
                        else { ed.CurTick = SongEdit.Snap(Tr, TickAt(mb.Position.X - 11), ed.Grid); ed.CurString = StringAt(mb.Position.Y); }
                    }
                    else _drag = null;
                }
                else if (mb.ButtonIndex == MouseButton.Right && mb.Pressed)
                {
                    GrabFocus();
                    var h = Hit(mb.Position);
                    if (h != null) { int t = h.Value.ev.Tick, s = h.Value.n.String; ed.CurTick = t; ed.CurString = s; ed.Edit(() => SongEdit.RemoveNote(Tr, t, s)); }
                }
            }
            else if (e is InputEventMouseMotion mm && _drag != null)
            {
                int nt = SongEdit.Snap(Tr, TickAt(mm.Position.X - 11), ed.Grid), ns = StringAt(mm.Position.Y);
                var (t0, s0) = _drag.Value;
                if (nt == t0 && ns == s0) return;
                if (SongEdit.NoteAt(Tr, nt, ns) != null) return;
                if (!_dragMoved) { ed.PushUndo(); _dragMoved = true; }      // the whole drag is one undo step
                if (SongEdit.MoveNote(Tr, t0, s0, nt, ns)) { _drag = (nt, ns); ed.CurTick = nt; ed.CurString = ns; ed.AfterEdit(); }
            }
        }

        public override void _Draw()
        {
            var font = UiSkin.MainFont;
            if (Tr == null) return;
            var cols = Chords.StringColors[Cfg.GetS("colors", "a")];
            float top = Header + 8, bottom = top + RowH * N;
            // bars and beats
            foreach (var m in Tr.Measures)
            {
                float x0 = X(m.Start), x1 = X(m.Start + m.Length);
                if (x1 < Gutter || x0 > Size.X) continue;
                if (m.Number % 2 == 0) DrawRect(new Rect2(x0, top, x1 - x0, bottom - top), new Color(1, 1, 1, 0.025f));
                int beat = SongModel.TPQ * 4 / m.Den;
                if (ed.Grid * Ppt >= 7)
                    for (int t = m.Start; t < m.Start + m.Length; t += ed.Grid)
                        if ((t - m.Start) % beat != 0) DrawLine(new Vector2(X(t), top), new Vector2(X(t), bottom), new Color(1, 1, 1, 0.05f), 1);
                for (int b = 1; b < m.Num; b++) DrawLine(new Vector2(X(m.Start + b * beat), top), new Vector2(X(m.Start + b * beat), bottom), new Color(1, 1, 1, 0.13f), 1);
                DrawLine(new Vector2(x0, Header - 14), new Vector2(x0, bottom), new Color(Stage.Mint, 0.75f), 2);
                DrawString(font, new Vector2(x0 + 5, Header - 4), m.Number.ToString(), HorizontalAlignment.Left, -1, 13, Stage.Mint);
                if (m.Marker != "") DrawString(font, new Vector2(x0 + 30, Header - 4), I18n.Marker(m.Marker), HorizontalAlignment.Left, -1, 12, Stage.Gold);
            }
            DrawLine(new Vector2(X(Tr.EndTick), Header - 14), new Vector2(X(Tr.EndTick), bottom), new Color(Stage.Mint, 0.75f), 2);
            // strings
            for (int s = 1; s <= N; s++)
            {
                float y = RowY(s);
                var c = cols.TryGetValue(s, out var cc) ? cc : Stage.Muted;
                DrawLine(new Vector2(Gutter, y), new Vector2(Size.X, y), new Color(c, 0.55f), 1 + s * 0.35f);
            }
            // notes
            foreach (var ev in Tr.Events)
            {
                float x = X(ev.Tick);
                if (x + ev.Dur * Ppt < Gutter - 30) continue;
                if (x > Size.X) break;
                foreach (var n in ev.Notes)
                {
                    float y = RowY(n.String);
                    var c = cols.TryGetValue(n.String, out var cc) ? cc : Stage.Muted;
                    if (n.Kind == NoteKind.Dead) c = c.Lerp(new Color("#555a66"), 0.6f);
                    float len = (float)(ev.Dur * Ppt);
                    if (len > 24) DrawRect(new Rect2(x + 20, y - 3, len - 24, 6), new Color(c, 0.35f));
                    var box = new Rect2(x, y - 12, 22, 24);
                    DrawStyleBox(UiSkin.Box(n.Kind == NoteKind.Tie ? new Color(c, 0.25f) : c.Darkened(0.35f), c, 5, 2, Vector4.Zero), box);
                    string txt = n.Kind == NoteKind.Dead ? "x" : n.Fret.ToString();
                    DrawString(font, new Vector2(x, y + 5), txt, HorizontalAlignment.Center, 22, 14, Colors.White);
                }
                if (ev.Chord != "" && ev.Notes.Count >= 2 && Ppt * SongModel.TPQ > 50)
                    DrawString(font, new Vector2(x, bottom + 14), ev.Chord, HorizontalAlignment.Left, -1, 11, Stage.Muted);
            }
            // cursor
            {
                float x = X(ed.CurTick), y = RowY(ed.CurString);
                DrawRect(new Rect2(x - 3, y - 15, 28, 30), new Color(Stage.Mint, HasFocus() ? 1f : 0.45f), false, 2);
                DrawLine(new Vector2(x + 11, Header - 14), new Vector2(x + 11, Header), Stage.Mint, 2);
            }
            // playhead
            {
                float x = X(app.Player.Pos) + 11;
                if (x >= Gutter) DrawLine(new Vector2(x, Header - 14), new Vector2(x, bottom + 4), app.Player.Playing ? Stage.Gold : new Color(Stage.Gold, 0.45f), 2);
            }
            // string names over everything on the left
            DrawRect(new Rect2(0, 0, Gutter, Size.Y), Stage.Surface);
            for (int s = 1; s <= N; s++)
            {
                var c = cols.TryGetValue(s, out var cc) ? cc : Stage.Muted;
                DrawString(font, new Vector2(0, RowY(s) + 5), $"{s}  {Chords.NoteName(Tr.Tuning[s - 1])}", HorizontalAlignment.Center, Gutter, 13, s == ed.CurString ? Colors.White : c);
            }
        }
    }

    /// <summary>Audio of the song: choose the file and line it up with the bars (offset and tempo), listening with the metronome.</summary>
    public partial class AudioSyncDialog : ModalWindow
    {
        Label _file, _msg; SpinBox _offset, _bpm; Button _listen, _tap, _remove; FileDialog _pick; bool _filling;

        public AudioSyncDialog(Main a) : base(a, I18n.T("Song audio"), new Vector2(660, 0))
        {
            _file = UiSkin.Lbl("", 15, Stage.Paper); _file.ClipText = true; _file.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            _remove = UiSkin.Btn(I18n.T("Remove"), () => { Stop(); SongEdit.RemoveAudio(Song); Changed(); }, "trash");
            Body.AddChild(UiSkin.Row(_file, UiSkin.Btn(I18n.T("Choose audio file…"), () => _pick.PopupCenteredRatio(0.7f), "folder"), _remove));
            Body.AddChild(new HSeparator());
            var hint = UiSkin.Lbl(I18n.T("Line up the music with the bars: set the tempo of the song and the moment where bar 1 starts in the audio. Then listen: the metronome must click on the beat."), 13, Stage.Muted);
            hint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            Body.AddChild(Stage.Group(hint));
            _bpm = new SpinBox { MinValue = 20, MaxValue = 400, Step = 0.01, CustomMinimumSize = new Vector2(120, 0), Suffix = "bpm" };
            _bpm.ValueChanged += v => { if (_filling) return; SongEdit.SetBpm(Song, v); Changed(false); };
            Body.AddChild(Labeled("Tempo", UiSkin.Row(_bpm, UiSkin.Lbl(I18n.T("one constant tempo for the whole song"), 12, Stage.Muted)), 200));
            _offset = new SpinBox { MinValue = -600, MaxValue = 3600, Step = 0.005, CustomMinimumSize = new Vector2(120, 0), Suffix = "s", AllowLesser = true };
            _offset.ValueChanged += v => { if (_filling) return; SongEdit.ShiftAudio(Song, v); Changed(false); };
            var nud = UiSkin.Row(_offset);
            foreach (var d in new[] { -0.1, -0.01, 0.01, 0.1 })
            {
                double dd = d;
                nud.AddChild(UiSkin.Btn((d > 0 ? "+" : "−") + $"{Math.Abs(d * 1000):0} ms", () => _offset.Value += dd));
            }
            Body.AddChild(Labeled("Bar 1 starts in the audio at", nud, 200));
            _tap = UiSkin.Btn("", TapPressed);
            _tap.CustomMinimumSize = new Vector2(0, 44);
            Body.AddChild(_tap);
            _listen = UiSkin.Btn("", ToggleListen, "play");
            Stage.ActionStyle(_listen, 20);
            _listen.CustomMinimumSize = new Vector2(0, 44);
            Body.AddChild(_listen);
            _msg = UiSkin.Lbl("", 13, Stage.Muted); _msg.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            Body.AddChild(_msg);
            _pick = new FileDialog
            {
                FileMode = FileDialog.FileModeEnum.OpenFile, Access = FileDialog.AccessEnum.Filesystem, Title = I18n.T("Choose audio file…"), UseNativeDialog = false,
                Filters = new[] { "*.ogg,*.mp3,*.wav,*.flac,*.m4a,*.aac,*.opus,*.wma ; " + I18n.T("Audio files") }
            };
            _pick.FileSelected += Attach;
            AddChild(_pick);
        }

        SSong Song => app.Editor.Song;
        bool Soloing => app.Audio.Solo && app.Audio.Backing.Playing;

        void Attach(string src)
        {
            Stop();
            // the audio lives next to the song, so the song must exist as a converted song first
            if (Song.Path.GetExtension().ToLowerInvariant() != "rsong" || Song.Path.StartsWith("res://")) { if (!app.Editor.Save()) { Msg(I18n.T("Save the song first."), true); return; } }
            Msg(I18n.T("Copying the audio…"));
            string err = SongEdit.AttachAudio(Song, src);
            if (err != "") { Msg("⚠ " + err, true); return; }
            app.Audio.ForgetStream(Song.AudioPath);
            Changed();
            Msg(I18n.T("Audio added. Now line it up: listen with the metronome and adjust the start of bar 1."));
        }

        void Changed(bool refill = true)
        {
            app.Editor.Dirty = true;
            if (refill) Fill();
        }

        void Fill()
        {
            _filling = true;
            bool has = Song.AudioPath != "";
            _file.Text = has ? "♪ " + Song.AudioPath.GetFile() : I18n.T("This song has no audio yet.");
            _bpm.Value = SongEdit.Bpm(Song); _offset.Value = SongEdit.AudioOffset(Song);
            _offset.Editable = has; _remove.Visible = has; _listen.Disabled = !has; _tap.Disabled = !has;
            _filling = false;
            if (!SongEdit.SingleTempo(Song)) Msg(I18n.T("This song has tempo changes. Changing the tempo here replaces them with a single one; moving the start keeps them."), true);
            Labels();
        }

        void Labels()
        {
            _listen.Text = I18n.T(app.Player.Playing ? "Stop" : "Listen from bar 1 with the metronome").ToUpperInvariant();
            _listen.Icon = UiSkin.Icon(app.Player.Playing ? "stop" : "play");
            _tap.Text = Soloing ? I18n.T("NOW — press exactly when bar 1 starts") : I18n.T("Find the start by ear: play the audio and mark where bar 1 starts");
        }

        void Msg(string t, bool warn = false) { _msg.Text = t; _msg.AddThemeColorOverride("font_color", warn ? UiSkin.Orange : Stage.Muted); }

        void Stop() { app.Player.Pause(); if (app.Audio.Solo) { app.Audio.Solo = false; app.Audio.Backing.Stop(); } }

        void ToggleListen()
        {
            if (app.Player.Playing) { Stop(); return; }
            Stop();
            var p = app.Player;
            p.Metronome = true;
            p.SeekTick(app.Editor.Tr.Measures[0].Start);
            p.Play(false);
        }

        void TapPressed()
        {
            if (Soloing)
            {
                double t = app.Audio.Backing.GetPlaybackPosition() + AudioServer.GetTimeSinceLastMix() - AudioServer.GetOutputLatency();
                Stop();
                _offset.Value = Math.Round(Math.Max(t, 0.0), 3);
                Msg(I18n.F("Bar 1 marked at %.2f s. Listen with the metronome and fine-tune with the ± buttons.", t));
                return;
            }
            Stop();
            if (!app.Audio.PlaySolo()) { Msg(I18n.T("Could not open the audio file."), true); return; }
            Msg(I18n.T("Playing the audio from the beginning…"));
        }

        public override void OnOpen() { Msg(""); Fill(); }
        public override void OnClose() { Stop(); }
        public override void Tick(double now, int frame) { if (Visible && frame % 6 == 0) Labels(); }
    }
}
