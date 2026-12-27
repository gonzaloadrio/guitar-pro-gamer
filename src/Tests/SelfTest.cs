using System;
using System.Linq;
using Godot;

namespace GuitarProGamer
{
    /// <summary>Headless checks: parsers, DSP and scoring. Run: godot-mono --headless --path . res://scenes/SelfTest.tscn</summary>
    public partial class SelfTest : Node
    {
        int fails;
        void Check(bool ok, string msg) { GD.Print((ok ? "  ok   " : "  FAIL ") + msg); if (!ok) fails++; }

        void LibraryChecks()
        {
            GD.Print("== library arrangements");
            var names = new System.Collections.Generic.List<string> { "Lead · full", "Lead · medium", "Lead · easy", "Bass" };
            var stats = new SongStats();
            stats.Tracks.Add(new TrackStat { Notes = 100, Npm = 300, Difficulty = 4, MaxFret = 17 });
            stats.Tracks.Add(new TrackStat { Notes = 70, Npm = 145, Difficulty = 2, MaxFret = 10 });
            stats.Tracks.Add(new TrackStat { Notes = 60, Npm = 100, Difficulty = 1, MaxFret = 5 });
            stats.Tracks.Add(new TrackStat { Notes = 10, Npm = 20, Difficulty = 1, Adapted = true });
            for (int skill = 0; skill < 3; skill++)
            {
                int expected = 2 - skill;
                Check(LibraryTracks.Choose(names, stats, skill, _ => true) == expected, $"level {skill} selects its arrangement");
                Check(LibraryTracks.Choose(names, null, skill, _ => true) == expected, $"level {skill} before analysis");
            }
            Check(LibraryTracks.Choose(names, stats, 2, LibraryTracks.Starter) == 2, "starter takes priority over skill");
            Check(LibraryTracks.Choose(names, stats, 0, t => t.Npm < 120 && t.MaxFret > 10) == -1, "same track must match all filters");
            stats.Tracks[2].ChordPct = 1;
            Check(LibraryTracks.Choose(names, stats, 0, LibraryTracks.Starter) == -1, "no chords or adapted bass in starter");
            Check(LibraryTracks.SearchText("AC/DC") == LibraryTracks.SearchText("acdc"), "artist punctuation");
        }

        void TuningChecks()
        {
            GD.Print("== guided tuner");
            var guide = new TuningGuide(Chords.KnownTunings[0].midis);
            double time = 0, low = guide.Target;
            void Feed(double hz, int n)
            {
                for (int j = 0; j < n; j++) guide.Read(hz, time += 0.08);
            }
            Feed(low, 6);
            Feed(0, 20);
            Check(guide.Count == 0 && guide.Progress == 0 && guide.Cents == null, "silence cannot confirm a pluck");
            Feed(low, 6);
            time += 1;
            Feed(low, 6);
            Check(guide.Count == 0, "a gap breaks the hold");
            Feed(low * 2, 15);
            Check(guide.Count == 0 && guide.Cents > 1100, "wrong octave is rejected");
            Feed(110, 15);
            Check(guide.Count == 0 && guide.Other == 1, "recognize the fifth string");
            Feed(low * 0.99, 15);
            Check(guide.Count == 0 && guide.Cents < -7, "low note needs tightening");
            Feed(low * 1.01, 15);
            Check(guide.Count == 0 && guide.Cents > 7, "high note needs loosening");
            guide.Select(0);
            for (int i = 0; i < 6; i++)
            {
                double hz = guide.Target;
                var x = new float[4096];
                for (int k = 0; k < x.Length; k++)
                {
                    double phase = Math.Tau * hz * k / 48000;
                    x[k] = (float)(0.5 * Math.Sin(phase) + 0.2 * Math.Sin(2 * phase));
                }
                Feed(Dsp.Yin(x, 48000), 10);
                Check(guide.Count == i + 1 && guide.Done[i], $"confirm string {6-i} from synthetic audio");
            }
            guide.Select(3);
            Check(guide.Count == 5 && !guide.Done[3], "recheck just one string");
            Feed(guide.Target, 10);
            Check(guide.Count == 6, "finish after rechecking");
            var drop = new TuningGuide(Chords.KnownTunings[3].midis);
            Check(Math.Abs(drop.Target - 73.416) < 0.01, "Drop D uses its actual low note");
            drop.Read(low, 0);
            Check(drop.Cents > 190 && drop.Cents < TuningGuide.AdjustmentLimit, "guide the adjustment from standard E to Drop D");
        }

