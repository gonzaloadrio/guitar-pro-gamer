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
		public OptionButton TrackBox, ModeBox; public HSlider SpeedSlider; public SpinBox MeasSpin; public Button PlayBtn, PowerBtn;
		public Label TitleLbl, BestLbl, XpLbl, InfoLbl, WarnLbl, SpeedLbl; public ProgressBar XpBar;
		public Control WarnRow; public Button WarnBtn; Action _warnAction;
		public MeterBar Meter; public SpectroView Spectro; public Control BackingCol;
		readonly Dictionary<string, CheckBox> _checks = new();
		string _playIcon = "";
		Control _head, _bottom; bool _immersive; double _lastMouse; Tween _fade;

		public GameScreen(Main a) { app = a; }

		public double HorizonTicks => app.Highway.HorizonTicks;
		public string CurrentTrackName => TrackBox != null && TrackBox.Selected >= 0 ? TrackBox.GetItemText(TrackBox.Selected) : "";
		public int SelectedMode => ModeBox?.Selected ?? 0;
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

			// ---------- top: header + bar strip
			var top = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
			top.SetAnchorsAndOffsetsPreset(LayoutPreset.TopWide);
			top.OffsetLeft = 16; top.OffsetRight = -16; top.OffsetTop = 10;
			top.AddThemeConstantOverride("separation", 6);
			AddChild(top);
			var head = new HBoxContainer(); head.AddThemeConstantOverride("separation", 8);
			_head = head;
			top.AddChild(head);
			head.AddChild(UiSkin.IconBtn("home", I18n.T("Songs"), () => app.ShowScreen("lib")));
			head.AddChild(UiSkin.IconBtn("folder", I18n.T("Search songs"), () => app.Dialogs.OpenSearch()));
			var titleCol = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
			titleCol.AddThemeConstantOverride("separation", -2);
			TitleLbl = UiSkin.Lbl("", 20, Colors.White); TitleLbl.ClipText = true; TitleLbl.CustomMinimumSize = new Vector2(80, 0); BestLbl = UiSkin.Lbl("", 12, UiSkin.Dim);
			titleCol.AddChild(TitleLbl); titleCol.AddChild(BestLbl);
			head.AddChild(titleCol);
			TrackBox = new OptionButton { CustomMinimumSize = new Vector2(300, 40), ClipText = true, FocusMode = FocusModeEnum.None, Flat = false };
			TrackBox.ItemSelected += _ => app.Songs.OnTrack();
			head.AddChild(TrackBox);
			ModeBox = new OptionButton { CustomMinimumSize = new Vector2(250, 40), ClipText = false, FocusMode = FocusModeEnum.None };
			foreach (var m in Main.Modes) ModeBox.AddItem(I18n.T(m));
			ModeBox.Select(Math.Clamp(Cfg.GetI("mode", 0), 0, 2));
			ModeBox.ItemSelected += i => { Cfg.Set("mode", (int)i); ApplyOpts(); app.Judge.ResetRun(); };
			var xpCol = new VBoxContainer { CustomMinimumSize = new Vector2(110, 0) };
			xpCol.AddThemeConstantOverride("separation", 2);
			XpLbl = UiSkin.Lbl("", 12, UiSkin.Text, HorizontalAlignment.Right);
			XpBar = new ProgressBar { ShowPercentage = false, CustomMinimumSize = new Vector2(110, 8) };
			xpCol.AddChild(XpLbl); xpCol.AddChild(XpBar);
			head.AddChild(xpCol);
			PowerBtn = UiSkin.IconBtn("power", I18n.T("Amp on / off"), null, true);
			PowerBtn.Toggled += on => { if (on) app.Audio.StartAudio(); else app.Audio.StopAudio(); };
			head.AddChild(PowerBtn);
			head.AddChild(UiSkin.IconBtn("menu", I18n.T("Menu (Esc)"), () => app.Dialogs.OpenPause()));
			Timeline = new SectionBar { Player = app.Player };
			Timeline.MeasureClicked += n => { app.Judge.ResetRun(); app.Player.SeekMeasure(n); };
			Timeline.LoopSelected += (a, b) =>
			{
				Cfg.Set("loop_a", a, false); Cfg.Set("loop_b", b, false); Cfg.Set("loop_on", true); ApplyOpts(); app.Judge.ResetRun();
			};
			Timeline.LoopCleared += () => { Cfg.Set("loop_on", false); ApplyOpts(); app.Judge.ResetRun(); };
			top.AddChild(Timeline);
			// warning strip
			WarnRow = new PanelContainer { Visible = false };
			((PanelContainer)WarnRow).AddThemeStyleboxOverride("panel", UiSkin.Box(new Color(0.35f, 0.2f, 0.02f, 0.92f), UiSkin.Orange, 10, 1));
			var wr = new HBoxContainer(); wr.AddThemeConstantOverride("separation", 12);
			WarnLbl = UiSkin.Lbl("", 14, UiSkin.Text); WarnLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill; WarnLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
			WarnBtn = UiSkin.Btn("", () => _warnAction?.Invoke());
			wr.AddChild(WarnLbl); wr.AddChild(WarnBtn);
			WarnRow.AddChild(wr);
			top.AddChild(WarnRow);

			// ---------- left: chord panel
			ChordPanelView = new ChordPanel { Player = app.Player, MouseFilter = MouseFilterEnum.Ignore };
			ChordPanelView.SetAnchorsAndOffsetsPreset(LayoutPreset.TopLeft);
			ChordPanelView.OffsetLeft = 12; ChordPanelView.OffsetTop = 158; ChordPanelView.OffsetRight = 12 + 210; ChordPanelView.OffsetBottom = 158 + 330;
			AddChild(ChordPanelView);

			// ---------- bottom: controls
			var bottom = new PanelContainer { MouseFilter = MouseFilterEnum.Stop };
			bottom.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomWide);
			bottom.OffsetLeft = 12; bottom.OffsetRight = -12; bottom.OffsetBottom = -10; bottom.GrowVertical = GrowDirection.Begin;
			bottom.AddThemeStyleboxOverride("panel", UiSkin.Box(new Color(0.04f, 0.06f, 0.13f, 0.9f), UiSkin.Border, 16, 1, new Vector4(14, 8, 14, 8)));
			AddChild(bottom);
			_bottom = bottom;
			var bcol = new VBoxContainer(); bcol.AddThemeConstantOverride("separation", 6);
			bottom.AddChild(bcol);
			Spectro = new SpectroView { CustomMinimumSize = new Vector2(0, 64), Visible = false };
			Spectro.SensDb = Cfg.GetD("sens", -85.0);
			bcol.AddChild(Spectro);
			// row 1: transport
			var r1 = UiSkin.Row();
			r1.AddChild(UiSkin.IconBtn("skip", I18n.T("Back to the start"), StopSong));
			PlayBtn = UiSkin.IconBtn("play", I18n.T("Play / pause (Space)"), TogglePlay, false, 56, 40);
			r1.AddChild(PlayBtn);
			r1.AddChild(UiSkin.Lbl(I18n.T("Bar"), 13, UiSkin.Dim));
			MeasSpin = new SpinBox { MinValue = 1, MaxValue = 1, Value = 1, CustomMinimumSize = new Vector2(86, 0) };
			MeasSpin.ValueChanged += v => { app.Judge.ResetRun(); app.Player.SeekMeasure((int)v); };
			r1.AddChild(MeasSpin);
			InfoLbl = UiSkin.Lbl("", 13, UiSkin.Dim); InfoLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill; InfoLbl.ClipText = true; InfoLbl.CustomMinimumSize = new Vector2(60, 0);
			r1.AddChild(InfoLbl);
			r1.AddChild(ModeBox);
			r1.AddChild(UiSkin.Lbl(I18n.T("Speed"), 13, UiSkin.Dim));
			SpeedSlider = UiSkin.Slider(30, 120, Cfg.GetD("speed", 100), 5, 170);
			SpeedSlider.ValueChanged += v => { Cfg.Set("speed", v); ApplyOpts(); };
			r1.AddChild(SpeedSlider);
			SpeedLbl = UiSkin.Lbl("100 %", 13, UiSkin.Text); SpeedLbl.CustomMinimumSize = new Vector2(50, 0);
			r1.AddChild(SpeedLbl);
			bcol.AddChild(r1);
			// row 2: display toggles, mixer, level meter
			var r2 = UiSkin.Row();
			foreach (var (key, label) in new[] { ("arrows", "Arrows"), ("strum", "Strum"), ("chords", "Chords"), ("fingers", "Fingers") })
				r2.AddChild(BindCheck(key, I18n.T(label), true, null));
			r2.AddChild(UiSkin.Spacer());
			var mixer = new (string label, string chk, string vol, double def, Action<double> apply)[]
			{
				("Metro", "metronome", "metro_vol", 0.7, v => app.Synth.SetClickVolume(v)),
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
				r2.AddChild(box);
				if (m.label == "Audio") { BackingCol = box; box.Visible = false; }
			}
			Meter = new MeterBar { Eng = app.Eng, CustomMinimumSize = new Vector2(180, 22), TooltipText = I18n.T("click: show spectrogram"), MouseFilter = MouseFilterEnum.Stop };
			Meter.GuiInput += e => { if (e is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left) SetStrip(!Spectro.Visible); };
			r2.AddChild(Meter);
			bcol.AddChild(r2);
		}

		CheckBox BindCheck(string key, string label, bool def, Action<bool> after)
		{
			var c = new CheckBox { Text = label, ButtonPressed = Cfg.GetB(key, def), FocusMode = FocusModeEnum.None };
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
			p.WaitMode = ModeBox.Selected == 1;
			if (Cfg.GetB("loop_on", false)) p.SetLoop(Cfg.GetI("loop_a", 1), Cfg.GetI("loop_b", 4)); else p.SetLoop(-1, -1);
			var h = app.Highway;
			h.Arrows = Cfg.GetB("arrows", true); h.Strum = Cfg.GetB("strum", true); h.ShowChords = Cfg.GetB("chords", true); h.Fingers = Cfg.GetB("fingers", true);
			h.Colors = Cfg.GetS("colors", "a"); h.ThickTop = Cfg.GetB("thick_top", true); h.Zoom = Cfg.GetD("zoom", 1.0);
			SpeedLbl.Text = $"{(int)SpeedSlider.Value} %";
			Timeline?.QueueRedraw();
		}

		/// <summary>While a song is playing and the mouse is still, the controls fade out so only the highway, the bar strip and the score remain.</summary>
		public void SetImmersive(bool on)
		{
			if (on == _immersive || _head == null) return;
			_immersive = on;
			Input.MouseMode = on ? Input.MouseModeEnum.Hidden : Input.MouseModeEnum.Visible;
			_fade?.Kill();
			_fade = CreateTween().SetParallel();
			float a = on ? 0f : 1f; double t = on ? 0.6 : 0.15;
			_fade.TweenProperty(_head, "modulate:a", a, t);
			_fade.TweenProperty(_bottom, "modulate:a", a, t);
		}

		public override void _Input(InputEvent e)
		{
			if (!IsVisibleInTree()) return;
			if (e is InputEventMouseMotion mm && mm.Relative.LengthSquared() > 0) { _lastMouse = Time.GetTicksMsec() / 1000.0; SetImmersive(false); }
			else if (e is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex is MouseButton.Left or MouseButton.Right)
			{
				_lastMouse = Time.GetTicksMsec() / 1000.0;
				// the first click only brings the controls back, so it cannot hit a button you could not see
				if (_immersive) { SetImmersive(false); GetViewport().SetInputAsHandled(); }
			}
		}

		public void SetStrip(bool on) { Spectro.Visible = on; }

		public void TogglePlay()
		{
			var p = app.Player;
			if (p.Track == null) return;
			if (p.Playing) { p.Pause(); return; }
			if (!app.Eng.Running) app.Audio.StartAudio();
			if (p.Finished) app.Judge.ResetRun();
			p.Play(true);
		}

		void StopSong() { app.Player.Stop(); app.Judge.ResetRun(); }

		void ScrubBegin() { app.Judge.WasPlaying = app.Player.Playing; app.Player.Pause(); app.Judge.ResetRun(); app.Highway.BeginDrag(); }
		void ScrubTo(double tick) { app.Player.SeekTick(tick); Timeline.QueueRedraw(); }
		void ScrubEnd()
		{
			app.Highway.EndDrag();
			if (app.Judge.WasPlaying && app.Player.Track != null) app.Player.Play(false);
			app.Judge.WasPlaying = false;
		}

		public void UpdateHud()
		{
			if (TitleLbl == null) return;
			var s = app.Song;
			TitleLbl.Text = s != null ? (s.Artist != "" ? $"{s.Title} — {s.Artist}" : s.Title) : I18n.T("No song: press “Search”");
			long xp = Cfg.Xp;
			var lv = Cfg.LevelOf(xp);
			XpLbl.Text = I18n.F("Level %d · %d XP", lv.lvl, xp);
			XpBar.MaxValue = lv.hi - lv.lo; XpBar.Value = xp - lv.lo;
			var e = app.ProgressKey != "" ? Cfg.ProgEntry(app.ProgressKey) : null;
			if (e != null && Cfg.EI(e, "plays") > 0)
			{
				int st = Cfg.EI(e, "stars");
				BestLbl.Text = I18n.F("Your best: %s%s %d %% · %d pts · %d plays", new string('★', st), new string('☆', 3 - st), Cfg.EI(e, "best_acc"), Cfg.EI(e, "best_score"), Cfg.EI(e, "plays"));
			}
			else BestLbl.Text = "";
		}

		public void Flash() { if (app.Highway != null) app.Highway.FlashUntil = Time.GetTicksMsec() / 1000.0 + 0.35; }
		public void CelebrateChord(int idx) => ChordPanelView?.Celebrate(idx);
		public void RefreshTimeline() => Timeline?.QueueRedraw();

		public void SetWarning(List<string> texts, string btnText, Action btnAction, bool good = false)
		{
			((PanelContainer)WarnRow).AddThemeStyleboxOverride("panel", good ? UiSkin.Box(new Color(0.03f, 0.25f, 0.1f, 0.92f), UiSkin.Green, 10, 1) : UiSkin.Box(new Color(0.35f, 0.2f, 0.02f, 0.92f), UiSkin.Orange, 10, 1));
			WarnRow.Visible = texts.Count > 0;
			WarnRow.SizeFlagsHorizontal = good ? SizeFlags.ShrinkBegin : SizeFlags.Fill;   // the "all good" note is a small pill that does not cover the score
			WarnLbl.AutowrapMode = good ? TextServer.AutowrapMode.Off : TextServer.AutowrapMode.WordSmart;
			WarnLbl.Text = string.Join("\n", texts);
			WarnBtn.Visible = btnText != "";
			WarnBtn.Text = btnText;
			_warnAction = btnAction;
		}

		/// <summary>Per-frame refresh of the widgets (called by Main).</summary>
		public void Tick(int frame)
		{
			var p = app.Player;
			string ico = p.Playing ? "pause" : "play";
			if (ico != _playIcon) { _playIcon = ico; PlayBtn.Icon = UiSkin.Icon(ico); }
			Hud.QueueRedraw();
			SetImmersive(p.Playing && !app.Dialogs.AnyOpen && Cfg.GetB("immersive", true) && Time.GetTicksMsec() / 1000.0 - _lastMouse > 2.5);
			if (p.Playing || frame % 6 == 0) Timeline.QueueRedraw();
			if (frame % 3 == 0)
			{
				ChordPanelView.Refresh();
				ChordPanelView.Visible = ChordPanelView.HasItems;
				if (p.Track != null)
				{
					var tr = app.Shown;
					var m = tr.Measures[0];
					foreach (var mm in tr.Measures) if (mm.Start <= p.Pos) m = mm;
					if ((int)MeasSpin.Value != m.Number && !MeasSpin.GetLineEdit().HasFocus()) MeasSpin.SetValueNoSignal(m.Number);
					InfoLbl.Text = I18n.F("Bar %d of %d · %.0f bpm%s", m.Number, tr.Measures.Count, app.Song.BpmAt(p.Pos) * p.Speed,
						tr.AdaptNote != "" ? "   ⚠ " + I18n.Data(tr.AdaptNote) : "");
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
