using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Godot;

namespace GuitarProGamer
{
    // ==================================================================== amp
    public partial class AmpDialog : ModalWindow
    {
        OptionButton _preset; Label _presetLbl; LineEdit _name;
        readonly Dictionary<string, VSlider> _sliders = new(); readonly Dictionary<string, Label> _labels = new();
        readonly List<string> _presetNames = new();

        public AmpDialog(Main a) : base(a, I18n.T("Amp and sounds"), new Vector2(946, 0))
        {
            _presetLbl = UiSkin.Lbl("", 14, Stage.Muted);
            _presetLbl.ClipText = true;
            _presetLbl.CustomMinimumSize = new Vector2(280, 0);
            _preset = new OptionButton { FitToLongestItem = false, ClipText = true, SizeFlagsHorizontal = SizeFlags.ExpandFill, FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(260, 38) };
            _preset.ItemSelected += i =>
            {
                string nm = _presetNames[(int)i];
                app.Eng.SetPreset(nm); Cfg.Set("preset", nm); SyncKnobs();
            };
            FillPresets();
            Body.AddChild(UiSkin.Row(Stage.Heading(I18n.T("Preset"), 20, Stage.Mint), _preset, _presetLbl));
            var mixer = UiSkin.Row();
            mixer.AddThemeConstantOverride("separation", 4);
            Body.AddChild(mixer);
            foreach (var (key, label, _) in AudioEngine.Params)
            {
                bool outer = key is "input" or "master";
                var ink = outer ? Stage.Flame : Stage.Mint;
                var s = new VSlider { MinValue = 0, MaxValue = 10, Step = .1, Value = app.Eng.P_[key],
                    CustomMinimumSize = new Vector2(60, 218), SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
                    TooltipText = I18n.T(label) };
                s.AddThemeStyleboxOverride("grabber_area", UiSkin.Box(ink, null, 2, 0, Vector4.Zero));
                s.AddThemeStyleboxOverride("grabber_area_highlight", UiSkin.Box(ink.Lightened(.15f), null, 2, 0, Vector4.Zero));
                s.Draw += () =>
                {
                    for (int i = 0; i <= 10; i++)
                    {
                        float y = 12 + i * (s.Size.Y - 24) / 10;
                        float length = i % 5 == 0 ? 9 : 5;
                        s.DrawLine(new(0, y), new(length, y), Stage.Rule, 2);
                        s.DrawLine(new(s.Size.X-length, y), new(s.Size.X, y), Stage.Rule, 2);
                    }
                };
                var vl = Stage.Heading($"{app.Eng.P_[key]:F1}", 26, ink);
                vl.HorizontalAlignment = HorizontalAlignment.Center;
                string k = key;
                s.ValueChanged += v =>
                {
                    app.Eng.SetParam(k, v); _labels[k].Text = $"{v:F1}";
                    Cfg.SetNode("params", ParamsNode()); UpdatePresetLabel();
                };
                _sliders[key] = s; _labels[key] = vl;
                var caption = Stage.Heading(I18n.T(label), 16);
                caption.HorizontalAlignment = HorizontalAlignment.Center;
                var strip = Stage.Group(UiSkin.Col(10, caption, s, vl), new Vector4(6, 14, 6, 12));
                strip.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                mixer.AddChild(strip);
            }
            _name = new LineEdit { PlaceholderText = I18n.T("Name for your preset"), SizeFlagsHorizontal = SizeFlags.ExpandFill };
            var save = UiSkin.Btn(I18n.T("Save"), SavePreset, "save");
            Stage.ActionStyle(save, 20);
            var delete = UiSkin.Btn(I18n.T("Delete"), DeletePreset, "trash");
            delete.AddThemeColorOverride("icon_normal_color", UiSkin.Red);
            Body.AddChild(UiSkin.Row(_name, save, UiSkin.Spacer(false, 20), delete));
            UpdatePresetLabel();
        }

        JsonObject ParamsNode() { var o = new JsonObject(); foreach (var kv in app.Eng.P_) o[kv.Key] = kv.Value; return o; }

        JsonObject UserPresets() => Cfg.GetNode("user_presets") as JsonObject ?? new JsonObject();

