using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Godot;

namespace GuitarProGamer
{
    /// <summary>Converter window: queue of .psarc files converted one by one in a background thread.</summary>
    public partial class ConverterDialog : ModalWindow
    {
        public event Action<string> OpenSong; public event Action LibraryChanged;

        class Job
        {
            public string Path; public volatile string Status = "pending"; public volatile float Progress; public volatile string Text = "";
            public string OutFile = "", Error = ""; public List<string> Warnings = new();
            public Label NameLbl, StatusLbl; public ProgressBar Bar; public Button PlayBtn;
        }

        readonly List<Job> _jobs = new();
        VBoxContainer _list; Label _tools, _outLbl, _summary; Button _startBtn, _cancelBtn; CheckBox _audio;
        FileDialog _files, _outDlg;
        Thread _thread; volatile bool _cancel; volatile bool _running;
        public string OutDir => Cfg.GetS("conv_dir", ProjectSettings.GlobalizePath("user://convertidas"));

        public ConverterDialog(Main a) : base(a, I18n.T("Convert songs (.psarc)"), new Vector2(760, 520))
        {
            Body.AddChild(UiSkin.Lbl(I18n.T("Add .psarc files (or drop them on the window). Each song is saved with its notes, cover and audio."), 13, UiSkin.Dim).With(l => l.AutowrapMode = TextServer.AutowrapMode.WordSmart));
            _tools = UiSkin.Lbl("", 12, UiSkin.Dim); _tools.AutowrapMode = TextServer.AutowrapMode.WordSmart; Body.AddChild(_tools);
            var sc = new ScrollContainer { CustomMinimumSize = new Vector2(0, 260), SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
            _list = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill }; _list.AddThemeConstantOverride("separation", 6);
            sc.AddChild(_list); Body.AddChild(sc);
            _audio = new CheckBox { Text = I18n.T("Convert the audio too"), ButtonPressed = Cfg.GetB("conv_audio", true), FocusMode = FocusModeEnum.None };
            _audio.Toggled += v => Cfg.Set("conv_audio", v);
            _outLbl = UiSkin.Lbl("", 12, UiSkin.Dim);
            var r1 = UiSkin.Row(UiSkin.Btn(I18n.T("+ Add files"), () => _files.PopupCenteredRatio(0.7f), "folder"), _audio, UiSkin.Spacer(),
                UiSkin.Btn(I18n.T("Output folder…"), () => _outDlg.PopupCenteredRatio(0.7f)));
            Body.AddChild(r1);
            Body.AddChild(_outLbl);
            _summary = UiSkin.Lbl("", 13, UiSkin.Text); _summary.AutowrapMode = TextServer.AutowrapMode.WordSmart; Body.AddChild(_summary);
            _startBtn = UiSkin.Btn(I18n.T("▶ Convert"), Start); _startBtn.CustomMinimumSize = new Vector2(0, 44);
            _cancelBtn = UiSkin.Btn(I18n.T("Cancel"), () => _cancel = true); _cancelBtn.Visible = false;
            Body.AddChild(UiSkin.Row(_startBtn.With(b => b.SizeFlagsHorizontal = SizeFlags.ExpandFill), _cancelBtn, UiSkin.Btn(I18n.T("Clear list"), ClearDone)));
            _files = new FileDialog { FileMode = FileDialog.FileModeEnum.OpenFiles, Access = FileDialog.AccessEnum.Filesystem, Title = I18n.T("Choose .psarc files"), Filters = new[] { "*.psarc ; " + I18n.T(".psarc files") } };
            _files.FilesSelected += p => AddFiles(p);
            _outDlg = new FileDialog { FileMode = FileDialog.FileModeEnum.OpenDir, Access = FileDialog.AccessEnum.Filesystem, Title = I18n.T("Where to save the converted songs") };
            _outDlg.DirSelected += p => { Cfg.Set("conv_dir", p); RefreshInfo(); };
            AddChild(_files); AddChild(_outDlg);
        }

        public override void OnOpen() { RefreshInfo(); }

        void RefreshInfo()
        {
            var (vgm, ff) = RsConverter.Tools();
            _tools.Text = (vgm != "" ? "✔ vgmstream" : I18n.T("✖ vgmstream-cli missing (yay -S vgmstream-cli-bin): no audio")) + "   " + (ff != "" ? "✔ ffmpeg" : I18n.T("✖ ffmpeg missing: the audio will take a lot of space"));
            _outLbl.Text = I18n.T("Saved in: ") + OutDir;
        }

