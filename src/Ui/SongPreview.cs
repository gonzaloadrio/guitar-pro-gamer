using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Godot;

namespace GuitarProGamer
{
    /// <summary>A library audition owns its clock, renderer and voices. It never opens a game tab.</summary>
    internal partial class SongPreview : VBoxContainer
    {
        readonly Main _app;
        readonly string _path;
        readonly int _index;
        readonly CancellationTokenSource _cancel = new();
        Task<(SSong song, STrack track, AudioStream audio)> _loading;
        readonly GameSession _simulation = new();
        readonly SongPlayer _clock = new() { Metronome = false, CountInBars = 0 };
        readonly AudioStreamPlayer _backing = new();
        readonly Dictionary<int, AudioStreamPlayer> _voices = new();
        readonly Label _message, _note, _section;
        readonly MenuButton _bar;
        readonly HSlider _seek;
        readonly Button _pause;
        readonly TextureRect _screen;
        readonly HBoxContainer _controls;
        bool _resumeDrag;
        int _intro, _lastBar = -1, _lastEvent = -1;

        public SongPreview(Main app, string path, int index)
        {
            _app = app;
            _path = path;
            _index = index;
            SizeFlagsVertical = SizeFlags.ExpandFill;
            AddThemeConstantOverride("separation", 5);
            _message = UiSkin.Lbl(I18n.T("Loading preview…"), 16, Stage.Mint, HorizontalAlignment.Center);
            _message.SizeFlagsVertical = SizeFlags.ExpandFill;
            _message.VerticalAlignment = VerticalAlignment.Center;
            _message.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            AddChild(_message);
            _screen = new TextureRect
            {
                SizeFlagsVertical = SizeFlags.ExpandFill, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, Visible = false
            };
            AddChild(_screen);
            _note = Stage.Heading("", 24, Stage.Paper);
            _note.Uppercase = false;
            _note.ClipText = true;
            _note.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            _section = UiSkin.Lbl("", 14, Stage.Mint, HorizontalAlignment.Right);
            _section.ClipText = true;
            _section.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            var caption = UiSkin.Row(_note, _section);
            caption.SetAnchorsAndOffsetsPreset(LayoutPreset.TopWide);
            caption.OffsetLeft = 12;
            caption.OffsetRight = -12;
            caption.OffsetTop = 6;
            _screen.AddChild(caption);
            _pause = UiSkin.IconBtn("pause", I18n.T("Pause"), TogglePause, w: 40, h: 34);
            _pause.FocusMode = FocusModeEnum.All;
            _bar = new MenuButton { Flat = true, FocusMode = FocusModeEnum.All, TooltipText = I18n.T("Jump to bar") };
            _bar.AddThemeFontSizeOverride("font_size", 14);
            _bar.AddThemeColorOverride("font_color", Stage.Mint);
            _bar.GetPopup().IdPressed += id => Seek(id);
            _seek = UiSkin.Slider(1, 2, 1, .001, 50);
            _seek.Scrollable = false;
            _seek.GuiInput += input =>
            {
                if (input is not InputEventKey { Pressed: true } key || key.Keycode is not (Key.Left or Key.Right)) return;
                _seek.AcceptEvent();
                Seek(_lastBar + 1 + (key.Keycode == Key.Left ? -1 : 1));
            };
            _seek.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            _seek.TooltipText = I18n.T("Jump to bar");
            _seek.DragStarted += () => { _resumeDrag = _clock.Playing; Pause(); };
            _seek.ValueChanged += Seek;
            _seek.DragEnded += _ => { if (_resumeDrag) Play(); _resumeDrag = false; };
            _controls = UiSkin.Row(_pause, _seek, _bar);
            _controls.Hide();
            AddChild(_controls);
            AddChild(_backing);
            _clock.Guide += Guide;
            int easy = Cfg.GetI("easy", 0);
            var token = _cancel.Token;
            _loading = Task.Run(() => Load(path, index, easy, token), token);
        }

