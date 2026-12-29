using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Godot;

namespace GuitarProGamer
{
    /// <summary>Editing operations on a song (used by the song editor): notes, bars, tempo, audio and saving.
    /// Everything works on the loaded SSong; nothing here touches the interface.</summary>
    public static class SongEdit
    {
        const int TPQ = SongModel.TPQ;

        // ---------------------------------------------------------------- lookup
        public static SEvent EventAt(STrack tr, int tick) => tr.Events.FirstOrDefault(e => e.Tick == tick);
        public static SNote NoteAt(STrack tr, int tick, int str) => EventAt(tr, tick)?.Notes.FirstOrDefault(n => n.String == str);

        public static SMeasure MeasureAt(STrack tr, double tick)
        {
            var m = tr.Measures[0];
            foreach (var mm in tr.Measures) { if (mm.Start <= tick) m = mm; else break; }
            return m;
        }

        /// <summary>Nearest grid position inside the bar that contains the tick (the grid restarts on every bar).</summary>
        public static int Snap(STrack tr, double tick, int grid)
        {
            tick = Math.Clamp(tick, tr.Measures[0].Start, tr.EndTick - 1);
            var m = MeasureAt(tr, tick);
            int rel = (int)Math.Round((tick - m.Start) / grid) * grid;
            if (rel >= m.Length) rel = (m.Length - 1) / grid * grid;
            return m.Start + Math.Max(rel, 0);
        }

        // ---------------------------------------------------------------- notes
        static void Reshift(SNote n) => n.Shift = n.Tech.HasFlag(Tech.Harmonic) ? Technique.HarmonicShift(n.Fret) : 0;
        static int Midi(STrack tr, int str, int fret) => tr.Tuning[Math.Clamp(str - 1, 0, tr.Tuning.Count - 1)] + fret;

        /// <summary>Adds the note or changes its fret. dur is only used when a new event is created.</summary>
        public static void SetNote(STrack tr, int tick, int str, int fret, int dur)
        {
            fret = Math.Clamp(fret, 0, 24);
            var ev = EventAt(tr, tick);
            if (ev == null) { ev = new SEvent { Tick = tick, Dur = Math.Max(dur, 60) }; tr.Events.Add(ev); }
            var n = ev.Notes.FirstOrDefault(x => x.String == str);
            if (n == null) { n = new SNote(str, fret, Midi(tr, str, fret)); ev.Notes.Add(n); }
            else { n.Fret = fret; n.Midi = Midi(tr, str, fret); n.Finger = 0; Reshift(n); }
            Touch(tr, ev);
        }

        public static bool RemoveNote(STrack tr, int tick, int str)
        {
            var ev = EventAt(tr, tick);
            var n = ev?.Notes.FirstOrDefault(x => x.String == str);
            if (n == null) return false;
            ev.Notes.Remove(n);
            Touch(tr, ev);
            return true;
        }

        /// <summary>Moves a note to another time and/or string, keeping its fret. False if the destination is taken.</summary>
        public static bool MoveNote(STrack tr, int tick, int str, int newTick, int newStr)
        {
            if (tick == newTick && str == newStr) return false;
            if (newStr < 1 || newStr > tr.Tuning.Count) return false;
            var ev = EventAt(tr, tick);
            var n = ev?.Notes.FirstOrDefault(x => x.String == str);
            if (n == null || NoteAt(tr, newTick, newStr) != null) return false;
            ev.Notes.Remove(n);
            var dst = EventAt(tr, newTick);
            if (dst == null) { dst = new SEvent { Tick = newTick, Dur = ev.Dur, Stroke = "", StrokeAuto = true }; tr.Events.Add(dst); }
            n.String = newStr; n.Midi = Midi(tr, newStr, n.Fret); n.Finger = 0; Reshift(n);
            dst.Notes.Add(n);
            Touch(tr, ev); Touch(tr, dst);
            return true;
        }

        public static bool SetKind(STrack tr, int tick, int str, string kind)
        {
            var ev = EventAt(tr, tick);
            var n = ev?.Notes.FirstOrDefault(x => x.String == str);
            if (n == null) return false;
            n.Kind = n.Kind == kind ? NoteKind.Normal : kind;
            Touch(tr, ev);
            return true;
        }

        public static bool ChangeDur(STrack tr, int tick, int delta)
        {
            var ev = EventAt(tr, tick);
            if (ev == null) return false;
            ev.Dur = Math.Clamp(ev.Dur + delta, 60, TPQ * 16);
            return true;
        }

        /// <summary>After an event changes: chord name, order, bar numbers, hand moves and pick strokes are brought up to date.</summary>
        static void Touch(STrack tr, SEvent ev)
        {
            if (ev.Notes.Count == 0) tr.Events.Remove(ev);
            else
            {
                ev.Notes.Sort((a, b) => b.String.CompareTo(a.String));
                var mids = ev.Playable().Select(n => n.Midi).ToList();
                ev.Chord = mids.Count >= 2 ? Chords.IdentifyChord(mids) : "";
            }
            Normalize(tr);
        }