        public void AddFiles(IEnumerable<string> paths)
        {
            foreach (var p in paths)
            {
                if (Directory.Exists(p)) { AddFiles(Directory.GetFiles(p, "*.psarc", SearchOption.AllDirectories)); continue; }
                if (!p.EndsWith(".psarc", StringComparison.OrdinalIgnoreCase) || _jobs.Any(j => j.Path == p && j.Status != "done" && j.Status != "error")) continue;
                var j = new Job { Path = p };
                var row = new PanelContainer(); row.AddThemeStyleboxOverride("panel", UiSkin.Box(UiSkin.Bg2, UiSkin.Border, 10, 1, new Vector4(10, 6, 10, 6)));
                var c = new VBoxContainer(); c.AddThemeConstantOverride("separation", 3); row.AddChild(c);
                j.NameLbl = UiSkin.Lbl(p.GetFile(), 14, Colors.White); j.NameLbl.ClipText = true;
                j.Bar = new ProgressBar { MaxValue = 1, ShowPercentage = false, CustomMinimumSize = new Vector2(0, 6) };
                j.StatusLbl = UiSkin.Lbl(I18n.T("Waiting"), 12, UiSkin.Dim);
                j.PlayBtn = UiSkin.Btn(I18n.T("▶ Open"), () => OpenSong?.Invoke(j.OutFile)); j.PlayBtn.Visible = false;
                c.AddChild(UiSkin.Row(j.NameLbl.With(l => l.SizeFlagsHorizontal = SizeFlags.ExpandFill), j.PlayBtn));
                c.AddChild(j.Bar); c.AddChild(j.StatusLbl);
                _list.AddChild(row);
                _jobs.Add(j);
            }
        }

        void ClearDone()
        {
            foreach (var j in _jobs.ToList())
                if (j.Status is "done" or "error" or "cancelled" && !_running) { j.NameLbl.GetParent().GetParent().GetParent().QueueFree(); _jobs.Remove(j); }
        }

        void Start()
        {
            if (_running || !_jobs.Any(j => j.Status == "pending")) return;
            _cancel = false; _running = true; _startBtn.Disabled = true; _cancelBtn.Visible = true; _summary.Text = "";
            DirAccess.MakeDirRecursiveAbsolute(OutDir);
            bool audio = _audio.ButtonPressed; string outDir = OutDir;
            var queue = _jobs.Where(j => j.Status == "pending").ToList();
            _thread = new Thread(() =>
            {
                foreach (var j in queue)
                {
                    if (_cancel) { j.Status = "cancelled"; continue; }
                    j.Status = "working";
                    var conv = new RsConverter { OutDir = outDir, ConvertAudio = audio, Report = (f, t) => { j.Progress = (float)f; j.Text = t; }, Cancelled = () => _cancel };
                    string err;
                    try { err = conv.Convert(j.Path); } catch (Exception e) { err = e.Message; }
                    j.Warnings = conv.Warnings;
                    if (err == "") { j.Status = "done"; j.OutFile = conv.OutFile; j.Progress = 1; }
                    else if (err == "cancelled") j.Status = "cancelled";
                    else { j.Status = "error"; j.Error = err; }
                }
                _running = false;
            }) { IsBackground = true };
            _thread.Start();
        }

        bool _wasRunning;
        public override void _Process(double delta)
        {
            if (!Visible && !_running) return;
            foreach (var j in _jobs)
            {
                j.Bar.Value = j.Progress;
                switch (j.Status)
                {
                    case "working": j.StatusLbl.Text = j.Text; break;
                    case "done": j.StatusLbl.Text = "✔ " + I18n.T("Done") + (j.Warnings.Count > 0 ? " · ⚠ " + string.Join(" ", j.Warnings) : ""); j.PlayBtn.Visible = true; break;
                    case "error": j.StatusLbl.Text = "✖ " + j.Error; j.StatusLbl.AddThemeColorOverride("font_color", UiSkin.Red); break;
                    case "cancelled": j.StatusLbl.Text = I18n.T("Cancelled"); break;
                }
            }
            if (_wasRunning && !_running)
            {
                _startBtn.Disabled = false; _cancelBtn.Visible = false;
                int ok = _jobs.Count(j => j.Status == "done"), bad = _jobs.Count(j => j.Status == "error");
                _summary.Text = I18n.F("%d songs converted", ok) + (bad > 0 ? " · " + I18n.F("%d with problems.", bad) : "");
                LibraryChanged?.Invoke();
            }
            _wasRunning = _running;
        }
    }
}
