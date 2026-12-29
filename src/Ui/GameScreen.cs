using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Godot;

namespace GuitarProGamer
{
	/// <summary>The play screen UI: header, bar strip, chord panel, transport, speed and mixer controls over the 3D highway.</summary>
	public partial class GameScreen : Control
	{
		readonly Main app;
		public SectionBar Timeline; public ChordPanel ChordPanelView; public HudOverlay Hud; public ScrubArea Scrub;
		public OptionButton TrackBox; public HSlider SpeedSlider; public SpinBox MeasSpin; public Button PlayBtn, PowerBtn;
		public Label TitleLbl, ArtistLbl, InfoLbl, WarnLbl, SpeedLbl;
		readonly List<Button> modes = new();
		Button loop, listen, skip, mix, checkInput;
		Control drawer, audioControls, learning;
		Label input;
		public int SelectedMode { get; private set; }
		public bool Expanded => drawer.Visible || Spectro.Visible;
		public void SelectMode(int mode)
		{
			SelectedMode = Math.Clamp(mode, 0, 2);
			for (int i = 0; i < modes.Count; i++) modes[i].SetPressedNoSignal(i == SelectedMode);
			learning.Visible = SelectedMode == 1;
			audioControls.Visible = !learning.Visible;
			Cfg.Set("mode", SelectedMode, false);
			ApplyOpts();
		}
		public Control WarnRow; public Button WarnBtn, WarnBtn2; Action _warnAction, _warnAction2;
		public MeterBar Meter; public SpectroView Spectro; public Control BackingCol;
		readonly Dictionary<string, CheckBox> _checks = new();
		string _playIcon = "";
		Control _top, _bottom; bool _immersive;

		public GameScreen(Main a) { app = a; }

		public double HorizonTicks => app.Highway.HorizonTicks;
		public string CurrentTrackName => TrackBox != null && TrackBox.Selected >= 0 ? TrackBox.GetItemText(TrackBox.Selected) : "";

		public CheckBox Check(string key) => _checks.TryGetValue(key, out var c) ? c : null;

		// ================================================================ layout
		public void BuildUi()
		{
			SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
			MouseFilter = MouseFilterEnum.Ignore;
			Scrub = new ScrubArea { MouseFilter = MouseFilterEnum.Stop };
			Scrub.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
			Scrub.PosGetter = () => app.Player.Pos;
			Scrub.Began += ScrubBegin; Scrub.Moved += ScrubTo; Scrub.Ended += ScrubEnd;
			Scrub.ZoomGetter = () => Cfg.GetD("zoom", 1.0);
			Scrub.ZoomChanged += z => { Cfg.Set("zoom", z); ApplyOpts(); };
			AddChild(Scrub);
			Hud = new HudOverlay(app); Hud.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect); AddChild(Hud);