        void NavChecks()
        {
            GD.Print("== guitar menu navigation");
            const double fs = 48000; int[] tun = { 40, 45, 50, 55, 59, 64 };
            // plucks[i] = (string index 0..5 from the 6th, seconds since it was plucked); the window ends "now"
            Spectrum Sp(params (int s, double age)[] plucks)
            {
                var x = new float[8192];
                var rnd = new Random(3);
                for (int k = 0; k < x.Length; k++)
                {
                    double t = (k - x.Length) / fs, v = 0.0005 * (rnd.NextDouble() * 2 - 1);
                    foreach (var (s, age) in plucks)
                    {
                        double ts = t + age; if (ts < 0) continue;
                        double f = Chords.MidiFreq(tun[s]);
                        for (int h = 1; h <= 6; h++) v += 0.05 / h * Math.Exp(-ts * 1.5) * Math.Sin(2 * Math.PI * f * h * ts);
                    }
                    x[k] = (float)v;
                }
                return Dsp.ComputeSpectrum(x, fs);
            }
            var quiet = Sp();
            Check(GuitarNav.Classify(quiet, Sp((0, 0.17)), tun) == GuitarNav.Move.Next, "6th string = forward");
            Check(GuitarNav.Classify(quiet, Sp((5, 0.17)), tun) == GuitarNav.Move.Prev, "1st string = back");
            Check(GuitarNav.Classify(quiet, Sp((0, 0.17), (1, 0.17), (2, 0.16), (3, 0.16), (4, 0.15), (5, 0.15)), tun) == GuitarNav.Move.Enter, "strum = enter");
            Check(GuitarNav.Classify(quiet, Sp((2, 0.17)), tun) == GuitarNav.Move.None, "another string = nothing");
            Check(GuitarNav.Classify(quiet, quiet, tun) == GuitarNav.Move.None, "silence = nothing");
            // the 6th string still rings from 0.6 s ago and now the 1st is plucked
            Check(GuitarNav.Classify(Sp((0, 0.43)), Sp((0, 0.6), (5, 0.17)), tun) == GuitarNav.Move.Prev, "1st string over a ringing 6th = back");
            // a strum still rings and the 6th is plucked again
            var ring = new[] { (0, 0.8), (1, 0.8), (2, 0.8), (3, 0.8), (4, 0.8), (5, 0.8) };
            var ringPre = ring.Select(p => (p.Item1, p.Item2 - 0.17)).ToArray();
            Check(GuitarNav.Classify(Sp(ringPre), Sp(ring.Append((5, 0.17)).ToArray()), tun) != GuitarNav.Move.Enter, "ringing strum is not a new enter");
        }