        void FillPresets()
        {
            _preset.Clear(); _presetNames.Clear();
            foreach (var nm in AudioEngine.Presets.Keys)
            {
                _preset.AddItem(I18n.T(nm)); _presetNames.Add(nm);
                _preset.SetItemTooltip(_preset.ItemCount - 1, I18n.T(AudioEngine.PresetInfo.GetValueOrDefault(nm, "")));
            }
            foreach (var kv in UserPresets()) { _preset.AddItem("★ " + kv.Key); _presetNames.Add(kv.Key); }
            string active = Cfg.GetS("preset", "Clean");
            for (int i = 0; i < _presetNames.Count; i++) if (_presetNames[i] == active) _preset.Select(i);
        }

        Dictionary<string, double> CurrentPresetParams()
        {
            if (_preset.Selected < 0) return new();
            string nm = _presetNames[_preset.Selected];
            if (AudioEngine.Presets.TryGetValue(nm, out var d)) return d;
            var o = new Dictionary<string, double>();
            if (UserPresets()[nm] is JsonObject u) foreach (var kv in u) o[kv.Key] = Cfg.Num(kv.Value);
            return o;
        }

        void UpdatePresetLabel()
        {
            if (_preset.Selected < 0) return;
            bool mod = CurrentPresetParams().Any(kv => Math.Abs(kv.Value - app.Eng.P_[kv.Key]) > 0.01);
            _presetLbl.Text = _presetLbl.TooltipText = I18n.F("Active preset: %s%s", _preset.GetItemText(_preset.Selected), mod ? I18n.T(" (modified)") : "");
        }

        void SyncKnobs()
        {
            foreach (var kv in _sliders) { kv.Value.SetValueNoSignal(app.Eng.P_[kv.Key]); _labels[kv.Key].Text = $"{app.Eng.P_[kv.Key]:F1}"; }
            Cfg.SetNode("params", ParamsNode());
            UpdatePresetLabel();
        }

        void SavePreset()
        {
            string nm = _name.Text.Trim();
            if (nm == "" || AudioEngine.Presets.ContainsKey(nm)) return;
            var up = UserPresets();
            var d = new JsonObject();
            foreach (var (k, _, _) in AudioEngine.Params) if (k != "input" && k != "master") d[k] = app.Eng.P_[k];
            up[nm] = d;
            Cfg.SetNode("user_presets", up); Cfg.Set("preset", nm);
            FillPresets(); UpdatePresetLabel();
        }

        void DeletePreset()
        {
            string nm = _presetNames[_preset.Selected];
            var up = UserPresets();
            if (AudioEngine.Presets.ContainsKey(nm) || !up.ContainsKey(nm)) return;
            up.Remove(nm);
            Cfg.SetNode("user_presets", up); Cfg.Set("preset", "Clean");
            FillPresets(); UpdatePresetLabel();
        }

        public override void OnOpen() { SyncKnobs(); }
    }

    // ==================================================================== tuner
    public partial class TunerDialog : ModalWindow
    {
        static readonly (string name, int[] midis)[] Tunings = Chords.KnownTunings;
        static readonly string[] StringPosition = {
            "the thickest", "second from the thickest",
            "third from the thickest", "third from the thinnest",
            "second from the thinnest", "the thinnest"
        };
        readonly OptionButton _tuning;
        readonly TunerView _view;
        readonly Label _count;
        readonly Button _finish;
        readonly List<Button> _btns = new();
        List<int> _custom = new(), _notes;
        TuningGuide _guide;
        double _clock, _resumeAt, _quietSince = -1;
        bool _pending, _discard, _keepAdvice;