        public bool Matches(string path, int index) => _path == path && _index == index;

        static (SSong, STrack, AudioStream) Load(string path, int index, int easy, CancellationToken token)
        {
            var (song, _) = SongLoader.Load(path);
            var track = song?.Tracks.ElementAtOrDefault(index);
            if (track == null || track.Measures.Count == 0 || track.EndTick <= track.Measures[0].Start ||
                track.Measures.Any(m => m.Den <= 0 || m.Length <= 0)) return default;
            token.ThrowIfCancellationRequested();
            var shown = TrackBuilder.SimplifyTrack(track, easy);
            AudioStream stream = null;
            if (!string.IsNullOrEmpty(song.AudioPath) && Godot.FileAccess.FileExists(song.AudioPath))
            {
                if (song.BeatTimes.Length < 2) SongEdit.BuildBeatTimes(song, 0);
                stream = AudioControl.LoadStream(song.AudioPath);
                if (stream?.GetLength() <= 0) stream = null;
            }
            return (song, shown, stream);
        }

        void Start(SSong song, STrack track, AudioStream audio)
        {
            if (track == null) { _message.Text = I18n.T("Could not load preview."); return; }
            var first = track.Events.FirstOrDefault(e => e.Notes.Any(n => n.Playable));
            if (audio == null && first == null)
            {
                _message.Text = I18n.T("No audio or playable notes on this track.");
                return;
            }
            _clock.SetSong(song);
            _clock.SetTrack(track);
            _backing.Stream = audio;
            _backing.VolumeDb = Mathf.LinearToDb((float)Math.Max(.0001, Cfg.GetD("backing_vol", .8)));
            _intro = first?.Tick ?? track.Measures[0].Start;
            _clock.SeekTick(_intro);
            _seek.MaxValue = track.Measures.Count + 1;
            var bars = _bar.GetPopup();
            bars.MaxSize = new Vector2I(340, 320);
            for (int i = 0; i < track.Measures.Count; i++)
            {
                string marker = track.Measures[i].Marker;
                string label = I18n.F("Bar %d", i + 1);
                bars.AddItem(string.IsNullOrWhiteSpace(marker) ? label : label + "  ·  " + marker, i + 1);
                if (!string.IsNullOrWhiteSpace(marker)) bars.SetItemIcon(i, UiSkin.Icon("play"));
            }
            bars.AboutToPopup += () => bars.SetFocusedItem(_lastBar);
            _message.Hide();
            _controls.Show();
            _screen.Show();

            var viewport = new SubViewport { OwnWorld3D = true, Size = new Vector2I(800, 440),
                RenderTargetUpdateMode = SubViewport.UpdateMode.WhenVisible };
            _screen.AddChild(viewport);
            viewport.AddChild(new Highway3D
            {
                Player = _clock, Sess = _simulation, Engine = _app.Eng,
                ThickTop = Cfg.GetB("thick_top", true), Colors = Cfg.GetS("colors", "a"),
                Arrows = false, Strum = false, Fingers = false, Zoom = .52
            });
            _screen.Texture = viewport.GetTexture();
            Play();
        }

        void Guide(SEvent ev)
        {
            foreach (var n in ev.Notes.Where(n => n.Playable))
            {
                if (!_voices.TryGetValue(n.String, out var voice))
                {
                    voice = new AudioStreamPlayer { Bus = "Click", VolumeDb = (float)_app.Synth.VolumeDb };
                    AddChild(voice);
                    _voices[n.String] = voice;
                }
                voice.Stream = _app.Synth.NoteStream(n.Target, n.Bend);
                voice.Play();
            }
        }