        void EditorChecks()
        {
            GD.Print("== editor");
            var song = SongEdit.NewSong("Edit test", 120, 4);
            var t = song.Tracks[0];
            SongEdit.SetNote(t, 960, 6, 3, 480);
            SongEdit.SetNote(t, 960, 5, 2, 480);
            SongEdit.SetNote(t, 960, 1, 3, 480);
            SongEdit.SetNote(t, 960, 4, 0, 480);
            SongEdit.SetNote(t, 1440, 2, 1, 480);
            Check(t.Events.Count == 2 && t.Events[0].Notes.Count == 4 && t.Events[0].Notes[0].Midi == 43, "notes added, midi from the tuning");
            Check(t.Events[0].Chord != "", $"chord named: {t.Events[0].Chord}");
            SongEdit.SetNote(t, 1440, 2, 12, 480);
            Check(SongEdit.NoteAt(t, 1440, 2).Fret == 12 && SongEdit.NoteAt(t, 1440, 2).Midi == 71, "fret changed");
            Check(SongEdit.MoveNote(t, 1440, 2, 4800, 3) && SongEdit.NoteAt(t, 4800, 3) != null && SongEdit.EventAt(t, 1440) == null, "note moved to another bar and string");
            Check(SongEdit.EventAt(t, 4800).Measure == 2, "bar number follows the note");
            Check(!SongEdit.MoveNote(t, 960, 6, 960, 5), "cannot move onto a taken cell");
            var snap = SongEdit.Snapshot(t);
            Check(SongEdit.RemoveNote(t, 4800, 3) && t.Events.Count == 1, "note removed, empty event dropped");
            SongEdit.Restore(t, snap);
            Check(t.Events.Count == 2, "undo restores");
            Check(SongEdit.Snap(t, 1300, 480) == 1440 && SongEdit.Snap(t, 99999, 480) == t.EndTick - 480, "snap to the grid, inside the song");
            Check(SongEdit.RemoveLastMeasure(song) && t.Measures.Count == 3, "empty last bar removed");
            SongEdit.AddMeasure(song);
            Check(t.Measures.Count == 4 && t.Measures[^1].Start == 960 + 3 * 3840, "bar added");
            var clip = SongEdit.CopyMeasure(t, t.Measures[0]);
            SongEdit.PasteMeasure(t, t.Measures[2], clip);
            Check(SongEdit.EventAt(t, 960 + 2 * 3840)?.Notes.Count == 4, "bar copied and pasted");
            // save, audio and reload
            string dir = ProjectSettings.GlobalizePath("user://edit_test");
            DirAccess.MakeDirRecursiveAbsolute(dir);
            song.Path = dir.PathJoin("cancion.rsong");
            Check(SongEdit.Save(song) == "", "saved");
            string wav = dir.PathJoin("src.wav");
            var w = new AudioStreamWav { Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = 8000, Data = new byte[16000] };
            w.SaveToWav(wav);
            string ae = SongEdit.AttachAudio(song, wav);
            Check(ae == "" && song.HasAudio, $"audio attached {ae}");
            SongEdit.SetBpm(song, 100); SongEdit.ShiftAudio(song, 1.5);
            Check(Math.Abs(song.AudioTimeAt(960) - 1.5) < 1e-6 && Math.Abs(song.AudioTimeAt(960 + 960 * 4) - (1.5 + 2.4)) < 1e-6, "audio sync: offset and tempo");
            Check(SongEdit.Save(song) == "", "saved with audio");
            var (re, err) = SongLoader.Load(song.Path);
            Check(re != null && re.HasAudio && re.Tracks[0].Events.Count == t.Events.Count && Math.Abs(re.AudioTimeAt(960) - 1.5) < 1e-3 && re.BpmAt(2000) == 100, $"reloaded the same {err}");
            foreach (var f in DirAccess.GetFilesAt(dir)) DirAccess.RemoveAbsolute(dir.PathJoin(f));
            DirAccess.RemoveAbsolute(dir);
        }

