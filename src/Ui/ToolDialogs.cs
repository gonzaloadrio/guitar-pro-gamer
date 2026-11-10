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
        readonly Dictionary<string, HSlider> _sliders = new(); readonly Dictionary<string, Label> _labels = new();
        readonly List<string> _presetNames = new();

        public AmpDialog(Main a) : base(a, I18n.T("Amp and sounds"), new Vector2(620, 0))
        {
            _presetLbl = UiSkin.Lbl("", 13, UiSkin.Dim);
            _preset = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill, FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(260, 38) };
            _preset.ItemSelected += i =>
            {
                string nm = _presetNames[(int)i];
                app.Eng.SetPreset(nm); Cfg.Set("preset", nm); SyncKnobs();
            };
            FillPresets();
            Body.AddChild(Labeled("Preset", _preset, 100));
            Body.AddChild(_presetLbl);
            foreach (var (key, label, _) in AudioEngine.Params)
            {
                var s = UiSkin.Slider(0, 10, app.Eng.P_[key], 0.1, 280);
                var vl = UiSkin.Lbl($"{app.Eng.P_[key]:F1}", 14, UiSkin.Text); vl.CustomMinimumSize = new Vector2(40, 0);
                string k = key;
                s.ValueChanged += v =>
                {
                    app.Eng.SetParam(k, v); _labels[k].Text = $"{v:F1}";
                    Cfg.SetNode("params", ParamsNode()); UpdatePresetLabel();
                };
                _sliders[key] = s; _labels[key] = vl;
                Body.AddChild(Labeled(label, UiSkin.Row(s, vl), 100));
            }
            _name = new LineEdit { PlaceholderText = I18n.T("Name for your preset"), SizeFlagsHorizontal = SizeFlags.ExpandFill };
            Body.AddChild(UiSkin.Row(_name, UiSkin.Btn(I18n.T("Save"), SavePreset, "save"), UiSkin.Btn(I18n.T("Delete"), DeletePreset, "trash")));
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
            _presetLbl.Text = I18n.F("Active preset: %s%s", _preset.GetItemText(_preset.Selected), mod ? I18n.T(" (modified)") : "");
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
        static readonly Dictionary<int, string> StringDesc = new()
        {
            [6] = "the thickest (low E)", [5] = "A, the second thickest", [4] = "D, in the middle", [3] = "G, the third string", [2] = "B, the second thinnest", [1] = "high E, the thinnest"
        };

        OptionButton _tuning; TunerView _view; Label _head, _saved; readonly List<Button> _btns = new(); CheckBox _mute;
        int _step, _ok, _cool, _hold; readonly HashSet<int> _done = new(); readonly List<double> _pitches = new();
        public double TClock; bool _pending;

        public TunerDialog(Main a) : base(a, I18n.T("Tuner"), new Vector2(620, 0))
        {
            _head = UiSkin.Lbl("", 17, UiSkin.Text);
            Body.AddChild(_head);
            _saved = UiSkin.Lbl("", 14, UiSkin.Dim); _saved.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            Body.AddChild(_saved);
            _tuning = new OptionButton { FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(300, 36) };
            _tuning.ItemSelected += _ => ResetTuner();
            FillTunings();
            Body.AddChild(_tuning);
            var row = UiSkin.Row();
            for (int i = 0; i < 6; i++)
            {
                int k = i;
                var b = new Button { ToggleMode = true, CustomMinimumSize = new Vector2(88, 56), FocusMode = FocusModeEnum.None };
                b.Pressed += () => SelectString(k);
                _btns.Add(b); row.AddChild(b);
            }
            Body.AddChild(row);
            _view = new TunerView(); Body.AddChild(_view);
            _mute = new CheckBox { Text = I18n.T("Mute the amp while tuning"), ButtonPressed = Cfg.GetB("tuner_mute", true), FocusMode = FocusModeEnum.None };
            _mute.Toggled += v => { Cfg.Set("tuner_mute", v); app.Eng.Muted = Visible && v; };
            Body.AddChild(UiSkin.Row(_mute, UiSkin.Spacer(), UiSkin.Btn(I18n.T("Start over"), ResetTuner)));
            VisibilityChanged += () => app.Eng.Muted = Visible && _mute.ButtonPressed;
            ResetTuner();
        }

        public void FillTunings()
        {
            int keep = _tuning.Selected;
            _tuning.Clear();
            foreach (var t in Tunings) _tuning.AddItem(Chords.TuningLabel(t.midis));
            var st = SongTuning();
            if (st.Count > 0 && !Tunings.Any(t => t.midis.SequenceEqual(st))) _tuning.AddItem(I18n.F("From the song: %s", Chords.TuningLabel(st)));
            _tuning.Select(keep >= 0 ? Math.Clamp(keep, 0, _tuning.ItemCount - 1) : 0);
        }

        List<int> TuningMidis()
        {
            int i = _tuning.Selected;
            return i < Tunings.Length ? Tunings[Math.Max(i, 0)].midis.ToList() : SongTuning();
        }

        /// <summary>Tuning of the current track (from the 6th to the 1st string) or empty if it is not an unadapted 6-string guitar.</summary>
        public List<int> SongTuning()
        {
            var sh = app.Shown;
            if (sh == null || sh.Tuning.Count != 6 || (sh.AdaptNote != "" && sh.Adapted)) return new();
            var o = new List<int>();
            for (int k = 5; k >= 0; k--) o.Add(sh.Tuning[k] - sh.Capo);
            return o;
        }

        public void OpenTuner(bool songTuning = false)
        {
            if (songTuning && _tuning.ItemCount > 0)
            {
                var st = SongTuning();
                for (int i = 0; i < Tunings.Length; i++) if (Tunings[i].midis.SequenceEqual(st)) _tuning.Select(i);
                if (_tuning.ItemCount > Tunings.Length && !Tunings.Any(t => t.midis.SequenceEqual(st))) _tuning.Select(_tuning.ItemCount - 1);
            }
            ResetTuner();
            Open();
        }

        List<(string name, int oct, double freq)> Tun() => TuningMidis().Select(m => (Chords.NoteName(m), (int)Math.Floor(m / 12.0) - 1, Chords.MidiFreq(m))).ToList();

        void ResetTuner() { _step = 0; _done.Clear(); _ok = 0; _cool = 0; _pitches.Clear(); _hold = 0; _pending = false; RefreshUi(); Show(null, ""); }

        void SelectString(int i) { _step = i; _ok = 0; _cool = 0; _done.Remove(i); _pitches.Clear(); _hold = 0; RefreshUi(); Show(null, ""); }

        /// <summary>Shows the tuning stored in the cache (set when the 6 strings were tuned) and whether it matches the song.</summary>
        void RefreshSaved()
        {
            var g = app.Audio.GuitarTuning();
            string t = I18n.F("Your guitar is tuned: %s", Chords.TuningLabel(g));
            var st = SongTuning();
            if (st.Count > 0)
                t += "\n" + (st.SequenceEqual(g) ? I18n.T("✔ It matches the current song.")
                                                   : I18n.F("✖ The current song uses %s.", Chords.TuningLabel(st)));
            _saved.Text = t;
            _saved.AddThemeColorOverride("font_color", st.Count > 0 && st.SequenceEqual(g) ? UiSkin.Green : UiSkin.Dim);
        }

        void RefreshUi()
        {
            RefreshSaved();
            var tun = Tun();
            if (tun.Count < 6) return;
            for (int i = 0; i < 6; i++)
            {
                _btns[i].SetPressedNoSignal(i == _step);
                _btns[i].Text = I18n.F("%sString %d\n%s%d", _done.Contains(i) ? "✔ " : "", 6 - i, tun[i].name, tun[i].oct);
            }
        }

        void Show(double? cents, string msg, bool ok = false, double hz = 0, double targetHz = 0)
        {
            if (_done.Count == 6)
            {
                _head.Text = I18n.T("Guitar in tune! You can play now.");
                _view.SetState("✔", null, I18n.T("All 6 strings are in tune. To check one again, press it above."), true);
                return;
            }
            var tun = Tun();
            if (tun.Count < 6) return;
            int n = 6 - _step;
            _head.Text = I18n.F("Play string %d open: %s", n, I18n.T(StringDesc[n]));
            _view.SetState($"{tun[_step].name}{tun[_step].oct}", cents, msg != "" ? msg : I18n.T("Waiting for you to play the string…"), ok, hz > 0 ? I18n.F("Heard %.1f Hz · target %.1f Hz", hz, targetHz) : "");
        }

        public override void Tick(double now, int frame)
        {
            if (!Visible || !app.Eng.Running || now - TClock <= 0.06) return;
            TClock = now;
            Update();
        }

        void Update()
        {
            if (_done.Count == 6) return;
            if (_cool > 0)
            {
                _cool--; _pitches.Clear(); _hold = 0;
                Show(null, I18n.F("Well done! Now play string %d whenever you like.", 6 - _step));
                return;
            }
            if (!_pending)
            {
                app.Ana.Submit(new AnalysisJob { Id = "tuner", Kind = "pitch", X = app.Eng.Snapshot("in", 4096), Fs = app.Eng.MixRate(), Gate = app.Judge.GateAn() * 0.5 });
                _pending = true; return;
            }
            var r = app.Ana.Take("tuner");
            if (r == null) return;
            _pending = false;
            double f = r.F;
            if (f > 0.0) { _pitches.Add(f); if (_pitches.Count > 5) _pitches.RemoveAt(0); _hold = 12; }
            else if (_hold > 0) _hold--;
            else _pitches.Clear();
            if (_pitches.Count == 0) { _ok = 0; Show(null, ""); return; }
            var srt = _pitches.OrderBy(x => x).ToList();
            f = srt[srt.Count / 2];
            var tun = Tun();
            double target = tun[_step].freq;
            int k = (int)Math.Round(Math.Log(target / f) / Math.Log(2.0));
            double f2 = Math.Abs(k) <= 1 ? f * Math.Pow(2.0, k) : f;
            double cents = 1200.0 * Math.Log(f2 / target) / Math.Log(2.0);
            int n = 6 - _step;
            string nm = $"{tun[_step].name}{tun[_step].oct}";
            if (Math.Abs(cents) > 300.0)
            {
                _ok = 0;
                int bestJ = 0; double bestC = 1e9;
                for (int j = 0; j < 6; j++)
                {
                    double cj = Math.Abs(1200.0 * Math.Log(f / tun[j].freq) / Math.Log(2.0));
                    if (cj < bestC) { bestC = cj; bestJ = j; }
                }
                string msg = I18n.F("That sounds far from the note. Play string %d (%s).", n, nm);
                if (bestJ != _step && bestC < 120.0) msg = I18n.F("That sounds like string %d. Play string %d (%s).", 6 - bestJ, n, nm);
                Show(null, msg); return;
            }
            bool ok = Math.Abs(cents) <= 7.0;
            string msg2;
            if (ok)
            {
                _ok++;
                msg2 = I18n.T("In tune! Hold the note for a moment…");
                if (_ok >= 8)
                {
                    _done.Add(_step); _ok = 0; _pitches.Clear(); _hold = 0; _cool = 20;
                    var pend = Enumerable.Range(0, 6).Where(i => !_done.Contains(i)).ToList();
                    if (pend.Count > 0)
                    {
                        int nxt = pend[0];
                        foreach (int i in pend) if (i > _step) { nxt = i; break; }
                        _step = nxt;
                    }
                    if (_done.Count == 6) { Cfg.SetList("guitar_tuning", TuningMidis()); app.Audio.UpdateWarn(); }
                    RefreshUi(); Show(null, ""); return;
                }
            }
            else
            {
                _ok = Math.Max(0, _ok - 3);   // one stray reading (pluck attack, noise) must not restart the count
                msg2 = cents < 0 ? I18n.F("It is %.0f cents flat ♭. RAISE the pitch: tighten the string with the tuning peg.", Math.Abs(cents))
                                 : I18n.F("It is %.0f cents sharp ♯. LOWER the pitch: loosen the string with the tuning peg.", Math.Abs(cents));
            }
            Show(cents, msg2, ok, f2, target);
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
            public bool Ok; public double RmsPrev; public (int win, double t)? Pending; public List<int> Extra = new();
        }
        Run _trn = new();

        public TrainerDialog(Main a) : base(a, I18n.T("Chord trainer"), new Vector2(640, 0))
        {
            var names = Chords.Shapes.Keys.ToList();
            var tc = Cfg.GetNode("trainer") as JsonArray;
            string na = tc != null ? tc[0].ToString() : "G", nb = tc != null ? tc[1].ToString() : "C";
            int bpmV = tc != null ? (int)Cfg.Num(tc[2]) : 60, bpcV = tc != null ? (int)Cfg.Num(tc[3]) : 4;
            _a = ChordBox(names); _b = ChordBox(names);
            _a.Select(Math.Max(names.IndexOf(na), 0)); _b.Select(Math.Max(names.IndexOf(nb), 0));
            Body.AddChild(Labeled("Chord A", _a, 100)); Body.AddChild(Labeled("Chord B", _b, 100));
            _bpm = UiSkin.Slider(30, 140, bpmV, 5, 240);
            var bl = UiSkin.Lbl(I18n.F("%d bpm", bpmV), 14, UiSkin.Text);
            _bpm.ValueChanged += v => { bl.Text = I18n.F("%d bpm", v); Changed(); };
            Body.AddChild(Labeled("Speed", UiSkin.Row(_bpm, bl), 100));
            _beats = Option(new[] { "2 beats", "3 beats", "4 beats", "6 beats" }, bpcV <= 4 ? Math.Clamp(bpcV - 2, 0, 3) : 3, _ => Changed());
            Body.AddChild(Labeled("Each chord lasts", _beats, 100));
            _view = new TrainerView(); Body.AddChild(_view);
            _btn = UiSkin.Btn(I18n.T("▶ Start"), Toggle);
            _btn.CustomMinimumSize = new Vector2(0, 44);
            Body.AddChild(_btn);
            _stats = UiSkin.Lbl("", 13, UiSkin.Dim); Body.AddChild(_stats);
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
            var st = new TrainerState { Bpc = BeatOpts[_beats.Selected], Beat = beat, Msg = msg, Color = c ?? UiSkin.Text };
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
            _btn.Text = I18n.T("⏹ Stop");
        }

        void Stop()
        {
            if (_trn.Running) { app.Player.FreeStop(); _trn.Running = false; }
            if (_btn != null) _btn.Text = I18n.T("▶ Start");
        }

        public override void Tick(double now0, int frame)
        {
            if (!Visible) return;
            if (!_trn.Running) { _view.SetState(State(-1, -1, I18n.T("Stopped"), UiSkin.Dim)); return; }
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
                t.Win = win; t.Ok = false; t.Extra = new();
            }
            var x = app.Eng.Snapshot("in", 1024);
            double sq = 0; foreach (var v in x) sq += v * v;
            double rms = Math.Sqrt(sq / Math.Max(x.Length, 1));
            if (rms > app.Judge.Gate() && rms > 1.5 * Math.Max(t.RmsPrev, 0.004)) t.Pending = ((int)((el + 0.2 * beatS) / winLen), now);
            t.RmsPrev = rms;
            if (t.Pending is { } pend && now - pend.t >= 0.18)
            {
                if (pend.win == win)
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
                    app.Ana.Submit(new AnalysisJob { Id = "trainer", Kind = "chord", X = app.Eng.Snapshot("in", 8192), Fs = app.Eng.MixRate(), Freqs = freqs, Midis = midis, Unplayed = unp, Gate = app.Judge.GateAn() });
                    t.EvalWin = win;
                }
                t.Pending = null;
            }
            var res = app.Ana.Take("trainer");
            if (res != null && t.EvalWin == win && res.Ok) { t.Extra = res.Extras; t.Ok = t.Extra.Count == 0; }
            int curI = win % 2;
            string msg; Color color;
            if (win == 0) { msg = I18n.T("Get ready: the next bar starts"); color = new Color("#ffd34d"); }
            else if (t.Ok) { msg = I18n.T("✔ Clean!"); color = UiSkin.Green; }
            else if (t.Extra.Count > 0) { msg = I18n.F("String %s is ringing too: mute it", string.Join(", ", t.Extra)); color = new Color("#e0b030"); }
            else { msg = I18n.F("Switch to %s and strum", Names()[curI]); color = UiSkin.Text; }
            _view.SetState(State(curI, beatIn, msg, color));
            double mins = Math.Max(el - winLen, 1e-6) / 60.0;
            _stats.Text = I18n.F("Clean: %d · missed: %d · streak: %d (best %d) · %.0f clean changes per minute", t.Clean, t.Fail, t.Streak, t.Best, t.Clean / mins);
        }

        public override void OnOpen() { _view.SetState(State(-1, -1, I18n.T("Stopped"), UiSkin.Dim)); }
    }
}
