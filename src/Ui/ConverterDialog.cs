using System;
using System.Collections.Generic;
using System.Linq;
using static GuitarProGamer.ConversionQueue;
using Godot;

namespace GuitarProGamer
{
    /// <summary>Converter window: queue of .psarc files converted one by one in a background thread.</summary>
    public partial class ConverterDialog : ModalWindow
    {
        public event Action<string> OpenSong; public event Action LibraryChanged;

        const int RowHeight = 76;
        readonly ConversionQueue _queue = new();
        readonly List<JobRow> _rows = new();
        readonly Button _empty, _clearBtn;
        readonly ScrollContainer _scroll;
        readonly Control _list;
        Label _tools, _outLbl, _summary; Button _startBtn, _cancelBtn; CheckBox _audio;
        FileDialog _files, _outDlg;
        (bool scanning, bool running, int count, int processed, int pending, string error) _displayed;
        public string OutDir => Cfg.GetS("conv_dir", ProjectSettings.GlobalizePath("user://convertidas"));

        public ConverterDialog(Main a) : base(a, I18n.T("Convert songs (.psarc)"), new Vector2(760, 520))
        {
            Body.AddChild(UiSkin.Lbl(I18n.T("Add .psarc files (or drop them on the window). Each song is saved with its notes, cover and audio."), 13, Stage.Muted).With(l => l.AutowrapMode = TextServer.AutowrapMode.WordSmart));
            _tools = UiSkin.Lbl("", 12, Stage.Muted); _tools.AutowrapMode = TextServer.AutowrapMode.WordSmart; Body.AddChild(_tools);
            _scroll = new ScrollContainer { CustomMinimumSize = new Vector2(0, 260), SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
            _list = new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Pass };
            _scroll.AddChild(_list);
            _empty = UiSkin.Btn(I18n.T("Drop .psarc files here"), () => _files.PopupCenteredRatio(.7f));
            _empty.CustomMinimumSize = new Vector2(0, 248);
            _empty.AddThemeFontOverride("font", Stage.Display);
            _empty.AddThemeFontSizeOverride("font_size", 25);
            _empty.AddThemeStyleboxOverride("normal", UiSkin.Box(Stage.Well, Stage.Rule, 3));
            _empty.AddThemeColorOverride("font_color", Stage.Mint);
            _list.AddChild(_empty);
            _empty.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            Body.AddChild(Stage.Group(_scroll));
            _audio = new CheckBox { Text = I18n.T("Convert the audio too"), ButtonPressed = Cfg.GetB("conv_audio", true), FocusMode = FocusModeEnum.None };
            _audio.Toggled += v => Cfg.Set("conv_audio", v);
            _outLbl = UiSkin.Lbl("", 12, Stage.Muted);
            _outLbl.ClipText = true;
            var r1 = UiSkin.Row(UiSkin.Btn(I18n.T("+ Add files"), () => _files.PopupCenteredRatio(0.7f), "folder"), _audio, UiSkin.Spacer(),
                UiSkin.Btn(I18n.T("Output folder…"), () => _outDlg.PopupCenteredRatio(0.7f)));
            Body.AddChild(r1);
            Body.AddChild(_outLbl);
            _summary = UiSkin.Lbl("", 13, Stage.Paper); _summary.ClipText = true; Body.AddChild(_summary);
            _startBtn = UiSkin.Btn(I18n.T("▶ Convert"), Start); _startBtn.CustomMinimumSize = new Vector2(0, 44);
            Stage.ActionStyle(_startBtn, 22);
            _cancelBtn = UiSkin.Btn(I18n.T("Cancel"), _queue.Cancel); _cancelBtn.Visible = false;
            _clearBtn = UiSkin.Btn(I18n.T("Clear list"), _queue.Clear);
            Body.AddChild(UiSkin.Row(_startBtn.With(b => b.SizeFlagsHorizontal = SizeFlags.ExpandFill), _cancelBtn, _clearBtn));
            _files = new FileDialog { FileMode = FileDialog.FileModeEnum.OpenFiles, Access = FileDialog.AccessEnum.Filesystem, Title = I18n.T("Choose .psarc files"), Filters = new[] { "*.psarc ; " + I18n.T(".psarc files") } };
            _files.FilesSelected += p => AddFiles(p);
            _outDlg = new FileDialog { FileMode = FileDialog.FileModeEnum.OpenDir, Access = FileDialog.AccessEnum.Filesystem, Title = I18n.T("Where to save the converted songs") };
            _outDlg.DirSelected += p => { Cfg.Set("conv_dir", p); RefreshInfo(); };
            AddChild(_files); AddChild(_outDlg);
        }

        public override void OnOpen() { RefreshInfo(); RefreshQueue(); }
        public override void _ExitTree() => _queue.Cancel();

        void RefreshInfo()
        {
            var (vgm, ff) = RsConverter.Tools();
            _tools.Text = (vgm != "" ? "✔ vgmstream" : I18n.T("✖ vgmstream-cli missing (yay -S vgmstream-cli-bin): no audio")) + "   " + (ff != "" ? "✔ ffmpeg" : I18n.T("✖ ffmpeg missing: the audio will take a lot of space"));
            _outLbl.Text = _outLbl.TooltipText = I18n.T("Saved in: ") + OutDir;
        }

        public void AddFiles(IEnumerable<string> paths) => _queue.Add(paths.ToArray());