        public TunerDialog(Main a) : base(a, I18n.T("Guided tuner"), new Vector2(880, 0))
        {
            _tuning = new OptionButton { CustomMinimumSize = new Vector2(300, 36) };
            _tuning.ItemSelected += _ => ResetTuner();
            FillTunings();
            _count = Stage.Heading("", 22, Stage.Mint);
            Body.AddChild(UiSkin.Row(UiSkin.Lbl(I18n.T("Tuning"), 15, Stage.Muted), _tuning, UiSkin.Spacer(), _count));
            var row = UiSkin.Row();
            for (int i = 0; i < 6; i++)
            {
                int k = i;
                var b = new Button { ToggleMode = true, CustomMinimumSize = new Vector2(0, 50), SizeFlagsHorizontal = SizeFlags.ExpandFill };
                b.Pressed += () => { _guide.Select(k); RestartReading(); };
                b.AddThemeFontOverride("font", Stage.Display);
                b.AddThemeFontSizeOverride("font_size", 22);
                _btns.Add(b); row.AddChild(b);
            }
            Body.AddChild(row);
            _view = new TunerView(); Body.AddChild(_view);
            var mute = new CheckBox { Text = I18n.T("Mute amp"), ButtonPressed = Cfg.GetB("tuner_mute", true) };
            mute.Toggled += v => { Cfg.Set("tuner_mute", v); app.Eng.Muted = Visible && v; };
            _finish = UiSkin.Btn(I18n.T("Done"), Close);
            Stage.ActionStyle(_finish, 19);
            Body.AddChild(UiSkin.Row(mute, UiSkin.Spacer(), UiSkin.Btn(I18n.T("Audio input"), () => app.Dialogs.Settings.Open(), "gear"),
                UiSkin.Btn(I18n.T("Start over"), ResetTuner), _finish));
            VisibilityChanged += () => app.Eng.Muted = Visible && mute.ButtonPressed;
            ResetTuner();
        }

        public void FillTunings()
        {
            int keep = _tuning.Selected;
            _tuning.Clear();
            foreach (var t in Tunings) _tuning.AddItem(Chords.TuningLabel(t.midis));
            if (_custom.Count == 6) _tuning.AddItem(I18n.F("From the song: %s", Chords.TuningLabel(_custom)));
            _tuning.Select(Math.Clamp(keep, 0, _tuning.ItemCount - 1));
        }

        /// <summary>Tuning of the current track (from the 6th to the 1st string) or empty if it is not an unadapted 6-string guitar.</summary>
        public List<int> SongTuning()
        {
            var sh = app.Songs.BaseTrack ?? app.Shown;
            if (sh == null || sh.Tuning.Count != 6 || (sh.AdaptNote != "" && sh.Adapted)) return new();
            var o = new List<int>();
            for (int k = 5; k >= 0; k--) o.Add(sh.Tuning[k] - sh.Capo);
            return o;
        }

        public void OpenTuner(List<int> want)
        {
            int index = Array.FindIndex(Tunings, t => t.midis.SequenceEqual(want));
            _custom = index < 0 && want.Count == 6 ? want.ToList() : new();
            FillTunings();
            _tuning.Select(_custom.Count == 6 ? Tunings.Length : Math.Max(0, index));
            ResetTuner();
            Open();
        }

        public void OpenTuner(bool songTuning = false) => OpenTuner(songTuning ? SongTuning() : new List<int>());

        void ResetTuner()
        {
            _notes = _tuning.Selected == Tunings.Length ? _custom : Tunings[_tuning.Selected].midis.ToList();
            _guide = new TuningGuide(_notes);
            RestartReading();
        }

        void RestartReading()
        {
            _discard = _pending;
            _quietSince = -1;
            _resumeAt = 0;
            int count = _guide.Count;
            _finish.Visible = count == 6;
            _count.Text = I18n.F("%d of 6 in tune", count);
            for (int i = 0; i < 6; i++)
            {
                var b = _btns[i];
                bool selected = i == _guide.Step && count < 6;
                b.SetPressedNoSignal(selected);
                b.Text = (_guide.Done[i] ? "✓ " : "") + $"{6-i}  ·  {Chords.NoteName(_notes[i])}";
                b.TooltipText = I18n.T(StringPosition[i]);
                b.AddThemeColorOverride("font_color", _guide.Done[i] ? UiSkin.Green : Stage.Paper);
                b.AddThemeStyleboxOverride("pressed", UiSkin.Box(Stage.Mint, null, 3));
                b.AddThemeColorOverride("font_pressed_color", Stage.Well);
            }
            _view.SetScene(_guide.Done, _guide.Step);
            Present();
        }