        public static void Normalize(STrack tr)
        {
            tr.Events.Sort((a, b) => a.Tick.CompareTo(b.Tick));
            foreach (var e in tr.Events) e.Measure = MeasureAt(tr, e.Tick).Number;
            tr.Moves = TrackBuilder.ComputeMoves(tr.Events);
            var auto = TrackBuilder.SuggestStrokes(tr.Events, tr.Measures);
            for (int i = 0; i < tr.Events.Count; i++)
                if (tr.Events[i].StrokeAuto || tr.Events[i].Stroke == "") { tr.Events[i].Stroke = auto[i]; tr.Events[i].StrokeAuto = true; }
        }

        // ---------------------------------------------------------------- undo
        public static List<SEvent> Snapshot(STrack tr) => tr.Events.Select(e => e.Copy()).ToList();
        public static void Restore(STrack tr, List<SEvent> snap) { tr.Events = snap.Select(e => e.Copy()).ToList(); Normalize(tr); }

        // ---------------------------------------------------------------- bars (all the tracks of a song share the same bars)
        static IEnumerable<List<SMeasure>> MeasureLists(SSong song)
        {
            var seen = new List<List<SMeasure>>();
            foreach (var t in song.Tracks)
                if (!seen.Any(l => ReferenceEquals(l, t.Measures))) { seen.Add(t.Measures); yield return t.Measures; }
        }

        public static void AddMeasure(SSong song)
        {
            foreach (var ms in MeasureLists(song).ToList())
            {
                var last = ms[^1];
                ms.Add(new SMeasure(last.Number + 1, last.Start + last.Length, last.Length, last.Num, last.Den));
            }
            ExtendBeatTimes(song);
        }

        /// <summary>Removes the last bar if no track has notes in it.</summary>
        public static bool RemoveLastMeasure(SSong song)
        {
            foreach (var t in song.Tracks)
            {
                if (t.Measures.Count <= 1) return false;
                if (t.Events.Any(e => e.Tick >= t.Measures[^1].Start)) return false;
            }
            foreach (var ms in MeasureLists(song).ToList()) ms.RemoveAt(ms.Count - 1);
            return true;
        }

        public static List<SEvent> CopyMeasure(STrack tr, SMeasure m) =>
            tr.Events.Where(e => e.Tick >= m.Start && e.Tick < m.Start + m.Length).Select(e => { var c = e.Copy(); c.Tick -= m.Start; return c; }).ToList();

        public static void PasteMeasure(STrack tr, SMeasure m, List<SEvent> clip)
        {
            tr.Events.RemoveAll(e => e.Tick >= m.Start && e.Tick < m.Start + m.Length);
            foreach (var e in clip)
            {
                if (e.Tick >= m.Length) continue;
                var c = e.Copy(); c.Tick += m.Start;
                tr.Events.Add(c);
            }
            Normalize(tr);
        }

        // ---------------------------------------------------------------- tempo and audio sync
        /// <summary>Seconds from the first beat (tick 960) to the tick, following only the tempo map.</summary>
        public static double TempoSec(SSong s, double tick)
        {
            double t = 0, last = TPQ, bpm = s.Tempos.Count > 0 ? s.Tempos[0].bpm : 120.0;
            foreach (var (tk, b) in s.Tempos)
            {
                if (tk >= tick) break;
                if (tk > last) { t += (tk - last) / TPQ * 60.0 / bpm; last = tk; }
                bpm = b;
            }
            return t + (tick - last) / TPQ * 60.0 / Math.Max(bpm, 1.0);
        }

        static int EndTick(SSong s) => s.Tracks.Count > 0 ? s.Tracks.Max(t => t.EndTick) : TPQ * 5;

        /// <summary>Beat times from the tempo map: offset = second of the audio where bar 1 starts.</summary>
        public static void BuildBeatTimes(SSong s, double offset)
        {
            int n = (EndTick(s) - TPQ) / TPQ + 3;
            var bt = new double[n];
            for (int i = 0; i < n; i++) bt[i] = offset + TempoSec(s, TPQ + (double)i * TPQ);
            s.BeatTimes = bt;
        }

        static void ExtendBeatTimes(SSong s)
        {
            if (s.BeatTimes.Length < 2) return;
            int n = (EndTick(s) - TPQ) / TPQ + 3;
            if (n <= s.BeatTimes.Length) return;
            var bt = s.BeatTimes.ToList();
            double step = bt[^1] - bt[^2];
            while (bt.Count < n) bt.Add(bt[^1] + step);
            s.BeatTimes = bt.ToArray();
        }

        public static double AudioOffset(SSong s) => s.BeatTimes.Length > 0 ? s.BeatTimes[0] : 0.0;

        /// <summary>Moves the whole audio earlier/later without touching the timing between beats.</summary>
        public static void ShiftAudio(SSong s, double newOffset)
        {
            if (s.BeatTimes.Length == 0) { BuildBeatTimes(s, newOffset); return; }
            double d = newOffset - s.BeatTimes[0];
            s.BeatTimes = s.BeatTimes.Select(v => v + d).ToArray();
        }