        void Start()
        {
            _queue.Start(OutDir, _audio.ButtonPressed);
            RefreshQueue();
        }

        public override void _Process(double delta)
        {
            if (!Visible && !_queue.Running && !_queue.Scanning) return;
            if (_queue.Poll()) LibraryChanged?.Invoke();
            if (!Visible) return;
            if (_displayed != (_queue.Scanning, _queue.Running, _queue.Jobs.Count, _queue.Processed, _queue.Pending, _queue.ScanError))
                RefreshQueue();
            DrawRows();
        }

        void RefreshQueue()
        {
            int count = _queue.Jobs.Count;
            _displayed = (_queue.Scanning, _queue.Running, count, _queue.Processed, _queue.Pending, _queue.ScanError);
            bool busy = _queue.Scanning || _queue.Running;
            _empty.Visible = count == 0;
            _list.CustomMinimumSize = new Vector2(0, Math.Max(248, count * RowHeight));
            _startBtn.Disabled = busy || _queue.Pending == 0;
            _clearBtn.Disabled = busy || count == 0;
            _cancelBtn.Visible = busy;

            var parts = new List<string>();
            if (_queue.Scanning) parts.Add(I18n.T("Searching for .psarc files…"));
            if (_queue.Running) parts.Add(I18n.F("Converting %d of %d", Math.Min(_displayed.processed + 1, _queue.Total), _queue.Total));
            else if (_queue.Total > 0)
            {
                parts.Add(I18n.F("%d songs converted", _queue.Done));
                if (_queue.Failed > 0) parts.Add(I18n.F("%d with problems.", _queue.Failed));
                int cancelled = _queue.Total - _queue.Done - _queue.Failed;
                if (cancelled > 0) parts.Add(I18n.F("%d cancelled", cancelled));
            }
            if (_queue.Pending > 0) parts.Add(I18n.F("%d waiting", _queue.Pending));
            if (_queue.ScanError != "") parts.Add(_queue.ScanError);
            _summary.Text = _summary.TooltipText = string.Join("  ·  ", parts);
        }

        // The scroll surface has the full queue height, but only the viewport
        // and one partially visible row need controls.
        void DrawRows()
        {
            int first = _scroll.ScrollVertical / RowHeight;
            int visible = Math.Min(_queue.Jobs.Count - first, (int)Math.Ceiling(_scroll.Size.Y / RowHeight) + 1);
            while (_rows.Count < visible)
            {
                var row = new JobRow(path => OpenSong?.Invoke(path));
                _list.AddChild(row.Panel);
                row.Panel.SetAnchorsAndOffsetsPreset(LayoutPreset.TopWide);
                _rows.Add(row);
            }
            for (int i = 0; i < _rows.Count; i++)
            {
                if (i < visible) _rows[i].Bind(first + i, _queue.Jobs[first + i]);
                else _rows[i].Hide();
            }
        }

        sealed class JobRow
        {
            public readonly PanelContainer Panel = new();
            readonly Label _name = UiSkin.Lbl("", 14, Colors.White);
            readonly Label _status = UiSkin.Lbl("", 13, Stage.Muted);
            readonly ProgressBar _bar = new() { MaxValue = 1, Step = .001, ShowPercentage = false, CustomMinimumSize = new Vector2(0, 6) };
            readonly Button _open;
            Job _job;
            State _state;
            string _text;
            float _progress;

            public JobRow(Action<string> open)
            {
                Panel.AddThemeStyleboxOverride("panel", UiSkin.Box(Stage.Surface, Stage.Rule, 3, 1, new Vector4(10, 6, 10, 6)));
                _name.ClipText = _status.ClipText = true;
                _name.MouseFilter = _status.MouseFilter = MouseFilterEnum.Pass;
                _open = UiSkin.Btn(I18n.T("▶ Open"), () => { if (_job?.Status == State.Done) open(_job.OutFile); });
                _open.FocusMode = FocusModeEnum.All;
                _open.SizeFlagsVertical = SizeFlags.ShrinkCenter;
                var column = UiSkin.Col(3, _name, _bar, _status);
                column.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                Panel.AddChild(UiSkin.Row(column, _open));
            }

            public void Hide()
            {
                if (_job == null) return;
                _job = null;
                Panel.Hide();
            }

            public void Bind(int index, Job job)
            {
                bool changed = _job != job;
                if (changed)
                {
                    _job = job;
                    Panel.OffsetTop = index * RowHeight;
                    Panel.OffsetBottom = Panel.OffsetTop + RowHeight - 6;
                    _name.Text = job.Path.GetFile();
                    _name.TooltipText = job.Path;
                    Panel.Show();
                }
                var state = job.Status;
                float progress = job.Progress;
                if (changed || _progress != progress) _bar.Value = _progress = progress;
                string text = job.Text;
                if (!changed && _state == state && _text == text) return;
                _state = state;
                _text = text;
                _open.Visible = state == State.Done;
                _status.AddThemeColorOverride("font_color", state == State.Error ? UiSkin.Red : Stage.Muted);
                _status.Text = _status.TooltipText = state switch
                {
                    State.Working => text,
                    State.Done => "✔ " + I18n.T("Done") + (text.Length > 0 ? " · ⚠ " + text : ""),
                    State.Error => "✖ " + text,
                    State.Cancelled => I18n.T("Cancelled"),
                    _ => I18n.T("Waiting")
                };
            }
        }
    }
}