        void Present(bool quiet = false, int confirmed = 0)
        {
            int i = _guide.Step, n = 6 - i;
            string title = I18n.F("String %d · %s", n, I18n.T(StringPosition[i]));
            string target = I18n.F("Target · %s", Chords.NoteName(_notes[i]));
            void Say(string action, string help, Color color, double? cents = null) =>
                _view.SetState(title, target, action, help, color, cents, _guide.Progress);
            if (_guide.Count == 6)
            {
                title = Chords.TuningShort(_notes);
                target = "6 / 6";
                Say(I18n.T("Ready to play!"), I18n.T("All six strings are in tune. Select any string to check it again."), UiSkin.Green);
            }
            else if (confirmed > 0)
                Say(I18n.F("String %d is in tune", confirmed), I18n.F("Stop it with your hand. Next, play string %d.", n), UiSkin.Green);
            else if (!app.Eng.Running)
                Say(I18n.T("Audio is off"), I18n.T("Open Audio input and restart audio. Check your cable or microphone."), Stage.Gold);
            else if (_guide.Cents is not double c)
                Say(I18n.T("Pluck this string"), quiet
                    ? I18n.T("No clear note yet. Play just this string without pressing a fret. If nothing moves, check Audio input.")
                    : I18n.T("Play it once without pressing any fret. Let it ring and keep the other strings quiet."), Stage.Mint);
            else if (Math.Abs(c) > TuningGuide.AdjustmentLimit)
                Say(_guide.Other >= 0 ? I18n.F("Sounds like string %d", 6 - _guide.Other) : I18n.T("Check the string"),
                    I18n.F("Do not turn the peg yet. Mute all strings, then play only string %d without pressing a fret.", n), Stage.Gold);
            else if (Math.Abs(c) <= TuningGuide.Tolerance)
                Say(I18n.T("Let it ring"), I18n.T("Keep the peg still until the bar fills."), UiSkin.Green, c);
            else
                Say(c < 0 ? I18n.T("Tighten a little") : I18n.T("Loosen a little"),
                    I18n.T("Follow the string to its peg. Turn it a tiny bit and play again. If the marker moves away from the center, turn the other way."), Stage.Gold, c);
        }

        public override void Tick(double now, int frame)
        {
            if (now - _clock < 0.06 || now < _resumeAt || _guide.Count == 6) return;
            _clock = now;
            if (!app.Eng.Running || app.Dialogs.Settings.Visible)
            {
                _discard = _pending;
                _guide.Clear();
                _quietSince = -1;
                Present();
                return;
            }
            if (_pending)
            {
                var r = app.Ana.Take("tuner");
                if (r == null) return;
                _pending = false;
                if (!_discard)
                {
                    int current = 6 - _guide.Step;
                    bool adjusting = _guide.Cents is double previous && Math.Abs(previous) > TuningGuide.Tolerance;
                    if (_guide.Read(r.F, now))
                    {
                        if (_guide.Count == 6) { Cfg.SetList("guitar_tuning", _notes); if (Cfg.GetB("adapt_tuning", false) && app.Song != null) app.Songs.OnTrack(); else app.Audio.UpdateWarn(); }
                        RestartReading();
                        Present(confirmed: current);
                        _resumeAt = now + 1.1;
                        return;
                    }
                    if (r.F > 0) _quietSince = -1;
                    else if (_quietSince < 0)
                    {
                        _quietSince = now;
                        // Leave time to read the last adjustment. Never hold a positive reading.
                        _keepAdvice = adjusting;
                    }
                    if (!_keepAdvice || _quietSince < 0 || now - _quietSince > 1.5)
                        Present(_quietSince >= 0 && now - _quietSince > 5);
                }
            }
            _discard = false;
            var (buf, len) = app.Eng.RentSnapshotWindow("in", 4096);
            app.Ana.Submit(new AnalysisJob { Id = "tuner", Kind = "pitch", X = buf, Length = len, Pooled = true, Fs = app.Eng.MixRate(), Gate = app.Judge.GateAn() * 0.5 });
            _pending = true;
        }
    }

    // ==================================================================== chord trainer
    public partial class TrainerDialog : ModalWindow
    {
        OptionButton _a, _b, _beats; HSlider _bpm; Button _btn; TrainerView _view; Label _stats;
        static readonly int[] BeatOpts = { 2, 3, 4, 6 };
        class Run
        {
            public bool Running; public double T0; public int Bpm, Bpc, Win = -1, Clean, Fail, Streak, Best, EvalWin = -1;
            public bool Ok, PendingQuery; public double RmsPrev, RetryUntil, NextRetry; public (int win, double t)? Pending; public List<int> Extra = new();
        }
        Run _trn = new();
        float[] _rmsBuf = new float[4096];

