using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace GuitarProGamer
{
    /// <summary>Command-line helpers for automated checks (after "--"): --shot=file.png --frames=N --screen=menu|lib|game --song=path
    /// --mode=0|1|2 --dlg=amp|tuner|trainer|settings|options|pause|conv --measure=N --sim --lang=en|es</summary>
    public class DebugHooks
    {
        readonly Main app;
        string _shot = ""; int _frames = 40; string _dlg = ""; bool _sim; int _measure = -1; bool _auto; int _event = -1; bool _result, _simAudio, _wait; string _simSong = "res://canciones/01_oda_a_la_alegria.gp5"; double _waitSince = -1; int _waitIdx = -1;
        // simulated student with synthetic audio (port of tests/sim_game.gd)
        readonly List<(double[] f, int n0)> _tones = new(); readonly HashSet<int> _played = new(); double _last; bool _simStarted; int _finishedAt = -1; readonly HashSet<int> _printed = new();
        static readonly Dictionary<int, (double dt, int semis, double cents)?> Plan = new() { [10] = (-0.090, 0, 0.0), [11] = (0.150, 0, 0.0), [12] = (0.0, 2, 0.0), [13] = null, [14] = (0.0, 0, -35.0) }; double _back = 300;
        bool timingTest;
        readonly double[] timingPlan = { 0, -.14, .15, .45 };
        public bool SimulatingInput => _simAudio;
        public string StartScreen; int _simIdx;

        public DebugHooks(Main a)
        {
            app = a;
            foreach (var arg in OS.GetCmdlineUserArgs())
            {
                if (arg == "--audio-check" && OS.GetEnvironment("GPG_TEST") == "1")
                {
                    audioCheck = true;
                    app.Eng.Muted = true;
                    StartScreen = "menu";
                }
                else if (arg == "--practice-test" && OS.GetEnvironment("GPG_TEST") == "1") { practiceTest = true; StartScreen = "game"; }
                else if (arg == "--library-test" && OS.GetEnvironment("GPG_TEST") == "1") { libraryTest = true; StartScreen = "menu"; }
                else if (arg.StartsWith("--shot=")) _shot = arg[7..];
                else if (arg.StartsWith("--frames=")) _frames = int.Parse(arg[9..]);
                else if (arg.StartsWith("--screen=")) StartScreen = arg[9..];
                else if (arg.StartsWith("--song=")) app.Songs.LoadSongFile(arg[7..]);
                else if (arg.StartsWith("--mode=")) { Cfg.Set("mode", int.Parse(arg[7..]), false); app.Game.SelectMode(int.Parse(arg[7..])); app.Game.ApplyOpts(); }
                else if (arg.StartsWith("--dlg=")) _dlg = arg[6..];
                else if (arg.StartsWith("--measure=")) _measure = int.Parse(arg[10..]);
                else if (arg.StartsWith("--event=")) _event = int.Parse(arg[8..]);
                else if (arg.StartsWith("--back=")) _back = double.Parse(arg[7..]);
                else if (arg == "--result") _result = true;
                else if (arg.StartsWith("--simsong=")) _simSong = arg[10..];
                else if (arg == "--simaudio") _simAudio = true;
                else if (arg == "--timing-test" && OS.GetEnvironment("GPG_TEST") == "1")
                {
                    timingTest = _simAudio = _wait = true;
                    StartScreen = "game";
                    _simSong = "res://canciones/00_cuerdas_al_aire.gp5";
                }
                else if (arg == "--simwait") { _simAudio = true; _wait = true; }
                else if (arg == "--sim") _sim = true;
                else if (arg == "--autoplay") _auto = true;
            }
            if (_shot != "" || _sim) StartScreen ??= "game";
        }

        void SimAudio(int frame)
        {
            var pl = app.Player;
            if (frame == 5)
            {
                Cfg.Set("latency_ms", 0.0, false); Cfg.Set("metronome", false, false); Cfg.Set("guide", false, false);
                app.Game.Check("metronome").ButtonPressed = false; app.Game.Check("guide").ButtonPressed = false;
                app.Songs.LoadSongFile(_simSong);
                app.Game.SelectMode(_wait ? 1 : 2); app.Game.ApplyOpts();
                app.Eng.SetProcess(false); app.Eng.Running = true;
                app.Judge.ResetRun(); pl.SeekMeasure(1); pl.Play(false);
                _simStarted = true; _last = SongPlayer.NowS();
                return;
            }
            if (!_simStarted) return;
            double now = SongPlayer.NowS();
            int n = (int)((now - _last) * 48000.0); _last = now;
            var tr = pl.Track;
            if (timingTest)
            {
                int count = app.Sess.Completed;
                if ((pl.Holding && count < 3) || frame > 2000)
                {
                    GD.PushError($"Unexpected hold or timeout at target {count}");
                    app.GetTree().Quit(1);
                    return;
                }
                if (count == timingPlan.Length)
                {
                    var offsets = app.Sess.Results.OrderBy(pair => pair.Key).Select(pair => pair.Value.Dt).ToArray();
                    bool ok = offsets.Zip(timingPlan).All(pair => pair.First.HasValue && Math.Abs(pair.First.Value - pair.Second * 1000) < 60);
                    GD.Print($"[timing] {(ok ? "OK" : "FAIL")} offsets (ms): {string.Join(", ", offsets)}");
                    app.GetTree().Quit(ok ? 0 : 1);
                    return;
                }
                var target = pl.CurrentEvent();
                if (target != null && pl.HasSync && target.Playable().Count > 0 &&
                    (pl.Waiting ? now - pl.ArmedTime : (pl.Pos - target.Tick) / pl.SyncTps) >= timingPlan[count] &&
                    _played.Add(pl.Ei))
                {
                    if (count == 3 && !pl.Holding) { GD.PushError("Missing target did not pause playback"); app.GetTree().Quit(1); return; }
                    _tones.Add((target.Playable().Select(nt => Chords.MidiFreq(nt.Midi)).ToArray(), 0));
                }
            }
            else if (_wait)
            {
                // Learn mode: when the song waits for a note, the student plays it ~0.3 s later
                if (pl.Waiting && pl.Ei != _waitIdx) { _waitIdx = pl.Ei; _waitSince = now; }
                if (pl.Waiting && _waitSince > 0 && now - _waitSince > 0.3 && !_played.Contains(pl.Ei))
                {
                    _played.Add(pl.Ei);
                    var e = pl.Track.Events[pl.Ei];
                    _tones.Add((e.Playable().Select(nt => Chords.MidiFreq(nt.Midi)).ToArray(), 0));
                }
            }
            else if (pl.Playing && pl.HasSync)
            {
                double tps = pl.SyncTps;
                for (int i = 0; i < tr.Events.Count; i++)
                {
                    var e = tr.Events[i];
                    if (_played.Contains(i) || e.Playable().Count == 0) continue;
                    var cfg = Plan.TryGetValue(i, out var c) ? c : (0.012, 0, 0.0);
                    if (cfg == null) { _played.Add(i); continue; }
                    if (pl.Pos >= e.Tick + cfg.Value.dt * tps)
                    {
                        _played.Add(i);
                        _tones.Add((e.Playable().Select(nt => Chords.MidiFreq(nt.Midi + cfg.Value.semis) * Math.Pow(2.0, cfg.Value.cents / 1200.0)).ToArray(), 0));
                    }
                    else if (e.Tick > pl.Pos + 2000.0) break;
                }
            }
            var fr = new Vector2[n];
            for (int i = 0; i < n; i++)
            {
                double s = 0;
                foreach (var t in _tones)
                {
                    double tt = (t.n0 + i) / 48000.0, env = Math.Exp(-tt / 0.25);
                    if (env < 0.01) continue;
                    foreach (var f in t.f) for (int k = 0; k < 4; k++) s += 0.1 * Math.Pow(0.5, k) * Math.Sin(2 * Math.PI * f * (k + 1) * tt) * env;
                }
                fr[i] = new Vector2((float)s, (float)s);
            }
            for (int i = 0; i < _tones.Count; i++) _tones[i] = (_tones[i].f, _tones[i].n0 + n);
            _tones.RemoveAll(t => t.n0 >= 48000);
            app.Eng.PushInput(fr);
            foreach (var kv in app.Sess.Results)
                if (_printed.Add(kv.Key)) GD.Print($"note {kv.Key}: {kv.Value.Grade} dt={kv.Value.Dt:F1} cents={kv.Value.Cents:F1}");
            if (pl.Finished && _finishedAt < 0) _finishedAt = frame;
            if (_finishedAt > 0 && frame > _finishedAt + 3)
            {
                var sm = app.Sess.Summary;
                var e = Cfg.ProgEntry(app.ProgressKey);
                GD.Print($"SUMMARY: {(sm == null ? "none (see result screen)" : $"acc={sm.Acc:F1} stars={sm.Stars} score={sm.Score} combo={sm.MaxCombo}")}");
                GD.Print($"progress: {e?.ToJsonString()}");
                app.GetTree().Quit();
            }
            if (frame > 9000) { GD.Print($"TIMEOUT playing={pl.Playing} pos={pl.Pos} results={app.Sess.Results.Count}"); app.GetTree().Quit(); }
        }

        static void Dump(Node n, int depth)
        {
            if (n is Control c && c.Visible && depth < 7)
                GD.Print($"[dump] {new string(' ', depth * 2)}{c.GetType().Name} {c.Name} pos={c.GlobalPosition} size={c.Size}");
            foreach (var ch in n.GetChildren()) if (ch is Control cc && cc.Visible || ch is not Control) Dump(ch, depth + 1);
        }

        // Exercise the real pause and result buttons without requiring audio hardware.
        bool practiceTest;
        void PracticeTest(int frame)
        {
            var p = app.Player;
            void Require(bool ok, string step)
            {
                if (!ok) throw new InvalidOperationException(step);
                GD.Print($"[practice] OK {step}");
            }
            switch (frame)
            {
                case 5:
                    app.Game.SelectMode(1);
                    app.Game.SetLoop(2, 3);
                    app.Game.Restart();
                    Require(p.Playing && p.HasLoop && p.Pos == p.Loop.a, "start at selected bar");
                    app.Dialogs.OpenPause();
                    Require(!p.Playing, "pause");
                    break;
                case 7:
                    GuitarNav.Navigate(app.Dialogs.Pause, GuitarNav.Move.Enter);
                    Require(p.Playing && !app.Dialogs.Pause.Visible, "resume using guitar command");
                    p.SeekMeasure(3);
                    app.Dialogs.OpenPause();
                    break;
                case 9:
                    GuitarNav.Navigate(app.Dialogs.Pause, GuitarNav.Move.Next);
                    GuitarNav.Navigate(app.Dialogs.Pause, GuitarNav.Move.Next);
                    GuitarNav.Navigate(app.Dialogs.Pause, GuitarNav.Move.Enter);
                    Require(p.Playing && p.Pos == p.Loop.a, "restart honors loop");
                    if (!app.Song.HasAudio)
                    {
                        // Allow the bundled lesson to exercise the audio player without a recording.
                        app.Song.AudioPath = ProjectSettings.GlobalizePath("user://practice-test.wav");
                        using var silence = new AudioStreamWav { MixRate = 8000, Data = new byte[32000] };
                        silence.SaveToWav(app.Song.AudioPath);
                        app.Song.BeatTimes = new[] { 0.0, .5 };
                    }
                    app.Audio.UpdateBacking();
                    Require(app.Audio.Backing.Playing, "learn plays backing between targets");
                    p.Waiting = true;
                    p.ArmedTime = SongPlayer.NowS();
                    p.CheckDeadline(p.ArmedTime + .15, 0, 0);
                    app.Audio.UpdateBacking();
                    Require(app.Audio.Backing.Playing, "backing continues through learn grace period");
                    p.CheckDeadline(p.ArmedTime + .25, 0, 0);
                    app.Audio.UpdateBacking();
                    Require(!app.Audio.Backing.Playing, "waiting silences backing");
                    app.Game.Tick(frame);
                    Require(app.Game.Immersive && !app.Game.PlayBtn.IsVisibleInTree() &&
                        !app.Game.Timeline.IsVisibleInTree() && !app.Game.ChordPanelView.IsVisibleInTree(), "hide controls while awaiting a note");
                    app.Game._Input(new InputEventMouseMotion { Relative = new Vector2(6, 1) });
                    Require(app.Game.Immersive, "mouse motion keeps controls hidden");
                    app._Input(new InputEventKey { Pressed = true, Keycode = Key.Space });
                    app.Game.Tick(frame);
                    Require(!p.Playing && app.Game.PlayBtn.IsVisibleInTree() && app.Game.Timeline.IsVisibleInTree(), "space restores controls");
                    app._Input(new InputEventKey { Pressed = true, Keycode = Key.Pause });
                    app.Game.Tick(frame);
                    Require(p.Playing && p.Waiting && app.Game.Immersive, "pause key resumes the same target");
                    int i = p.Ei;
                    app.Game.Skip();
                    Require(!p.Waiting && app.Sess.Results[i].Grade == "miss", "skip one target");
                    app.Audio.UpdateBacking();
                    Require(app.Audio.Backing.Playing &&
                        Math.Abs(app.Audio.Backing.GetPlaybackPosition() - app.Song.AudioTimeAt(p.Pos)) < .1, "resume backing at target time");
                    app.Game.ClearLoop();
                    app.Game.SelectMode(2);
                    p.Stop();
                    app.Judge.ResetRun();
                    app.Sess.Add(0, "perfect");
                    app.Judge.FinalizePass();
                    Require(app.Result.Visible, "show summary");
                    break;
                case 11:
                    GuitarNav.Navigate(app.Result, GuitarNav.Move.Enter);
                    Require(!app.Result.Visible && p.Playing && p.HasLoop && p.WaitMode, "practice the suggested range");
                    app.GetTree().Quit();
                    break;
            }
        }

        bool libraryTest;
        void LibraryTest(int frame)
        {
            void Require(bool ok, string step)
            {
                if (!ok) throw new InvalidOperationException(step);
                GD.Print($"[library] OK {step}");
            }
            switch (frame)
            {
                case 6:
                    app.Menu.GuitarMove(GuitarNav.Move.Enter);
                    Require(app.Screen == "game" && app.Mode == 1 && app.Player.Playing && app.Song.Path.EndsWith("00_cuerdas_al_aire.gp5"), "first lesson");
                    app.ShowScreen("menu");
                    break;
                case 9:
                    app.Menu.GuitarMove(GuitarNav.Move.Enter);
                    Require(app.Screen == "game" && app.Player.Playing, "resume");
                    app.ShowScreen("menu");
                    break;
                case 12:
                    app.Menu.GuitarMove(GuitarNav.Move.Next);
                    app.Menu.GuitarMove(GuitarNav.Move.Enter);
                    Require(app.Screen == "lib", "open library");
                    break;
                case 14:
                    // Rebuild several times before Godot can run deferred scroll callbacks.
                    var tabs = app.Lib.FindChildren("*", "Button", true, false).OfType<Button>().ToList();
                    foreach (string key in new[] { "Recent", "Favorites", "Start here", "All" })
                    {
                        var tab = tabs.First(b => b.Text == I18n.T(key) && b.ButtonGroup != null);
                        tab.ButtonPressed = true;
                        tab.EmitSignal(Button.SignalName.Pressed);
                    }
                    break;
                case 16:
                    var list = app.Lib.FindChildren("*", "Tree", true, false).OfType<Tree>().First();
                    var first = list.GetSelected();
                    Require(first != null && GodotObject.IsInstanceValid(first), "rapid tab changes keep a live selection");
                    app.Lib.GuitarMove(GuitarNav.Move.Next);
                    Require(list.GetSelected() != first, "change selection");
                    app.Lib.GuitarMove(GuitarNav.Move.Prev);
                    Require(list.GetSelected() == first, "previous song");
                    var search = app.Lib.FindChildren("*", "LineEdit", true, false).OfType<LineEdit>().First(l => l.IsVisibleInTree());
                    search.Text = "oda alegria";
                    search.EmitSignal(LineEdit.SignalName.TextSubmitted, search.Text);
                    Require(app.Screen == "game" && app.Song.Path.EndsWith("01_oda_a_la_alegria.gp5"), "search and play without accents");
                    app.GetTree().Quit();
                    break;
            }
        }

        bool audioCheck;
        int _audioPass;
        double _audioStop;

        // A live hardware check. Report levels only, with the amp muted throughout.
        void CheckAudio()
        {
            double now = Time.GetTicksMsec() / 1000.0;
            if (_audioPass == 2)
            {
                if (now >= _audioStop) app.GetTree().Quit();
                return;
            }
            if ((!app.Eng.Running || now - app.Eng.StartedAt < 2.4) && now < 12) return;
            bool ok = app.Eng.Running && !app.Eng.Connecting && !app.Eng.WrongInput && app.Eng.AbsMaxIn > 0;
            GD.Print($"[audio-test] pass={_audioPass+1} ok={ok} samples={app.Eng.FramesIn} peak={app.Eng.AbsMaxIn:F6}");
            if (!ok) { app.GetTree().Quit(1); return; }
            if (++_audioPass == 1) app.Audio.RestartAudio();
            else { app.Audio.StopAudio(); _audioStop = now + .3; }
        }

        public void Tick(int frame)
        {
            if (audioCheck) { CheckAudio(); return; }
            if (libraryTest)
            {
                try { LibraryTest(frame); }
                catch (Exception ex) { GD.PushError(ex.ToString()); app.GetTree().Quit(1); }
                return;
            }
            if (practiceTest)
            {
                try { PracticeTest(frame); }
                catch (Exception ex) { GD.PushError(ex.ToString()); app.GetTree().Quit(1); }
                return;
            }
            if (frame == 4 && StartScreen == "edit") app.Editor.OpenCurrent("menu");
            if (StartScreen == "edit" && OS.GetCmdlineUserArgs().Contains("--editkeys"))
            {
                // types on the tablature like a user would: 3 on the 1st string, a 12 on the next cell, moves it up a string, then undoes nothing
                void K(Key k, bool shift = false) { Input.ParseInputEvent(new InputEventKey { Keycode = k, Pressed = true, ShiftPressed = shift }); Input.ParseInputEvent(new InputEventKey { Keycode = k, Pressed = false }); }
                switch (frame)
                {
                    case 20: K(Key.Key3); break;
                    case 24: K(Key.Right); break;
                    case 28: K(Key.Key1); break;
                    case 30: K(Key.Key2); break;
                    case 34: K(Key.Up, true); break;
                    case 38: K(Key.Right); K(Key.Right); K(Key.Key7); break;
                    case 42: K(Key.X); break;
                    case 50: GD.Print($"[editkeys] events={app.Editor.Tr.Events.Count} dirty={app.Editor.Dirty} cur={app.Editor.CurTick}/{app.Editor.CurString} " + string.Join(" ", app.Editor.Tr.Events.Take(4).Select(e => e.Tick + ":" + string.Join(",", e.Notes.Select(n => $"{n.String}-{n.Fret}{(n.Kind == NoteKind.Dead ? "x" : "")}"))))); break;
                }
            }
            if (_dlg != "" && frame == 5)
            {
                var d = app.Dialogs;
                ModalWindow w = _dlg switch { "amp" => d.Amp, "tuner" => d.Tuner, "trainer" => d.Trainer, "settings" => d.Settings, "options" => d.Options, "pause" => d.Pause, "conv" => d.Conv, "search" => d.Search, "audio" => d.AudioSync, _ => null };
                w?.Open();
            }
            if (frame == 6 && OS.GetCmdlineUserArgs().Contains("--dump")) Dump(app.UiRoot, 0);
            if (frame == 6 && _measure > 0 && app.Player.Track != null) { app.Player.SeekMeasure(_measure); if (app.Menu.Visible) app.Menu.Refresh(); }
            if (frame == 7 && _event >= 0 && app.Player.Track != null) app.Player.SeekTick(app.Player.Track.Events[_event].Tick - _back);
            if (frame == 9 && _result)
            {
                var rs = new RunSummary { Acc = 93.4, Stars = 3, Score = 14250, MaxCombo = 42, Counts = new() { ["perfect"] = 30, ["good"] = 10, ["ok"] = 3, ["wrong"] = 1, ["miss"] = 2 }, Record = true, LevelUp = 2,
                    Title = "Oda a la alegría", Artist = "Beethoven", Track = "Guitarra", PrevAcc = 80, XpBefore = 1800, XpAfter = 16050, Lvl = 3, LvlLo = 8000, LvlHi = 18000, Full = true };
                for (int i = 1; i <= 24; i++) rs.Meas.Add((i, i % 7 == 0 ? 55 : i % 5 == 0 ? -1 : i % 3 == 0 ? 78 : 96));
                app.ShowResult(rs);
            }
            if (frame == 8 && _auto && app.Player.Track != null) { app.Player.Play(false); }
            // simulated student: grades the notes as they arrive (to see the effects without a guitar)
            if (_sim && app.Player.Playing && app.Player.Track != null)
            {
                var tr = app.Player.Track; var evs = tr.Events;
                while (_simIdx < evs.Count && evs[_simIdx].Tick < app.Player.Pos)
                {
                    if (evs[_simIdx].Playable().Count > 0)
                    {
                        string g = _simIdx % 9 == 4 ? "miss" : _simIdx % 5 == 2 ? "good" : _simIdx % 7 == 3 ? "wrong" : "perfect";
                        app.Sess.Add(_simIdx, g, 8.0);
                        app.Game.Flash();
                    }
                    _simIdx++;
                }
            }
            if (_sim && frame == 8 && app.Player.Track != null) { _simIdx = app.Player.BisectEvents(app.Player.Pos); app.Player.Play(false); }
            if (_simAudio) SimAudio(frame);
            if (_shot != "" && frame == _frames)
            {
                var img = app.GetViewport().GetTexture().GetImage();
                img.SavePng(_shot);
                GD.Print($"[debug] screenshot saved: {_shot} ({img.GetWidth()}x{img.GetHeight()})");
                app.GetTree().Quit();
            }
        }
    }
}