        void PracticeChecks()
        {
            GD.Print("== practice");
            var song = SongEdit.NewSong("Test", 120, 4);
            var tr = song.Tracks[0];
            var p = new SongPlayer();
            p.SetSong(song); p.SetTrack(tr);
            p.SetLoop(3, 1);
            Check(p.Loop.a == tr.Measures[2].Start && p.Loop.b == tr.Measures[3].Start, "reversed range becomes one bar");
            p.Stop(); p.Play();
            var before = p.Pos;
            p.Pause(); p.Play();
            Check(p.Pos == before && p.Pre.Count == 4, "pause during count-in does not move the start");
            p.WaitMode = true; p.Stop(); p.Play();
            Check(p.Pos == p.Loop.a && p.Pre.Count == 0, "restart at loop start in Learn");
            p.Waiting = true; p.Release();
            Check(!p.Waiting && p.Ei == 1, "release advances one target");
            var s = new GameSession();
            s.Add(0, "perfect"); s.Retried.Add(1); s.Add(1, "good"); s.Add(2, "miss");
            Check(s.Completed == 2 && s.FirstTry == 1, "distinguish completed, retried and skipped");
            s.NewPass();
            Check(s.Completed == 0 && s.FirstTry == 0 && s.Retried.Count == 0, "loop clears previous attempts");
            Check(GameSession.Ranked(2, false, false, 0, 1) &&
                !GameSession.Ranked(1, false, false, 0, 1) && !GameSession.Ranked(2, true, false, 0, 1) &&
                !GameSession.Ranked(2, false, true, 0, 1) && !GameSession.Ranked(2, false, false, 1, 1) &&
                !GameSession.Ranked(2, false, false, 0, 0.75), "only full original challenges at tempo qualify");
        }