        public static double Bpm(SSong s) => s.Tempos.Count > 0 ? s.Tempos[0].bpm : 120.0;
        public static bool SingleTempo(SSong s) => s.Tempos.Select(t => t.bpm).Distinct().Count() <= 1;

        /// <summary>One constant tempo for the whole song; the audio sync is rebuilt from it.</summary>
        public static void SetBpm(SSong s, double bpm)
        {
            double off = AudioOffset(s);
            s.Tempos = new List<(int, double)> { (0, Math.Clamp(bpm, 20.0, 400.0)) };
            if (s.AudioPath != "") BuildBeatTimes(s, off);
        }

        // ---------------------------------------------------------------- files
        public static SSong NewSong(string title, double bpm = 120.0, int bars = 16)
        {
            var s = new SSong { Title = title, Artist = "", Tempos = new List<(int, double)> { (0, bpm) } };
            var tr = new STrack { Name = "Guitar", Tuning = Chords.GuitarStd.ToList() };
            for (int i = 0; i < bars; i++) tr.Measures.Add(new SMeasure(i + 1, TPQ + i * TPQ * 4, TPQ * 4, 4, 4));
            s.Tracks.Add(tr);
            return s;
        }

        static string Slug(string s)
        {
            var o = new System.Text.StringBuilder();
            foreach (char c in SongCatalog.Fold(s)) o.Append(char.IsLetterOrDigit(c) ? c : '-');
            string r = string.Join("-", o.ToString().Split('-', StringSplitOptions.RemoveEmptyEntries));
            return r == "" ? "song" : r.Length > 60 ? r.Substring(0, 60) : r;
        }

        /// <summary>Saves the song. Converted songs (.rsong) are saved in place (keeping a .bak of the original the first time);
        /// Guitar Pro files and new songs become a new converted song, because their format cannot be written.</summary>
        public static string Save(SSong song)
        {
            string path = song.Path;
            if (path.GetExtension().ToLowerInvariant() != "rsong" || path.StartsWith("res://"))
            {
                string bas = SongFolder.Dir();
                string name = Slug(song.Artist != "" ? $"{song.Artist} {song.Title}" : song.Title) + "_edit";
                string dir = bas.PathJoin(name);
                for (int k = 2; DirAccess.DirExistsAbsolute(dir); k++) dir = bas.PathJoin($"{name}{k}");
                if (DirAccess.MakeDirRecursiveAbsolute(dir) != Error.Ok) return I18n.F("Could not write %s", dir);
                path = dir.PathJoin(SongFolder.PackageFile);
            }
            else if (Godot.FileAccess.FileExists(path) && !Godot.FileAccess.FileExists(path + ".bak"))
                DirAccess.CopyAbsolute(path, path + ".bak");
            string err = SongIO.Save(song, path);
            if (err != "") return err;
            song.Path = path;
            if (SongFolder.IsPackage(path)) SongIO.SaveMeta(song, path);
            return "";
        }

        /// <summary>Copies (or converts with ffmpeg) an audio file next to the song and links it. The song must already be saved as .rsong.</summary>
        public static string AttachAudio(SSong song, string src)
        {
            if (song.Path.GetExtension().ToLowerInvariant() != "rsong") return I18n.T("Save the song first.");
            if (!System.IO.File.Exists(src)) return I18n.T("Could not read the file.");
            string dir = song.Path.GetBaseDir(), ext = src.GetExtension().ToLowerInvariant();
            string dst;
            try
            {
                if (ext is "ogg" or "wav" or "mp3")
                {
                    dst = dir.PathJoin("audio." + ext);
                    if (System.IO.Path.GetFullPath(src) != System.IO.Path.GetFullPath(dst)) System.IO.File.Copy(src, dst, true);
                }
                else
                {
                    string ffmpeg = RsConverter.Tools().ffmpeg;
                    if (ffmpeg == "") return I18n.T("This audio format needs ffmpeg (install it, or use an .ogg, .mp3 or .wav file).");
                    dst = System.IO.Path.GetFullPath(dir.PathJoin("audio.ogg"));
                    var psi = new ProcessStartInfo(ffmpeg) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
                    foreach (var a in new[] { "-y", "-i", System.IO.Path.GetFullPath(src), "-vn", "-c:a", "libvorbis", "-q:a", "5", dst }) psi.ArgumentList.Add(a);
                    using var p = Process.Start(psi);
                    p.StandardError.ReadToEnd(); p.StandardOutput.ReadToEnd(); p.WaitForExit();
                    if (p.ExitCode != 0 || !System.IO.File.Exists(dst)) return I18n.T("ffmpeg could not convert the audio.");
                }
            }
            catch (Exception e) { return I18n.F("Could not write %s", e.Message); }
            song.AudioPath = dst;
            if (song.BeatTimes.Length < 2) BuildBeatTimes(song, 0.0);
            return "";
        }

        public static void RemoveAudio(SSong song) { song.AudioPath = ""; song.BeatTimes = Array.Empty<double>(); }
    }
}
