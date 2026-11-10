using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace GuitarProGamer
{
    /// <summary>A modal window drawn over the app: dimmed backdrop + centered glass card with title and close button.</summary>
    public partial class ModalWindow : Control
    {
        public string TitleText;
        protected PanelContainer Card;
        protected VBoxContainer Body;
        protected Label TitleLabel;
        protected readonly Main app;
        public event Action Closed;

        public ModalWindow(Main a, string title, Vector2? minSize = null)
        {
            app = a; TitleText = title;
            SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            MouseFilter = MouseFilterEnum.Stop;
            Visible = false;
            var dim = new ColorRect { Color = new Color(0.01f, 0.02f, 0.05f, 0.72f), MouseFilter = MouseFilterEnum.Stop };
            dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            AddChild(dim);
            var center = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
            center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            AddChild(center);
            Card = new PanelContainer { CustomMinimumSize = minSize ?? new Vector2(560, 0) };
            Card.AddThemeStyleboxOverride("panel", UiSkin.Box(new Color(0.06f, 0.08f, 0.16f, 0.97f), UiSkin.Accent.Darkened(0.2f), 18, 1, new Vector4(22, 16, 22, 20)));
            center.AddChild(Card);
            var col = new VBoxContainer(); col.AddThemeConstantOverride("separation", 12);
            Card.AddChild(col);
            var head = new HBoxContainer();
            TitleLabel = UiSkin.Lbl(title, 22, UiSkin.Accent); TitleLabel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            head.AddChild(TitleLabel);
            head.AddChild(UiSkin.IconBtn("close", I18n.T("Close"), Close, false, 40, 36));
            col.AddChild(head);
            col.AddChild(new HSeparator());
            Body = new VBoxContainer(); Body.AddThemeConstantOverride("separation", 10);
            col.AddChild(Body);
        }

        public virtual void OnOpen() { }
        public virtual void OnClose() { }
        public virtual void Tick(double now, int frame) { }

        public void Open()
        {
            if (app.Player != null && app.Player.Playing) app.Player.Pause();
            Visible = true;
            MoveToFront();
            OnOpen();
        }

        public void Close()
        {
            if (!Visible) return;
            Visible = false;
            OnClose();
            Closed?.Invoke();
        }

        // --------- small helpers for subclasses
        protected Control Labeled(string label, Control c, int labelW = 170)
        {
            var r = UiSkin.Row(UiSkin.Lbl(I18n.T(label), 14, UiSkin.Dim).With(l => l.CustomMinimumSize = new Vector2(labelW, 0)), c);
            if (c.SizeFlagsHorizontal == SizeFlags.Fill) c.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            return r;
        }

        protected CheckBox Check(string text, string key, bool def, Action<bool> after = null)
        {
            var c = new CheckBox { Text = I18n.T(text), ButtonPressed = Cfg.GetB(key, def), FocusMode = FocusModeEnum.None };
            c.Toggled += v => { Cfg.Set(key, v); after?.Invoke(v); };
            return c;
        }

        protected OptionButton Option(IEnumerable<string> items, int sel, Action<int> onSel)
        {
            var o = new OptionButton { FocusMode = FocusModeEnum.None, SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(240, 36) };
            foreach (var i in items) o.AddItem(I18n.T(i));
            o.Select(Math.Clamp(sel, 0, Math.Max(o.ItemCount - 1, 0)));
            o.ItemSelected += i => onSel((int)i);
            return o;
        }
    }

    public static class ControlExt
    {
        public static T With<T>(this T c, Action<T> f) where T : Control { f(c); return c; }
    }

    /// <summary>All the navigation windows of the app: pause menu, in-game search, file dialog and the tool windows.</summary>
    public class Dialogs
    {
        readonly Main app;
        public PauseDialog Pause; public OptionsDialog Options; public SettingsDialog Settings; public AmpDialog Amp;
        public LibraryManager Manager; public TunerDialog Tuner; public TrainerDialog Trainer; public ConverterDialog Conv; public SearchDialog Search; public AudioSyncDialog AudioSync;
        public FileDialog OpenDlg;
        public List<ModalWindow> All = new();

        public Dialogs(Main a) { app = a; }

        public void Build(Control parent)
        {
            Pause = new PauseDialog(app); Options = new OptionsDialog(app); Settings = new SettingsDialog(app); Amp = new AmpDialog(app);
            Tuner = new TunerDialog(app); Trainer = new TrainerDialog(app); Conv = new ConverterDialog(app); Search = new SearchDialog(app); Manager = new LibraryManager(app); Manager.Closed += () => { if (app.Lib.Visible) app.Lib.Refresh(); if (Search.Visible) Search.Lib.Refresh(); };
            AudioSync = new AudioSyncDialog(app);
            All.AddRange(new ModalWindow[] { Manager, Pause, Options, Settings, Amp, Tuner, Trainer, Conv, Search, AudioSync });
            foreach (var m in All) parent.AddChild(m);
            OpenDlg = new FileDialog
            {
                FileMode = FileDialog.FileModeEnum.OpenFile, Access = FileDialog.AccessEnum.Filesystem, Title = I18n.T("Open a Guitar Pro song"),
                Filters = new[] { "*.gp3,*.gp4,*.gp5,*.gpx,*.gp,*.rsong ; " + I18n.T("Guitar Pro and converted songs") }, UseNativeDialog = false
            };
            OpenDlg.FileSelected += p => app.Songs.LoadSongFile(p);
            parent.AddChild(OpenDlg);
        }

        public void Show(ModalWindow w) => w.Open();
        public void OpenPause() => Pause.Open();
        public void OpenSearch() => Search.Open();

        /// <summary>Closes the top-most open window (for Esc). Returns true if there was one.</summary>
        public bool CloseTop()
        {
            for (int i = All.Count - 1; i >= 0; i--)
                if (All[i].Visible) { All[i].Close(); return true; }
            return false;
        }

        public bool AnyOpen => All.Any(w => w.Visible);
    }

    // ==================================================================== pause menu
    public partial class PauseDialog : ModalWindow
    {
        public PauseDialog(Main a) : base(a, I18n.T("Paused"), new Vector2(420, 0))
        {
            void Item(string text, string icon, Action act)
            {
                var b = UiSkin.Btn(text, () => { Close(); act(); }, icon);
                b.Alignment = HorizontalAlignment.Left; b.CustomMinimumSize = new Vector2(0, 42);
                Body.AddChild(b);
            }
            Item(I18n.T("Resume"), "play", () => { });
            Item(I18n.T("Restart this pass"), "skip", () => app.Judge.ResetRun());
            Item(I18n.T("Choose another song"), "folder", () => app.ShowScreen("lib"));
            Item(I18n.T("Song options"), "gear", () => app.Dialogs.Options.Open());
            Item(I18n.T("Edit this song (notes, audio)"), "save", () => app.Editor.OpenCurrent("game"));
            Item(I18n.T("Amp and sounds"), "amp", () => app.Dialogs.Amp.Open());
            Item(I18n.T("Tuner"), "tuner", () => app.Dialogs.Tuner.OpenTuner());
            Item(I18n.T("Chord trainer"), "trainer", () => app.Dialogs.Trainer.Open());
            Item(I18n.T("Settings"), "gear", () => app.Dialogs.Settings.Open());
            Item(I18n.T("Open a file…"), "folder", () => app.Dialogs.OpenDlg.PopupCenteredRatio(0.7f));
            Item(I18n.T("Main menu"), "home", () => app.ShowScreen("menu"));
        }
    }

    // ==================================================================== song options
    public partial class OptionsDialog : ModalWindow
    {
        CheckBox _loopOn; SpinBox _a, _b;
        OptionButton _order, _colors, _diff;

        public OptionsDialog(Main a) : base(a, I18n.T("Song options"), new Vector2(560, 0))
        {
            Body.AddChild(Check("Raise the speed when a pass is 90 % or better", "auto_speed", false));
            Body.AddChild(Check("Hide the controls while playing", "immersive", true));
            _order = Option(new[] { "Thick string on top", "Thin string on top" }, Cfg.GetB("thick_top", true) ? 0 : 1, i => { Cfg.Set("thick_top", i == 0); app.Game.ApplyOpts(); });
            Body.AddChild(Labeled("String order", _order));
            _colors = Option(new[] { "Colors: classic", "Colors: alternative" }, Cfg.GetS("colors", "a") == "a" ? 0 : 1, i => { Cfg.Set("colors", i == 0 ? "a" : "b"); app.Game.ApplyOpts(); });
            Body.AddChild(Labeled("String colors", _colors));
            var zoom = UiSkin.Slider(0.4, 3.0, Cfg.GetD("zoom", 1.0), 0.05, 220);
            zoom.ValueChanged += v => { Cfg.Set("zoom", v); app.Game.ApplyOpts(); };
            Body.AddChild(Labeled("Note spacing (zoom)", zoom));
            _diff = Option(new[] { "Difficulty: original", "Difficulty: easier (open chords)", "Difficulty: easiest (single notes)" }, Cfg.GetI("easy", 0), i => { Cfg.Set("easy", i); app.Songs.OnTrack(); });
            Body.AddChild(Labeled("Difficulty", _diff));
            Body.AddChild(new HSeparator());
            _loopOn = Check("Repeat bars", "loop_on", false, _ => { app.Game.ApplyOpts(); app.Judge.ResetRun(); });
            _a = new SpinBox { MinValue = 1, MaxValue = 999, Value = Cfg.GetI("loop_a", 1) };
            _b = new SpinBox { MinValue = 1, MaxValue = 999, Value = Cfg.GetI("loop_b", 4) };
            _a.ValueChanged += v => { Cfg.Set("loop_a", (int)v); app.Game.ApplyOpts(); };
            _b.ValueChanged += v => { Cfg.Set("loop_b", (int)v); app.Game.ApplyOpts(); };
            Body.AddChild(UiSkin.Row(_loopOn, UiSkin.Lbl(I18n.T("from bar"), 14, UiSkin.Dim), _a, UiSkin.Lbl(I18n.T("to"), 14, UiSkin.Dim), _b));
            Body.AddChild(UiSkin.Lbl(I18n.T("Tip: drag across the bar strip at the top to choose a block; double-click it to clear."), 12, UiSkin.Dim));
        }

        public override void OnOpen()
        {
            int n = app.Shown?.Measures.Count ?? 999;
            _a.MaxValue = n; _b.MaxValue = n;
            _a.SetValueNoSignal(Cfg.GetI("loop_a", 1)); _b.SetValueNoSignal(Cfg.GetI("loop_b", 4));
            _loopOn.SetPressedNoSignal(Cfg.GetB("loop_on", false));
        }
    }

    // ==================================================================== settings
    public partial class SettingsDialog : ModalWindow
    {
        public OptionButton InBox, OutBox; public HSlider GateSlider; public GateBar GateMeter; public Label Status; OptionButton _spec;

        public SettingsDialog(Main a) : base(a, I18n.T("Settings"), new Vector2(640, 0))
        {
            InBox = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill, FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(300, 36) };
            OutBox = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill, FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(300, 36) };
            InBox.ItemSelected += _ => app.Audio.RequestRestart();
            OutBox.ItemSelected += _ => app.Audio.RequestRestart();
            FillDevices();
            Body.AddChild(Labeled("Guitar input", InBox));
            Body.AddChild(Labeled("Audio output", OutBox));
            var lat = UiSkin.Slider(0, 200, Cfg.GetD("latency_ms", 30), 1, 200);
            var lv = UiSkin.Lbl($"{(int)Cfg.GetD("latency_ms", 30)} ms", 14, UiSkin.Text);
            lat.ValueChanged += v => { Cfg.Set("latency_ms", v); lv.Text = $"{(int)v} ms"; };
            Body.AddChild(Labeled("Latency compensation", UiSkin.Row(lat, lv)));
            GateSlider = UiSkin.Slider(-70, -10, Cfg.GetD("gate_db2", -70.0), 1, 200);
            var gv = UiSkin.Lbl("", 14, UiSkin.Text);
            void Gt(double v) => gv.Text = v <= -70 ? I18n.T("off") : $"{(int)v} dB";
            Gt(GateSlider.Value);
            GateSlider.ValueChanged += v => { Cfg.Set("gate_db2", v); Gt(v); };
            GateMeter = new GateBar { CustomMinimumSize = new Vector2(200, 14), SizeFlagsVertical = SizeFlags.ShrinkCenter };
            Body.AddChild(Labeled("Minimum level to count", UiSkin.Row(GateSlider, gv)));
            Body.AddChild(Labeled("Your input level", GateMeter));
            var codes = I18n.Langs.Keys.ToList();
            Body.AddChild(Labeled("Language", Option(I18n.Langs.Values.Select(x => x), codes.IndexOf(I18n.Lang), i =>
            {
                I18n.SetLang(codes[i]); app.Songs.SaveState();
                app.CallDeferred(nameof(Main.ReloadScene));
            })));
            var fs = new CheckBox { Text = I18n.T("Fullscreen (F11)"), ButtonPressed = Cfg.GetB("fullscreen", true), FocusMode = FocusModeEnum.None };
            fs.Toggled += v => app.SetFullscreen(v);
            app.FullscreenChanged += v => fs.SetPressedNoSignal(v);
            Body.AddChild(Labeled("Display", fs));
            Body.AddChild(Labeled("Frame rate", Option(new[] { "Screen refresh (V-Sync)", "60 fps", "120 fps", "144 fps", "240 fps (no V-Sync)" }, Cfg.GetI("fps", 0), i => { Cfg.Set("fps", i); ApplyFps(); })));
            _spec = Option(new[] { "Spectrogram: amp output", "Spectrogram: raw input" }, Cfg.GetS("spec_src", "out") == "out" ? 0 : 1, i => Cfg.Set("spec_src", i == 0 ? "out" : "in"));
            Body.AddChild(Labeled("Spectrogram source", _spec));
            var sens = UiSkin.Slider(-110, -40, Cfg.GetD("sens", -85.0), 1, 220);
            sens.ValueChanged += v => { app.Game.Spectro.SensDb = v; Cfg.Set("sens", v); };
            Body.AddChild(Labeled("Spectrogram sensitivity", sens));
            Body.AddChild(UiSkin.Btn(I18n.T("Restart audio"), () => app.Audio.RestartAudio()));
            Status = UiSkin.Lbl("", 12, UiSkin.Dim);
            Body.AddChild(Status);
        }

        public void FillDevices()
        {
            InBox.Clear(); OutBox.Clear();
            var ins = app.Eng.InputDevices(); var outs = app.Eng.OutputDevices();
            string wantIn = Cfg.GetS("in_dev", ""); int sel = 0;
            for (int i = 0; i < ins.Length; i++)
            {
                InBox.AddItem(ins[i]);
                if (ins[i] == wantIn || (wantIn == "" && (ins[i].Contains("Hercules") || ins[i].Contains("Rocksmith")))) sel = i;
            }
            if (ins.Length > 0) InBox.Select(sel);
            string wantOut = Cfg.GetS("out_dev", ""); sel = 0;
            for (int i = 0; i < outs.Length; i++) { OutBox.AddItem(outs[i]); if (outs[i] == wantOut) sel = i; }
            if (outs.Length > 0) OutBox.Select(sel);
        }

        public static void ApplyFps()
        {
            int i = Cfg.GetI("fps", 0);
            Engine.MaxFps = new[] { 0, 60, 120, 144, 240 }[Math.Clamp(i, 0, 4)];
            DisplayServer.WindowSetVsyncMode(i == 4 ? DisplayServer.VSyncMode.Disabled : DisplayServer.VSyncMode.Enabled);
        }

        public override void OnOpen() { FillDevices(); }

        public override void Tick(double now, int frame)
        {
            if (!Visible) return;
            if (frame % 2 == 0)
            {
                if (app.Eng.Running)
                {
                    var x = app.Eng.Snapshot("in", 1024);
                    double sq = 0; foreach (var v in x) sq += v * v;
                    GateMeter.Level = GameJudge.DbLevel(Math.Sqrt(sq / Math.Max(x.Length, 1)));
                }
                GateMeter.Gate = GameJudge.DbLevel(app.Judge.Gate());
                GateMeter.QueueRedraw();
            }
            if (frame % 20 == 0)
            {
                bool sil = now - Math.Max(app.Eng.LastSignal, app.Eng.StartedAt) > 8.0;
                Status.Text = I18n.F("Output latency ≈ %.0f ms · %s · %.0f fps (at %d Hz sample rate)", AudioServer.GetOutputLatency() * 1000.0,
                    sil && app.Eng.Running ? I18n.T("no input signal") : (app.Eng.Running ? I18n.T("signal OK") : I18n.T("audio off")), Engine.GetFramesPerSecond(), (int)app.Eng.MixRate());
            }
        }
    }
}