        public override void _Ready()
        {
            foreach (var a in OS.GetCmdlineUserArgs())
                if (a.StartsWith("--convert="))
                {
                    var conv = new RsConverter { OutDir = ProjectSettings.GlobalizePath("user://conv_test"), ConvertAudio = a.Contains("--audio") };
                    conv.Report = (f, t) => { };
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    string err = conv.Convert(a.Substring(10).Split(' ')[0]);
                    GD.Print($"convert -> '{err}' in {sw.ElapsedMilliseconds} ms · {conv.Title} / {conv.Artist} · warnings: {string.Join(" | ", conv.Warnings)}");
                    if (err == "")
                    {
                        var (song, e2) = SongLoader.Load(conv.OutFile);
                        GD.Print($"loaded: {song?.Title} · tempos {song?.Tempos.Count} · beats {song?.BeatTimes.Length} · audio='{song?.AudioPath}' cover='{song?.CoverPath}'");
                        foreach (var t in song.Tracks) GD.Print($"  track {t.Name}: {t.Events.Count} events, {t.Measures.Count} bars, tuning {string.Join(",", t.Tuning)}");
                    }
                    GetTree().Quit(); return;
                }
            if (OS.GetEnvironment("GPG_TEST") == "1" && OS.GetCmdlineUserArgs().Contains("--trash-test"))
            {
                string dir = System.IO.Directory.CreateTempSubdirectory("gpg-trash-test-").FullName;
                string file = dir.PathJoin("practice.rsong");
                string[] neighbors = { dir.PathJoin("second.rsong"), dir.PathJoin("notes.txt"), file + ".bak" };
                foreach (string path in neighbors.Append(file)) System.IO.File.WriteAllText(path, "fixture");
                Check(LibraryView.TrashSong(neighbors[1]) == Error.InvalidParameter, "reject non-song files");
                var result = LibraryView.TrashSong(file);
                Check(neighbors.All(p => System.IO.File.ReadAllText(p) == "fixture"), "shared folder intact");
                Check(result == Error.Ok ? !System.IO.File.Exists(file) : System.IO.File.Exists(file), $"trash or preserve on failure ({result})");
                foreach (string path in neighbors.Append(file)) System.IO.File.Delete(path);
                System.IO.Directory.Delete(dir);
                GetTree().Quit(fails); return;
            }
            const string captures = """
                [{"index":11,"source":4,"properties":{"application.process.id":"123"}},
                 {"index":12,"source":5,"properties":{"application.process.id":"456"}}]
                """;
            Check(PulseInput.FindCapture(captures, 456) == (12u,5u), "identify our capture by process ID");
            Check(PulseInput.FindCapture(captures, 789) == null, "never redirect another client's input");
            EditorChecks();
            LibraryChecks();
            TuningChecks();
            NavChecks();
            PracticeChecks();
            var exercise = SongLoader.Load("res://canciones/02_acordes_basicos.gp5").song;
            var stats = SongStats.Compute(exercise);
            var cached = SongStats.FromJson(System.Text.Json.Nodes.JsonNode.Parse(stats.ToJson().ToJsonString()).AsObject());
            Check(cached != null && cached.Tracks[0].Tuning.SequenceEqual(stats.Tracks[0].Tuning) &&
                cached.Tracks[0].Shapes.Count == 3 && cached.Tracks[0].Shapes.Select(ChordUtil.ShapeKey)
                    .SequenceEqual(stats.Tracks[0].Shapes.Select(ChordUtil.ShapeKey)), "catalog preserves chord diagrams and tuning");
            Check(cached != null && cached.Tracks[0].FretMask == stats.Tracks[0].FretMask &&
                cached.Tracks[0].ChordNames.SetEquals(stats.Tracks[0].ChordNames), "cache keeps frets and chord filter data");
            GD.Print("== songs");
            foreach (var f in DirAccess.GetFilesAt("res://canciones"))
            {
                var (song, err) = SongLoader.Load("res://canciones/" + f);
                Check(song != null && song.Tracks.Count > 0, $"{f}: {(song != null ? $"{song.Title} · {song.Tracks.Count} tracks · {song.Tracks[0].Events.Count} events · {song.Tracks[0].Measures.Count} bars · bpm {song.BpmAt(1000)}" : err)}");
                if (song != null)
                {
                    var t = song.Tracks[0];
                    Check(t.Events.All(e => e.Notes.Count > 0 && e.Notes.All(n => n.String >= 1 && n.String <= t.Tuning.Count)), "notes sane");
                    int chords = t.Events.Count(e => e.Chord != "");
                    GD.Print($"       chords named: {chords}, first: {string.Join(" ", t.Events.Take(6).Select(e => e.Chord + ":" + string.Join("/", e.Playable().Select(n => n.String + "-" + n.Fret))))}");
                    var rt = SongIO.ToDict(song).ToJsonString();
                    using (var fa = Godot.FileAccess.Open("user://rt.rsong", Godot.FileAccess.ModeFlags.Write)) fa.StoreString(rt);
                    var (s2, e2) = SongIO.LoadFile("user://rt.rsong");
                    Check(s2 != null && s2.Tracks[0].Events.Count == t.Events.Count, "rsong round trip");
                }
            }
            GD.Print("== dsp");
            double fs = 48000;
            foreach (double f0 in new[] { 82.41, 110.0, 196.0, 329.63 })
            {
                var x = new float[4096];
                for (int i = 0; i < x.Length; i++) x[i] = (float)(0.3 * Math.Sin(2 * Math.PI * f0 * i / fs) + 0.1 * Math.Sin(4 * Math.PI * f0 * i / fs));
                double est = Dsp.Yin(x, fs);
                Check(Math.Abs(est / f0 - 1) < 0.01, $"yin {f0} Hz -> {est:F2}");
            }
            var chord = new float[8192];
            var notes = new[] { 82.41, 123.47, 164.81, 207.65, 246.94, 329.63 };   // E major
            foreach (var n in notes) for (int i = 0; i < chord.Length; i++) chord[i] += (float)(0.08 * Math.Sin(2 * Math.PI * n * i / fs));
            var sp = Dsp.ComputeSpectrum(chord, fs);
            Check(Dsp.NotesHeard(sp, notes), "chord notes heard");
            Check(!Dsp.NotesHeard(sp, new[] { 466.16 }), "absent note not heard");
            GD.Print("== misc");
            Check(I18n.Sprintf("%d pts · %+.0f ms · %s · 100%%", 42, -3.4, "x") == "42 pts · -3 ms · x · 100%", "sprintf");
            Check(Chords.IdentifyChord(new() { 40, 47, 52, 56, 59, 64 }) == "E", "identify E");
            Check(GameSession.StarsFor(93) == 3 && GameSession.TierTiming(50) == "perfect", "session tiers");
            GD.Print(fails == 0 ? "ALL OK" : $"{fails} FAILED");
            GetTree().Quit(fails == 0 ? 0 : 1);
        }
    }
}
