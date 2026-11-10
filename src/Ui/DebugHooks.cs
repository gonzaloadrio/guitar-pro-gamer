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
        public string StartScreen; int _simIdx;

        public DebugHooks(Main a)
        {
            app = a;
            foreach (var arg in OS.GetCmdlineUserArgs())
            {
                if (arg.StartsWith("--shot=")) _shot = arg[7..];
                else if (arg.StartsWith("--frames=")) _frames = int.Parse(arg[9..]);
                else if (arg.StartsWith("--screen=")) StartScreen = arg[9..];
                else if (arg.StartsWith("--song=")) app.Songs.LoadSongFile(arg[7..]);
                else if (arg.StartsWith("--mode=")) { Cfg.Set("mode", int.Parse(arg[7..]), false); app.Game.ModeBox.Select(int.Parse(arg[7..])); app.Game.ApplyOpts(); }
                else if (arg.StartsWith("--dlg=")) _dlg = arg[6..];
                else if (arg.StartsWith("--measure=")) _measure = int.Parse(arg[10..]);
                else if (arg.StartsWith("--event=")) _event = int.Parse(arg[8..]);
                else if (arg.StartsWith("--back=")) _back = double.Parse(arg[7..]);
                else if (arg == "--result") _result = true;
                else if (arg.StartsWith("--simsong=")) _simSong = arg[10..];
                else if (arg == "--simaudio") _simAudio = true;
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
                app.Game.ModeBox.Select(_wait ? 1 : 2); app.Game.ApplyOpts();
                app.Eng.SetProcess(false); app.Eng.Running = true;
                app.Judge.ResetRun(); pl.SeekMeasure(1); pl.Play(false);
                _simStarted = true; _last = SongPlayer.NowS();
                return;
            }
            if (!_simStarted) return;
            double now = SongPlayer.NowS();
            int n = (int)((now - _last) * 48000.0); _last = now;
            var tr = pl.Track;
            if (_wait)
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

        public void Tick(int frame)
        {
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
            if (frame == 6 && _measure > 0 && app.Player.Track != null) app.Player.SeekMeasure(_measure);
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