			var top = UiSkin.Col(6);
			top.SetAnchorsAndOffsetsPreset(LayoutPreset.TopWide);
			top.OffsetLeft = 24; top.OffsetRight = -24; top.OffsetTop = 16;
			AddChild(top);
			TitleLbl = UiSkin.Lbl("", 22, Colors.White);
			TitleLbl.AddThemeFontOverride("font", UiSkin.TitleFont);
			ArtistLbl = UiSkin.Lbl("", 14, UiSkin.Cyan);
			foreach (var l in new[] { TitleLbl, ArtistLbl })
			{
				l.ClipText = true; l.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
			}
			var titles = UiSkin.Col(0, TitleLbl, ArtistLbl);
			titles.SizeFlagsHorizontal = SizeFlags.ExpandFill;
			titles.CustomMinimumSize = new Vector2(140, 0);
			var head = UiSkin.Row(UiSkin.IconBtn("folder", I18n.T("Songs"), () => app.ShowScreen("lib")), titles);
			_top = top;
			top.AddChild(head);
			var group = new ButtonGroup();
			foreach (string name in new[] { "Listen", "Learn", "Challenge" })
			{
				int index = modes.Count;
				var tab = ActionButton(name, () => SwitchMode(index));
				tab.ToggleMode = true; tab.ButtonGroup = group;
				tab.TooltipText = I18n.T(Main.Modes[index]);
				tab.CustomMinimumSize = new Vector2(102, 40);
				tab.AddThemeStyleboxOverride("normal", UiSkin.Box(new Color("#111e32"), null, 8));
				modes.Add(tab); head.AddChild(tab);
			}
			var tools = UiSkin.Row();
			tools.Alignment = BoxContainer.AlignmentMode.End;
			tools.SizeFlagsHorizontal = SizeFlags.ExpandFill;
			input = UiSkin.Lbl("", 13, UiSkin.Dim);
			Meter = new MeterBar { Eng = app.Eng, CustomMinimumSize = new Vector2(96, 7), TooltipText = I18n.T("click: show spectrogram"), MouseFilter = MouseFilterEnum.Stop };
			Meter.GuiInput += e => { if (e is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left) SetStrip(!Spectro.Visible); };
			var signal = UiSkin.Col(5, input, Meter);
			signal.SizeFlagsVertical = SizeFlags.ShrinkCenter;
			tools.AddChild(signal);
			PowerBtn = UiSkin.IconBtn("power", I18n.T("Amp on / off"), null, true);
			PowerBtn.Toggled += on => { if (on) app.Audio.StartAudio(); else app.Audio.StopAudio(); };
			tools.AddChild(PowerBtn);
			tools.AddChild(UiSkin.IconBtn("tuner", I18n.T("Tuner"), () => app.Dialogs.Tuner.OpenTuner(true)));
			tools.AddChild(UiSkin.IconBtn("menu", I18n.T("Menu (Esc)"), () => app.Dialogs.OpenPause()));
			head.AddChild(tools);
			Timeline = new SectionBar { Player = app.Player, TooltipText = I18n.T("Click to jump · drag to loop") };
			Timeline.MeasureClicked += SeekBar;
			Timeline.LoopSelected += SetLoop;
			Timeline.LoopCleared += ClearLoop;
			top.AddChild(Timeline);
			// warning strip
			WarnRow = new PanelContainer { Visible = false };
			((PanelContainer)WarnRow).AddThemeStyleboxOverride("panel", UiSkin.Box(new Color(0.35f, 0.2f, 0.02f, 0.92f), UiSkin.Orange, 10, 1));
			var wr = new HBoxContainer(); wr.AddThemeConstantOverride("separation", 12);
			WarnLbl = UiSkin.Lbl("", 14, UiSkin.Text); WarnLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill; WarnLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
			WarnBtn = UiSkin.Btn("", () => _warnAction?.Invoke());
			WarnBtn2 = UiSkin.Btn("", () => _warnAction2?.Invoke());
			WarnBtn2.Visible = false;
			wr.AddChild(WarnLbl); wr.AddChild(WarnBtn); wr.AddChild(WarnBtn2);
			WarnRow.AddChild(wr);
			top.AddChild(WarnRow);

			ChordPanelView = new ChordPanel { Player = app.Player, MouseFilter = MouseFilterEnum.Ignore };
			AddChild(ChordPanelView);

