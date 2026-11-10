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
            EditorChecks();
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