        public TrainerDialog(Main a) : base(a, I18n.T("Chord trainer"), new Vector2(820, 0))
        {
            var names = Chords.Shapes.Keys.ToList();
            var tc = Cfg.GetNode("trainer") as JsonArray;
            string na = tc != null ? tc[0].ToString() : "G", nb = tc != null ? tc[1].ToString() : "C";
            int bpmV = tc != null ? (int)Cfg.Num(tc[2]) : 60, bpcV = tc != null ? (int)Cfg.Num(tc[3]) : 4;
            _a = ChordBox(names); _b = ChordBox(names);
            _a.Select(Math.Max(names.IndexOf(na), 0)); _b.Select(Math.Max(names.IndexOf(nb), 0));
            Body.AddChild(UiSkin.Row(Stage.Heading(I18n.T("Chord A"), 19, Stage.Mint), _a,
                Stage.Heading(I18n.T("Chord B"), 19, Stage.Mint), _b));
            _bpm = UiSkin.Slider(30, 140, bpmV, 5, 240);
            var bl = UiSkin.Lbl(I18n.F("%d bpm", bpmV), 14, Stage.Paper);
            _bpm.ValueChanged += v => { bl.Text = I18n.F("%d bpm", v); Changed(); };
            _beats = Option(new[] { "2 beats", "3 beats", "4 beats", "6 beats" }, bpcV <= 4 ? Math.Clamp(bpcV - 2, 0, 3) : 3, _ => Changed());
            Body.AddChild(UiSkin.Row(UiSkin.Lbl(I18n.T("Speed"), 14, Stage.Muted), _bpm, bl,
                UiSkin.Spacer(), UiSkin.Lbl(I18n.T("Each chord lasts"), 14, Stage.Muted), _beats));
            _view = new TrainerView(); Body.AddChild(_view);
            _btn = UiSkin.Btn(I18n.T("▶ Start"), Toggle);
            Stage.ActionStyle(_btn, 23);
            _btn.CustomMinimumSize = new Vector2(0, 50);
            Body.AddChild(_btn);
            _stats = UiSkin.Lbl("", 13, Stage.Muted); Body.AddChild(_stats);
            VisibilityChanged += () => { if (!Visible) Stop(); };
        }

        OptionButton ChordBox(List<string> names)
        {
            var o = new OptionButton { FocusMode = FocusModeEnum.None, SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(260, 36) };
            foreach (var nm in names) o.AddItem($"{nm} — {Chords.ChordLongName(nm)}");
            o.ItemSelected += _ => Changed();
            return o;
        }

        string[] Names() { var n = Chords.Shapes.Keys.ToList(); return new[] { n[_a.Selected], n[_b.Selected] }; }

        TrainerState State(int nowIdx = -1, int beat = -1, string msg = "", Color? c = null)
        {
            var st = new TrainerState { Bpc = BeatOpts[_beats.Selected], Beat = beat, Msg = msg, Color = c ?? Stage.Paper };
            var nms = Names();
            for (int k = 0; k < 2; k++) st.Items.Add((nms[k], Chords.ChordLongName(nms[k]), I18n.F("Chord %s", "AB"[k].ToString()), k == nowIdx));
            return st;
        }

        void Changed()
        {
            var nms = Names();
            Cfg.SetNode("trainer", new JsonArray(nms[0], nms[1], (int)_bpm.Value, BeatOpts[_beats.Selected]));
            Stop();
        }

        void Toggle()
        {
            if (_trn.Running) { Stop(); return; }
            if (!app.Eng.Running) app.Audio.StartAudio();
            if (!app.Eng.Running) return;
            app.Player.Pause();
            int bpc = BeatOpts[_beats.Selected];
            _trn = new Run { Running = true, T0 = SongPlayer.NowS(), Bpm = (int)_bpm.Value, Bpc = bpc };
            app.Player.FreeStart(_trn.Bpm, bpc);
            _btn.Text = I18n.T("⏹ Stop").ToUpperInvariant();
        }

        void Stop()
        {
            if (_trn.Running) { app.Player.FreeStop(); _trn.Running = false; }
            if (_btn != null) _btn.Text = I18n.T("▶ Start").ToUpperInvariant();
        }