			var bottom = new PanelContainer { MouseFilter = MouseFilterEnum.Stop, GrowVertical = GrowDirection.Begin };
			bottom.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomWide);
			bottom.OffsetLeft = 24; bottom.OffsetRight = -24; bottom.OffsetBottom = -16;
			bottom.AddThemeStyleboxOverride("panel", UiSkin.Box(new Color("#0c1729f7"), new Color("#253d54"), 16, 1, new Vector4(14, 12, 14, 12)));
			AddChild(bottom);
			_bottom = bottom;
			var bcol = UiSkin.Col(12);
			bottom.AddChild(bcol);
			Spectro = new SpectroView { CustomMinimumSize = new Vector2(0, 64), Visible = false, SensDb = Cfg.GetD("sens", -85.0) };
			bcol.AddChild(Spectro);
			var extra = UiSkin.Col(8);
			drawer = extra; drawer.Visible = false;
			bcol.AddChild(extra);
			TrackBox = new OptionButton { CustomMinimumSize = new Vector2(190, 38), SizeFlagsHorizontal = SizeFlags.ExpandFill, ClipText = true, FitToLongestItem = false };
			TrackBox.ItemSelected += _ => app.Songs.OnTrack();
			MeasSpin = new SpinBox { MinValue = 1, MaxValue = 1, Value = 1, CustomMinimumSize = new Vector2(85, 0) };
			MeasSpin.ValueChanged += v => SeekBar((int)v);
			var r2 = UiSkin.Row(TrackBox, UiSkin.Lbl(I18n.T("Bar")), MeasSpin);
			extra.AddChild(r2);
			foreach (var (key, label) in new[] { ("arrows", "Arrows"), ("strum", "Strum"), ("chords", "Chords"), ("fingers", "Fingers") })
				r2.AddChild(BindCheck(key, I18n.T(label), true, null));
			var sound = UiSkin.Row();
			audioControls = UiSkin.Row();
			sound.AddChild(audioControls);
			extra.AddChild(sound);
			var mixer = new (string label, string chk, string vol, double def, Action<double> apply)[]
			{
				("Metronome", "metronome", "metro_vol", 0.7, v => app.Synth.SetClickVolume(v)),
				("Guide", "guide", "guide_vol", 0.7, v => app.Synth.SetGuideVolume(v)),
				("Audio", "backing_on", "backing_vol", 0.8, v => app.Eng.SetBackingVolume(v)),
			};
			foreach (var m in mixer)
			{
				var box = UiSkin.Row();
				box.AddThemeConstantOverride("separation", 4);
				var cb = BindCheck(m.chk, I18n.T(m.label), true, null);
				box.AddChild(cb);
				var sl = UiSkin.Slider(0, 1, Cfg.GetD(m.vol, m.def), 0.05, 90);
				var mm = m;
				sl.ValueChanged += v => { Cfg.Set(mm.vol, v); mm.apply(v); };
				box.AddChild(sl);
				m.apply(Cfg.GetD(m.vol, m.def));
				(m.chk == "backing_on" ? sound : audioControls).AddChild(box);
				if (m.label == "Audio") { BackingCol = box; box.Visible = false; }
			}
			sound.AddChild(UiSkin.Spacer());
			sound.AddChild(ActionButton("Amp and sounds", () => app.Dialogs.Amp.Open()));
			PlayBtn = UiSkin.IconBtn("play", I18n.T("Play / pause (Space)"), TogglePlay, false, 62, 46);
			PlayBtn.AddThemeStyleboxOverride("normal", UiSkin.Box(UiSkin.Accent, null, 12));
			PlayBtn.AddThemeStyleboxOverride("hover", UiSkin.Box(UiSkin.Cyan, null, 12));
			foreach (var key in new[] { "icon_normal_color", "icon_hover_color" }) PlayBtn.AddThemeColorOverride(key, UiSkin.Bg);
			InfoLbl = UiSkin.Lbl("", 15, UiSkin.Text);
			InfoLbl.ClipText = true; InfoLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
			loop = ActionButton("Loop", ToggleLoop);
			loop.TooltipText = I18n.T("Repeat this bar · L");
			listen = ActionButton("Hear · H", Hear);
			skip = ActionButton("Skip · N", Skip);
			learning = UiSkin.Row(listen, skip);
			SpeedSlider = UiSkin.Slider(30, 120, Cfg.GetD("speed", 100), 5, 120);
			SpeedSlider.ValueChanged += v => { Cfg.Set("speed", v); ApplyOpts(); app.Judge.SpeedChanged(); };
			SpeedLbl = UiSkin.Lbl("", 17, UiSkin.Cyan);
			SpeedLbl.CustomMinimumSize = new Vector2(60, 0);
			mix = ActionButton("Controls", () => drawer.Visible = !drawer.Visible);
			mix.ToggleMode = true;
			checkInput = ActionButton("Check input", () => app.Dialogs.Settings.Open());
			checkInput.AddThemeColorOverride("font_color", UiSkin.Orange);
			checkInput.Hide();
			SpeedSlider.TooltipText = I18n.T("Speed");
			var row = UiSkin.Row(PlayBtn, UiSkin.IconBtn("skip", I18n.T("Back to the start"), StopSong),
				InfoLbl, checkInput, learning, loop, SpeedSlider, SpeedLbl, mix, UiSkin.IconBtn("gear", I18n.T("Song options"), () => app.Dialogs.Options.Open()));
			bcol.AddChild(row);
			foreach (var c in row.GetChildren().Concat(head.GetChildren()).Concat(tools.GetChildren()).OfType<Button>())
				c.FocusMode = FocusModeEnum.All;
			SelectMode(Cfg.GetI("mode", 0));
		}

		static Button ActionButton(string text, Action action)
		{
			var b = UiSkin.Btn(I18n.T(text), action);
			b.FocusMode = FocusModeEnum.All;
			b.CustomMinimumSize = new Vector2(0, 40);
			return b;
		}

		void SwitchMode(int mode)
		{
			if (mode == SelectedMode) return;
			var p = app.Player;
			bool resume = p.Playing;
			p.Pause();
			if (p.Track != null) p.SeekTick(p.Pos);
			SelectMode(mode);
			app.Judge.ResetRun();
			if (resume) TogglePlay();
		}

		void SeekBar(int bar)
		{
			var p = app.Player;
			if (p.Track == null) return;
			p.SeekMeasure(bar);
			if (p.HasLoop && (p.Pos < p.Loop.a || p.Pos >= p.Loop.b)) ClearLoop();
			else app.Judge.ResetRun();
		}

		public void SetLoop(int a, int b)
		{
			var p = app.Player;
			if (p.Track == null) return;
			a = Math.Clamp(a, 1, p.Track.Measures.Count);
			b = Math.Clamp(b, a, p.Track.Measures.Count);
			Cfg.Set("loop_a", a, false); Cfg.Set("loop_b", b, false); Cfg.Set("loop_on", true);
			ApplyOpts(); SeekBar(a);
		}

		public void ClearLoop()
		{
			Cfg.Set("loop_on", false); ApplyOpts(); app.Judge.ResetRun();
		}

		public void ToggleLoop()
		{
			if (app.Player.HasLoop) ClearLoop();
			else if (app.Player.Track != null)
			{
				int bar = Math.Max(1, app.Player.Track.Measures.FindLastIndex(m => m.Start <= app.Player.Pos) + 1);
				SetLoop(bar, bar);
			}
		}

		public void Hear()
		{
			if (app.Player.WaitMode && app.Player.Waiting && app.Player.CurrentEvent() is SEvent ev)
				app.Judge.Preview(ev);
		}

		public void Skip() => app.Judge.SkipTarget();
		public void Restart() { StopSong(); TogglePlay(); }

		CheckBox BindCheck(string key, string label, bool def, Action<bool> after)
		{
			var c = new CheckBox { Text = label, ButtonPressed = Cfg.GetB(key, def), FocusMode = FocusModeEnum.All };
			c.Toggled += v => { Cfg.Set(key, v); ApplyOpts(); after?.Invoke(v); };
			_checks[key] = c;
			return c;
		}

		// ================================================================ behaviour
		public void ApplyOpts()
		{
			if (SpeedSlider == null || app.Highway == null) return;
			var p = app.Player;
			p.Metronome = Cfg.GetB("metronome", true);
			p.GuideOn = Cfg.GetB("guide", true);
			p.Speed = SpeedSlider.Value / 100.0;
			p.WaitMode = SelectedMode == 1;
			p.CountInBars = Math.Clamp(Cfg.GetI("countin", 1), 0, 2);
			if (Cfg.GetB("loop_on", false)) p.SetLoop(Cfg.GetI("loop_a", 1), Cfg.GetI("loop_b", 4)); else p.SetLoop(-1, -1);
			var h = app.Highway;
			h.Arrows = Cfg.GetB("arrows", true); h.Strum = Cfg.GetB("strum", true); h.ShowChords = Cfg.GetB("chords", true); h.Fingers = Cfg.GetB("fingers", true);
			h.Colors = Cfg.GetS("colors", "a"); h.ThickTop = Cfg.GetB("thick_top", true); h.Zoom = Cfg.GetD("zoom", 1.0);
			SpeedLbl.Text = $"{(int)SpeedSlider.Value} %";
			loop.Text = p.HasLoop ? I18n.F("Loop %d–%d ×", Cfg.GetI("loop_a", 1), Cfg.GetI("loop_b", 4)) : I18n.T("Loop");
			loop.AddThemeColorOverride("font_color", p.HasLoop ? UiSkin.Gold : UiSkin.Text);
			Timeline?.QueueRedraw();
		}

		// Visibility, not opacity: hidden controls must not receive clicks or keyboard focus.
		public void SetImmersive(bool on)
		{
			if (on == _immersive || _top == null) return;
			_immersive = on;
			_top.Visible = _bottom.Visible = Scrub.Visible = !on;
			ChordPanelView.Visible = !on && ChordPanelView.HasItems && (app.Highway.ShowChords || app.Player.WaitMode);
			Input.MouseMode = on ? Input.MouseModeEnum.Hidden : Input.MouseModeEnum.Visible;
			Hud.QueueRedraw();
		}

		public override void _Input(InputEvent e)
		{
			if (!_immersive || !IsVisibleInTree() || !app.Player.Playing) return;
			if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
			{
				app.Player.Pause();
				SetImmersive(false);
				GetViewport().SetInputAsHandled();
			}
		}

		public bool Immersive => _immersive;
		public float BottomTop => _bottom != null && _bottom.Visible ? _bottom.Position.Y : Size.Y;

		public void SetStrip(bool on) { Spectro.Visible = on; }

		public void TogglePlay()
		{
			var p = app.Player;
			if (p.Track == null) return;
			if (p.Playing) { p.Pause(); return; }
			if (!app.Eng.Running) app.Audio.StartAudio();
			if (p.Finished) StopSong();
			p.Play(true);
		}

		void StopSong() { app.Player.Stop(); app.Judge.ResetRun(); }

		void ScrubBegin() { app.Judge.WasPlaying = app.Player.Playing; app.Player.Pause(); app.Highway.BeginDrag(); }
		void ScrubTo(double tick) { app.Player.SeekTick(tick); Timeline.QueueRedraw(); }
		void ScrubEnd()
		{
			app.Highway.EndDrag();
			if (app.Player.HasLoop && (app.Player.Pos < app.Player.Loop.a || app.Player.Pos >= app.Player.Loop.b)) ClearLoop();
			else app.Judge.ResetRun();
			if (app.Judge.WasPlaying && app.Player.Track != null) app.Player.Play(false);
			app.Judge.WasPlaying = false;
		}

		public void UpdateHud()
		{
			if (TitleLbl == null) return;
			var s = app.Song;
			TitleLbl.Text = s?.Title ?? I18n.T("No song: press “Search”");
			ArtistLbl.Text = s?.Artist ?? "";
			TitleLbl.TooltipText = TitleLbl.Text;
		}

		public void CelebrateChord(int idx) => ChordPanelView?.Celebrate(idx);
		public void RefreshTimeline() => Timeline?.QueueRedraw();

		public void SetWarning(List<string> texts, string btnText, Action btnAction, bool good = false, string btn2Text = "", Action btn2Action = null)
		{
			((PanelContainer)WarnRow).AddThemeStyleboxOverride("panel", good ? UiSkin.Box(new Color(0.03f, 0.25f, 0.1f, 0.92f), UiSkin.Green, 10, 1) : UiSkin.Box(new Color(0.35f, 0.2f, 0.02f, 0.92f), UiSkin.Orange, 10, 1));
			WarnRow.Visible = texts.Count > 0;
			WarnRow.SizeFlagsHorizontal = good ? SizeFlags.ShrinkBegin : SizeFlags.Fill;   // the "all good" note is a small pill that does not cover the score
			WarnLbl.AutowrapMode = good ? TextServer.AutowrapMode.Off : TextServer.AutowrapMode.WordSmart;
			WarnLbl.Text = string.Join("\n", texts);
			WarnBtn.Visible = btnText != "";
			WarnBtn.Text = btnText;
			_warnAction = btnAction;
			WarnBtn2.Visible = btn2Text != "";
			WarnBtn2.Text = btn2Text;
			_warnAction2 = btn2Action;
		}

		/// <summary>Per-frame refresh of the widgets (called by Main).</summary>
		public void Tick(int frame)
		{
			var p = app.Player;
			string ico = p.Playing ? "pause" : "play";
			if (ico != _playIcon) { _playIcon = ico; PlayBtn.Icon = UiSkin.Icon(ico); }
			Hud.QueueRedraw();
			SetImmersive(p.Playing && !app.Dialogs.AnyOpen && !app.Result.Visible && Cfg.GetB("immersive", true));
			if (_immersive) return;
			if (p.Playing || frame % 6 == 0) Timeline.QueueRedraw();
			if (frame % 3 == 0)
			{
				ChordPanelView.Position = new Vector2(28, WarnRow.Visible ? 162 : 132);
				ChordPanelView.Size = new Vector2(Math.Clamp(Size.X * 0.175f, 160, 226), Size.Y * 0.60f - ChordPanelView.Position.Y);
				ChordPanelView.Refresh();
				skip.Disabled = listen.Disabled = !p.Waiting;
				bool active = app.Eng.InPeak > 0.002;
				bool quiet = app.Eng.Running && app.Mode != 0 && SongPlayer.NowS() - app.Eng.LastSignal > 4;
				checkInput.Visible = quiet && !active && (p.Playing || p.Waiting);
				input.Text = I18n.T(!app.Eng.Running ? "Audio off" : active ? "Signal" : "Input");
				input.AddThemeColorOverride("font_color", active ? UiSkin.Green : UiSkin.Cyan);
				ChordPanelView.Visible = ChordPanelView.HasItems && (app.Highway.ShowChords || p.WaitMode);
				if (p.Track != null)
				{
					var tr = app.Shown;
					var m = tr.Measures[0];
					foreach (var mm in tr.Measures) if (mm.Start <= p.Pos) m = mm;
					if ((int)MeasSpin.Value != m.Number && !MeasSpin.GetLineEdit().HasFocus()) MeasSpin.SetValueNoSignal(m.Number);
					InfoLbl.Text = I18n.F("Bar %d of %d", m.Number, tr.Measures.Count) + $"   ·   {app.Song.BpmAt(p.Pos) * p.Speed:0} BPM"
						+ (tr.Capo > 0 ? "   ·   " + I18n.F("Capo on fret %d", tr.Capo) : "")
						+ (Math.Abs(app.Song.CentOffset) >= 5 ? "   ·   " + I18n.F("Tuned %+d cents", (int)Math.Round(app.Song.CentOffset)) : "");
					InfoLbl.TooltipText = I18n.Data(tr.AdaptNote);
				}
			}
			if (frame % 2 == 0)
			{
				Meter.QueueRedraw();
				if (Spectro.Visible && app.Eng.Running) Spectro.Push(app.Eng.SpectrumColumn(Cfg.GetS("spec_src", "out"), 96));
			}
		}
	}
}