        void SyncAudio()
        {
            if (_backing.Stream == null) return;
            double seconds = _clock.Song.AudioTimeAt(_clock.Pos);
            // Some recordings start late or end before the last written bar.
            _clock.GuideOn = seconds < 0 || seconds >= _backing.Stream.GetLength();
            if (_clock.GuideOn) { if (_backing.Playing) _backing.Stop(); return; }
            if (!_backing.Playing) _backing.Play((float)seconds);
            else if (Math.Abs(_backing.GetPlaybackPosition() - seconds) > .15) _backing.Seek((float)seconds);
        }

        public override void _Process(double delta)
        {
            if (_loading?.IsCompleted == true)
            {
                var result = _loading.IsCompletedSuccessfully ? _loading.Result : default;
                _loading = null;
                Start(result.song, result.track, result.audio);
            }
            if (!_clock.Playing) return;
            _clock.Update();
            UpdateBar();
            if (_clock.Finished) Pause();
            else SyncAudio();
        }

        void UpdateBar()
        {
            var measures = _clock.Track.Measures;
            var m = _lastBar >= 0 ? measures[_lastBar] : null;
            if (m == null || _clock.Pos < m.Start || _clock.Pos >= m.Start + m.Length)
            {
                m = SongEdit.MeasureAt(_clock.Track, _clock.Pos);
                _lastBar = measures.IndexOf(m);
                _bar.Text = I18n.F("Bar %d of %d", _lastBar + 1, measures.Count) + "  ▾";
                var marker = measures.Take(_lastBar + 1).LastOrDefault(b => !string.IsNullOrWhiteSpace(b.Marker));
                _section.Text = marker == null ? "100 %" : marker.Marker + "  ·  100 %";
            }
            _seek.SetValueNoSignal(_lastBar + 1 + (_clock.Pos - m.Start) / m.Length);
            // Keep the latest chord legible after it passes the hit plane.
            double visibleTick = _clock.VisualPos(_app.Eng.OutputLatency());
            int index = _clock.BisectEvents(Math.Floor(visibleTick) + 1) - 1;
            if (index == _lastEvent) return;
            _lastEvent = index;
            var ev = index < 0 ? null : _clock.Track.Events[index];
            var notes = ev?.Playable();
            if (_clock.Playing && notes?.Count > 0 && visibleTick - ev.Tick < SongModel.TPQ / 2)
                _simulation.Fx.Add(new FxEvent { Idx = index, Grade = "perfect", T = SongPlayer.NowS() });
            _note.Text = notes?.Count switch
            {
                null or 0 => "",
                1 => Chords.MidiName(notes[0].Midi) + "  ·  " + (notes[0].Fret == 0 ? I18n.T("Open string") : I18n.F("Fret %d", notes[0].Fret)),
                _ => ev.Chord != "" ? ev.Chord : string.Join(" ", notes.Select(n => Chords.NoteName(n.Midi)).Distinct())
            };
        }

        void Seek(double value)
        {
            bool resume = _clock.Playing;
            Pause();
            _simulation.Fx.Clear();
            _clock.SeekMeasure((int)Math.Floor(value));
            UpdateBar();
            if (resume) Play();
        }

        void TogglePause()
        {
            if (_clock.Playing) Pause();
            else Play();
        }

        void Play()
        {
            if (_clock.Finished)
            {
                _simulation.Fx.Clear();
                _clock.SeekTick(_intro);
                _lastEvent = -1;
            }
            _clock.Play(false);
            _pause.Icon = UiSkin.Icon("pause");
            _pause.TooltipText = I18n.T("Pause");
            SyncAudio();
        }

        void Pause()
        {
            _clock.Pause();
            _backing.Stop();
            foreach (var voice in _voices.Values) voice.Stop();
            _pause.Icon = UiSkin.Icon("play");
            _pause.TooltipText = I18n.T(_clock.Finished ? "Replay" : "Resume");
        }

        public override void _ExitTree()
        {
            _cancel.Cancel();
            _cancel.Dispose();
        }

        public void Stop()
        {
            _cancel.Cancel();
            SetProcess(false);
            Pause();
            Hide();
        }
    }
}