        public override void Tick(double now0, int frame)
        {
            if (!Visible) return;
            if (!_trn.Running) { _view.SetState(State(-1, -1, I18n.T("Stopped"), Stage.Muted)); return; }
            var t = _trn;
            double now = SongPlayer.NowS();
            double beatS = 60.0 / t.Bpm, winLen = t.Bpc * beatS, el = now - t.T0;
            int win = (int)(el / winLen), beatIn = (int)(el % winLen / beatS);
            if (win != t.Win)
            {
                if (t.Win >= 1)
                {
                    if (t.Ok) { t.Clean++; t.Streak++; t.Best = Math.Max(t.Best, t.Streak); }
                    else { t.Fail++; t.Streak = 0; }
                }
                t.Win = win; t.Ok = false; t.PendingQuery = false; t.RetryUntil = 0; t.Extra = new();
            }
            int want = app.Eng.WindowSize(1024);
            if (_rmsBuf.Length < want) _rmsBuf = new float[want];
            int got = app.Eng.CopySnapshot("in", _rmsBuf, want);
            double sq = 0; for (int i = 0; i < got; i++) sq += _rmsBuf[i] * _rmsBuf[i];
            double rms = Math.Sqrt(sq / Math.Max(got, 1));
            if (rms > app.Judge.Gate() && rms > 1.5 * Math.Max(t.RmsPrev, 0.004)) t.Pending = ((int)((el + 0.2 * beatS) / winLen), now);
            t.RmsPrev = rms;
            if (t.Pending is { } pend && now - pend.t >= 0.14)
            {
                if (pend.win == win)
                {
                    SubmitTrainerChord(win);
                    t.EvalWin = win;
                    t.RetryUntil = pend.t + 0.50;
                    t.NextRetry = now + 0.05;
                    t.PendingQuery = true;
                }
                t.Pending = null;
            }
            var res = app.Ana.Take("trainer");
            if (res != null && t.EvalWin == win)
            {
                t.PendingQuery = false;
                if (res.Ok) { t.Extra = res.Extras; t.Ok = t.Extra.Count == 0; }
            }
            if (!t.Ok && !t.PendingQuery && t.EvalWin == win && now < t.RetryUntil && now >= t.NextRetry)
            {
                SubmitTrainerChord(win);
                t.PendingQuery = true;
                t.NextRetry = now + 0.05;
            }
            int curI = win % 2;
            string msg; Color color;
            if (win == 0) { msg = I18n.T("Get ready: the next bar starts"); color = new Color("#ffd34d"); }
            else if (t.Ok) { msg = I18n.T("✔ Clean!"); color = UiSkin.Green; }
            else if (t.Extra.Count > 0) { msg = I18n.F("String %s is ringing too: mute it", string.Join(", ", t.Extra)); color = new Color("#e0b030"); }
            else { msg = I18n.F("Switch to %s and strum", Names()[curI]); color = Stage.Paper; }
            _view.SetState(State(curI, beatIn, msg, color));
            double mins = Math.Max(el - winLen, 1e-6) / 60.0;
            _stats.Text = I18n.F("Clean: %d · missed: %d · streak: %d (best %d) · %.0f clean changes per minute", t.Clean, t.Fail, t.Streak, t.Best, t.Clean / mins);
        }

        void SubmitTrainerChord(int win)
        {
            string nm = Names()[win % 2];
            var midis = new List<int>(); var freqs = new List<double>(); var played = new HashSet<int>();
            foreach (var s in Chords.Shapes[nm])
            {
                int mm = Chords.GuitarStd[s[0] - 1] + s[1];
                midis.Add(mm); freqs.Add(Chords.MidiFreq(mm)); played.Add(s[0]);
            }
            var unp = new List<(int, int)>();
            for (int st = 1; st <= 6; st++) if (!played.Contains(st)) unp.Add((st, Chords.GuitarStd[st - 1]));
            var (buf, len) = app.Eng.RentSnapshotWindow("in", 8192);
            app.Ana.Submit(new AnalysisJob { Id = "trainer", Kind = "chord", X = buf, Length = len, Pooled = true, Fs = app.Eng.MixRate(), Freqs = freqs, Midis = midis, Unplayed = unp, Gate = app.Judge.GateAn() });
        }

        public override void OnOpen() { _view.SetState(State(-1, -1, I18n.T("Stopped"), Stage.Muted)); }
    }
}
