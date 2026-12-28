using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Godot;

namespace GuitarProGamer
{
    /// <summary>Converts a .psarc into a game song:
    ///   folder/name/song.rsong (notes, chords, bars, tempo), audio.ogg, cover.png.
    /// Meant to run in a thread: Report(fraction, text) and Cancelled() are called from there.</summary>
    public class RsConverter
    {
        const int TPQ = SongModel.TPQ;
        static readonly int[] GuitarBase = { 40, 45, 50, 55, 59, 64 };   // string 6 … string 1 in standard tuning
        static readonly int[] BassBase = { 28, 33, 38, 43 };
        static readonly Dictionary<string, string> SectionNames = new()
        {
            ["intro"] = "Intro", ["verse"] = "Verse", ["chorus"] = "Chorus", ["bridge"] = "Bridge", ["solo"] = "Solo", ["outro"] = "Outro",
            ["breakdown"] = "Breakdown", ["ambient"] = "Ambience", ["noguitar"] = "No guitar", ["riff"] = "Riff", ["hook"] = "Hook",
            ["prechorus"] = "Pre-chorus", ["postchorus"] = "Post-chorus", ["interlude"] = "Interlude", ["transition"] = "Transition",
            ["fadein"] = "Fade in", ["fadeout"] = "Fade out", ["silence"] = "Silence", ["melody"] = "Melody", ["head"] = "Head",
            ["postvs"] = "Post-verse", ["prevs"] = "Pre-verse", ["modbridge"] = "Bridge", ["vamp"] = "Vamp", ["tapping"] = "Tapping",
        };

        public string OutDir = "";
        public bool ConvertAudio = true;
        public Action<double, string> Report;
        public Func<bool> Cancelled;
        public List<string> Warnings = new();
        public string OutFile = "", Title = "", Artist = "";

        (string vgmstream, string ffmpeg)? _audioTools;

        public static (string vgmstream, string ffmpeg) Tools() => (Which("vgmstream-cli", "vgmstream123"), Which("ffmpeg"));

        static IEnumerable<string> ToolSearchDirs()
        {
            var seen = new HashSet<string>(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
            var dirs = new List<string>();
            void AddDir(string raw)
            {
                if (string.IsNullOrWhiteSpace(raw)) return;
                string d = raw.Trim().Trim('"');
                if (d.Length > 0 && seen.Add(d)) dirs.Add(d);
            }
            void AddPathEnv(string raw)
            {
                if (string.IsNullOrWhiteSpace(raw)) return;
                foreach (var part in raw.Split(System.IO.Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
                    AddDir(part);
            }
            try
            {
                string exeDir = OS.GetExecutablePath().GetBaseDir();
                if (!string.IsNullOrEmpty(exeDir))
                {
                    AddDir(exeDir);
                    AddDir(System.IO.Path.Combine(exeDir, "tools"));
                }
            }
            catch { }
            AddDir(AppContext.BaseDirectory);
            AddDir(System.IO.Path.Combine(AppContext.BaseDirectory, "tools"));
            AddPathEnv(System.Environment.GetEnvironmentVariable("PATH"));
            if (OperatingSystem.IsWindows())
            {
                AddPathEnv(System.Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.User));
                AddPathEnv(System.Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.Machine));
                string localApp = System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData);
                if (!string.IsNullOrEmpty(localApp))
                    AddDir(System.IO.Path.Combine(localApp, "Microsoft", "WinGet", "Links"));
            }
            else
            {
                AddDir("/usr/local/bin");
                AddDir("/opt/homebrew/bin");
                AddDir("/usr/bin");
                string home = System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile);
                if (!string.IsNullOrEmpty(home))
                    AddDir(System.IO.Path.Combine(home, ".local", "bin"));
            }
            return dirs;
        }

        internal static string FindExecutable(IEnumerable<string> searchDirs, string[] extensions, params string[] names)
        {
            if (searchDirs == null || names == null) return "";
            var validDirs = new List<string>();
            foreach (var raw in searchDirs)
            {
                if (string.IsNullOrWhiteSpace(raw)) continue;
                string dir = raw.Trim().Trim('"');
                if (dir.Length > 0 && System.IO.Directory.Exists(dir)) validDirs.Add(dir);
            }
            bool useExts = extensions != null && extensions.Length > 0;
            foreach (var name in names)
            {
                if (string.IsNullOrWhiteSpace(name)) continue;
                foreach (var dir in validDirs)
                {
                    if (useExts)
                    {
                        if (System.IO.Path.HasExtension(name))
                        {
                            string full = System.IO.Path.Combine(dir, name);
                            if (System.IO.File.Exists(full)) return System.IO.Path.GetFullPath(full);
                        }
                        else
                        {
                            foreach (var ext in extensions)
                            {
                                string full = System.IO.Path.Combine(dir, name + ext);
                                if (System.IO.File.Exists(full)) return System.IO.Path.GetFullPath(full);
                            }
                        }
                    }
                    else
                    {
                        string full = System.IO.Path.Combine(dir, name);
                        if (!System.IO.File.Exists(full)) continue;
                        bool exec = true;
                        if (!OperatingSystem.IsWindows())
                        {
                            try
                            {
                                var mode = System.IO.File.GetUnixFileMode(full);
                                exec = (mode & (System.IO.UnixFileMode.UserExecute | System.IO.UnixFileMode.GroupExecute | System.IO.UnixFileMode.OtherExecute)) != 0;
                            }
                            catch { exec = true; }
                        }
                        if (exec) return System.IO.Path.GetFullPath(full);
                    }
                }
            }
            return "";
        }

        static string Which(params string[] cands)
        {
            string[] exts = OperatingSystem.IsWindows() ? new[] { ".exe", ".cmd", ".bat", ".com" } : Array.Empty<string>();
            return FindExecutable(ToolSearchDirs(), exts, cands);
        }

        int Run(string exe, params string[] args)
        {
            try
            {
                var psi = new ProcessStartInfo(exe) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
                foreach (var a in args) psi.ArgumentList.Add(a);
                using var p = Process.Start(psi);
                // Drain both pipes concurrently. A full stderr pipe can otherwise stall the batch.
                var stdout = p.StandardOutput.BaseStream.CopyToAsync(System.IO.Stream.Null);
                var stderr = p.StandardError.BaseStream.CopyToAsync(System.IO.Stream.Null);
                while (!p.WaitForExit(100))
                {
                    if (!IsCancelled()) continue;
                    p.Kill(entireProcessTree: true);
                    p.WaitForExit();
                    break;
                }
                System.Threading.Tasks.Task.WaitAll(stdout, stderr);
                return p.ExitCode;
            }
            catch { return -1; }
        }

        void Rep(double f, string text) => Report?.Invoke(Math.Clamp(f, 0.0, 1.0), text);
        bool IsCancelled() => Cancelled != null && Cancelled();

        /// <summary>Returns "" if all is well, "cancelled" if it was cancelled, or an error message.</summary>
        public string Convert(string psarcPath)
        {
            Warnings = new();
            Rep(0.0, I18n.T("Opening the file…"));
            var ps = new Psarc();
            try
            {
                string err = ps.Open(psarcPath);
                return err == "" ? ConvertInner(ps, psarcPath) : err;
            }
            finally { ps.Close(); }
        }

        string ConvertInner(Psarc ps, string psarcPath)
        {
            // XML is the source the package author edited; SNG is what official packages ship.
            var arrFiles = Arrangements(ps);
            bool sng = arrFiles.Count == 0;
            if (sng) arrFiles = SngArrangements(ps);
            if (arrFiles.Count == 0) return I18n.T("This .psarc has no guitar or bass arrangements.");
            if (sng && arrFiles.Select(a => SongStem(a.name)).Distinct().Count() > 1)
                return I18n.T("This .psarc bundles several songs, which is not supported.");
            var parsed = new List<(string kind, RsData data)>();
            double totalBytes = arrFiles.Sum(a => (double)ps.SizeOf(a.name));
            double doneBytes = 0;
            foreach (var (name, kind) in arrFiles)
            {
                if (IsCancelled()) return "cancelled";
                var raw = ps.Read(name);
                if (raw.Length == 0) { Warnings.Add(I18n.F("Could not read %s", name.GetFile())); continue; }
                double baseB = doneBytes, span = ps.SizeOf(name);
                void Progress(double fr) => Rep(0.04 + 0.56 * (baseB + fr * span) / Math.Max(totalBytes, 1), I18n.F("Reading %s…", I18n.Data(KindName(kind))));
                Progress(0);
                var (d, e) = sng ? RsSng.Parse(raw, name.Contains("/macos/")) : RsArrangement.Parse(raw, Progress);
                if (d != null && sng) ApplyManifest(ps, name, d);
                if (d != null) d.CentOffset = CentOffset(ps, name);
                doneBytes += span;
                if (d == null) { Warnings.Add($"{name.GetFile()}: {e}"); continue; }
                parsed.Add((kind, d));
            }
            if (parsed.Count == 0) return I18n.T("Could not read any arrangement.");
            Rep(0.61, I18n.T("Computing bars and tempo…"));
            var first = parsed[0].data;
            Title = first.Title; Artist = first.Artist;
            var bm = BeatMap(first.Ebeats);
            if (bm == null) return I18n.T("The arrangement has no bar information.");
            var (times, measures, tempos) = bm.Value;
            var song = new SSong
            {
                Title = Title != "" ? Title : psarcPath.GetFile().GetBaseName(), Artist = Artist, Album = first.Album, Year = first.Year,
                Tempos = tempos, BeatTimes = times, CentOffset = first.CentOffset
            };
            MarkSections(first.Sections, measures, times);
            int made = 0;
            for (int pi = 0; pi < parsed.Count; pi++)
            {
                if (IsCancelled()) return "cancelled";
                Rep(0.62 + 0.10 * pi / parsed.Count, I18n.F("Building %s…", I18n.Data(KindName(parsed[pi].kind))));
                foreach (var tr in TracksFor(parsed[pi].kind, parsed[pi].data, times, measures)) { song.Tracks.Add(tr); made++; }
            }
            if (made == 0) return I18n.T("No notes were found in this file.");
            string slug = Slug(psarcPath.GetFile().GetBaseName());
            string dir = OutDir.PathJoin(slug);
            DirAccess.MakeDirRecursiveAbsolute(dir);
            Rep(0.73, I18n.T("Saving the cover…"));
            string cover = Cover(ps, dir);
            if (cover != "") song.CoverPath = dir.PathJoin(cover);
            if (IsCancelled()) return "cancelled";
            // Decoding and compressing the audio is most of the work, and a new conversion of the same package gives the
            // same recording: keep the one that is already there. Delete the file to have it made again.
            string kept = new[] { "audio.ogg", "audio.wav" }.FirstOrDefault(f => System.IO.File.Exists(dir.PathJoin(f)));
            if (kept != null) song.AudioPath = dir.PathJoin(kept);
            else if (ConvertAudio)
            {
                string a = Audio(ps, dir);
                if (a != "") song.AudioPath = dir.PathJoin(a);
            }
            else Warnings.Add(I18n.T("No audio: audio conversion is turned off."));
            if (IsCancelled()) return "cancelled";
            Rep(0.97, I18n.T("Saving the song…"));
            OutFile = SongFolder.PackagePath(dir);
            string e2 = SongIO.Save(song, OutFile);
            if (e2 != "") return e2;
            SongIO.SaveMeta(song, OutFile);
            Rep(1.0, I18n.T("Done"));
            return "";
        }

        // ------------------------------------------------------------ arrangements
        static bool Instrument(string stem) => !stem.EndsWith("_showlights") && !stem.EndsWith("_vocals") && !stem.EndsWith("_jvocals");

        internal static bool HasSng(Psarc ps) => SngArrangements(ps).Count > 0;

        internal static List<(string name, string kind)> SngArrangements(Psarc ps)
        {
            var found = Sorted(ps.Names.Where(n => n.StartsWith("songs/bin/") && n.EndsWith(".sng")));
            // A package built for both platforms carries the same chart twice.
            return found.DistinctBy(a => a.name.GetFile()).ToList();
        }

        /// <summary>"songs/bin/generic/song_lead.sng" → "song".</summary>
        static string SongStem(string name)
        {
            string b = name.GetFile().GetBaseName();
            int cut = b.LastIndexOf('_');
            return cut > 0 ? b[..cut] : b;
        }

        static void ApplyManifest(Psarc ps, string sngName, RsData d)
        {
            string file = sngName.GetFile().GetBaseName() + ".json";
            string json = ps.Names.FirstOrDefault(n => n.StartsWith("manifests/") && n.GetFile() == file);
            if (json == null) return;
            var entry = new CatalogEntry();
            try
            {
                var bytes = ps.Read(json);
                if (RocksmithCatalog.ReadMetadata(bytes, entry))
                { d.Title = entry.Title; d.Artist = entry.Artist; d.Album = entry.Album; d.Year = entry.Year; }
                using var doc = System.Text.Json.JsonDocument.Parse(bytes);
                d.Bass = doc.RootElement.GetProperty("Entries").EnumerateObject().Any(e =>
                    e.Value.TryGetProperty("Attributes", out var a) && a.TryGetProperty("ArrangementProperties", out var p)
                    && p.TryGetProperty("pathBass", out var bass) && bass.ToString() == "1");
            }
            catch (Exception err) when (err is System.Text.Json.JsonException or InvalidOperationException or KeyNotFoundException) { }
        }

        /// <summary>How far from A = 440 the recording is tuned, as written in the arrangement's manifest.</summary>
        static double CentOffset(Psarc ps, string arrangement)
        {
            string file = arrangement.GetFile().GetBaseName() + ".json";
            string json = ps.Names.FirstOrDefault(n => n.StartsWith("manifests/") && n.GetFile() == file);
            if (json == null) return 0;
            var m = System.Text.RegularExpressions.Regex.Match(System.Text.Encoding.UTF8.GetString(ps.Read(json)), "\"CentOffset\"\\s*:\\s*\"?(-?[0-9.]+)");
            double v = m.Success ? double.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) : 0;
            return Math.Abs(v) <= 100 ? v : 0;      // larger values mean an octave shift, not a detuned recording
        }

        internal static List<(string name, string kind)> Arrangements(Psarc ps)
        {
            return Sorted(ps.Find("songs/arr/", ".xml"));
        }

        static List<(string name, string kind)> Sorted(IEnumerable<string> names)
        {
            var o = new List<(string, string)>();
            foreach (var n in names)
            {
                string b = n.GetFile().GetBaseName().ToLowerInvariant();
                if (!Instrument(b)) continue;
                string kind = "lead";
                if (b.EndsWith("_bass")) kind = "bass";
                else if (b.EndsWith("_rhythm")) kind = "rhythm";
                else if (b.EndsWith("_combo")) kind = "combo";
                o.Add((n, kind));
            }
            var order = new Dictionary<string, int> { ["lead"] = 0, ["rhythm"] = 1, ["combo"] = 2, ["bass"] = 3 };
            return o.OrderBy(a => order[a.Item2]).ToList();
        }

        static string KindName(string kind) => kind switch
        {
            "lead" => "Lead guitar", "rhythm" => "Rhythm guitar", "bass" => "Bass guitar", _ => "Guitar (combo)"
        };

        // ------------------------------------------------------------ time → ticks
        /// <summary>Beat map: times[k] = second of beat k (k=0 is the start of bar 1 = tick 960).</summary>
        static (double[] times, List<SMeasure> measures, List<(int, double)> tempos)? BeatMap(List<(double time, int measure)> ebeats)
        {
            int f = -1;
            for (int i = 0; i < ebeats.Count; i++) if (ebeats[i].measure > 0) { f = i; break; }
            if (f < 0 || ebeats.Count - f < 2) return null;
            var times = new List<double>();
            var measures = new List<SMeasure>();
            int curStart = -1, count = 0, number = 0;
            for (int i = f; i < ebeats.Count; i++)
            {
                times.Add(ebeats[i].time);
                int k = i - f;
                if (ebeats[i].measure > 0)
                {
                    if (curStart >= 0)
                    {
                        number++;
                        measures.Add(new SMeasure(number, TPQ + curStart * TPQ, count * TPQ, count, 4, ""));
                    }
                    curStart = k; count = 0;
                }
                count++;
            }
            if (curStart >= 0 && count > 0)
            {
                number++;
                measures.Add(new SMeasure(number, TPQ + curStart * TPQ, count * TPQ, count, 4, ""));
            }
            var tempos = new List<(int, double)>();
            double lastBpm = -1.0;
            for (int k = 0; k < times.Count; k++)
            {
                double dt = k + 1 < times.Count ? times[k + 1] - times[k] : times[k] - times[k - 1];
                if (dt <= 0.0001) continue;
                double bpm = Math.Round(60.0 / dt, 2);
                if (Math.Abs(bpm - lastBpm) > 0.05) { tempos.Add((TPQ + k * TPQ, bpm)); lastBpm = bpm; }
            }
            if (tempos.Count == 0) tempos.Add((0, 120.0));
            else tempos.Insert(0, (0, tempos[0].Item2));
            return (times.ToArray(), measures, tempos);
        }

        static double TickAt(double[] times, double t)
        {
            int n = times.Length;
            if (t <= times[0]) return TPQ + TPQ * (t - times[0]) / Math.Max(0.001, times[1] - times[0]);
            if (t >= times[n - 1]) return TPQ + TPQ * ((n - 1) + (t - times[n - 1]) / Math.Max(0.001, times[n - 1] - times[n - 2]));
            int lo = 0, hi = n - 1;
            while (hi - lo > 1)
            {
                int mid = (lo + hi) >> 1;
                if (times[mid] <= t) lo = mid; else hi = mid;
            }
            return TPQ + TPQ * (lo + (t - times[lo]) / (times[lo + 1] - times[lo]));
        }

        static void MarkSections(List<(string name, int number, double start)> sections, List<SMeasure> measures, double[] times)
        {
            foreach (var s in sections)
            {
                double tk = TickAt(times, s.start);
                foreach (var m in measures)
                {
                    if (tk >= m.Start - 1 && tk < m.Start + m.Length)
                    {
                        string nm = SectionNames.TryGetValue(s.name, out var v) ? v : Cap(s.name);
                        if (s.number > 1) nm += $" {s.number}";
                        if (m.Marker == "") m.Marker = nm;
                        break;
                    }
                }
            }
        }

        static string Cap(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);

        // ------------------------------------------------------------ tracks
        List<STrack> TracksFor(string kind, RsData d, double[] times, List<SMeasure> measures)
        {
            var o = new List<STrack>();
            if (d.Levels.Count == 0) return o;
            bool bass = kind == "bass" || d.Bass;
            int nstr = bass ? 4 : 6;
            var bas = bass ? BassBase : GuitarBase;
            var orig = new List<int>();
            for (int i = 0; i < nstr; i++)
            {
                int rs = nstr - 1 - i;
                orig.Add(bas[rs] + d.Tuning[rs] + (bass ? 0 : d.Capo));
            }
            var variants = new List<(string suffix, int target)> { ("", 99999) };
            List<int> heroes = new();
            foreach (var it in d.PhraseIters) if (it.Hero.Count >= 3) { heroes = it.Hero; break; }
            if (d.Levels.Count > 1 && heroes.Count >= 3)
                variants = new() { (" · full", 99999), (" · medium", heroes[1]), (" · easy", heroes[0]) };
            foreach (var (suffix, target) in variants)
            {
                var beats = BeatsForLevel(d, target, times, measures, nstr);
                if (!bass && d.Capo > 0) RelativeToCapo(beats, d.Capo);
                if (beats.Count == 0) continue;
                var tr = TrackBuilder.BuildTrack(KindName(kind) + suffix, orig, measures, beats, d.Capo);
                if (tr != null) o.Add(tr);
            }
            return o;
        }

        /// <summary>Rocksmith numbers frets from the nut and writes 0 for a string held only by the capo. The app, like
        /// tablature, counts from the capo.</summary>
        internal static void RelativeToCapo(List<RawBeat> beats, int capo)
        {
            foreach (var n in beats.SelectMany(b => b.Notes))
            {
                if (n.Fret > 0) n.Fret = Math.Max(0, n.Fret - capo);
                if (n.SlideTo >= 0) n.SlideTo = Math.Max(0, n.SlideTo - capo);
            }
        }

        /// <summary>Marks the notes that carry on from the previous one on their string (linkNext in the chart).</summary>
        static void ResolveLinks(List<RawBeat> beats, HashSet<RawNote> linking)
        {
            var last = new Dictionary<int, RawNote>();
            foreach (var b in beats)
                foreach (var n in b.Notes)
                {
                    if (last.TryGetValue(n.String, out var from) && linking.Contains(from) && n.Kind == NoteKind.Normal)
                    {
                        // same pitch held on: a tie; anything else (slide target, further bend) is heard but not picked
                        if (from.Fret == n.Fret && from.Bend == n.Bend && n.Bend == 0 && n.SlideTo < 0) n.Kind = NoteKind.Tie;
                        else n.Tech |= Tech.Linked;
                    }
                    last[n.String] = n;
                }
        }

        class Slot { public int Tick, Dur; public List<RawNote> Notes = new(); public string Chord = "", Stroke = ""; }

        List<RawBeat> BeatsForLevel(RsData d, int target, double[] times, List<SMeasure> measures, int nstr)
        {
            var keys = d.Levels.Keys.ToList();
            var ranges = new List<(double t0, double t1, int level)>();
            if (d.PhraseIters.Count == 0) ranges.Add((-1.0, 1.0e9, keys[0]));
            else
                for (int i = 0; i < d.PhraseIters.Count; i++)
                {
                    double t0 = d.PhraseIters[i].Time;
                    double t1 = i + 1 < d.PhraseIters.Count ? d.PhraseIters[i + 1].Time : 1.0e9;
                    int pid = d.PhraseIters[i].Phrase;
                    int md = pid < d.Phrases.Count ? d.Phrases[pid].maxDiff : 0;
                    int want = Math.Min(target, md);
                    int lv = keys[0];
                    foreach (var k in keys) if (k <= want) lv = k;
                    ranges.Add((t0, t1, lv));
                }
            var byTick = new Dictionary<int, Slot>();
            var linking = new HashSet<RawNote>();
            foreach (var r in ranges)
            {
                var lv = d.Levels[r.level];
                foreach (var nt in lv.Notes)
                {
                    double t = nt.Time;
                    if (t < r.t0 || t >= r.t1) continue;
                    int tk = (int)Math.Round(TickAt(times, t), MidpointRounding.AwayFromZero);
                    if (!byTick.TryGetValue(tk, out var e)) { e = new Slot { Tick = tk }; byTick[tk] = e; }
                    int st = nstr - nt.String;
                    if (st < 1 || st > nstr) continue;
                    var raw = new RawNote(st, nt.Fret, nt.Mute ? NoteKind.Dead : NoteKind.Normal) { Bend = nt.Bend, Tech = nt.Tech, SlideTo = nt.SlideTo };
                    if (nt.LinkNext) linking.Add(raw);
                    e.Notes.Add(raw);
                    e.Dur = Math.Max(e.Dur, DurTicks(times, t, nt.Sustain, tk));
                }
                foreach (var ch in lv.Chords)
                {
                    double t2 = ch.Time;
                    if (t2 < r.t0 || t2 >= r.t1) continue;
                    int tk2 = (int)Math.Round(TickAt(times, t2), MidpointRounding.AwayFromZero);
                    var tpl = ch.Id >= 0 && ch.Id < d.Templates.Count ? d.Templates[ch.Id] : null;
                    var e2 = new Slot { Tick = tk2 };
                    if (tpl != null) e2.Chord = (tpl.Display != "" ? tpl.Display : tpl.Name).Trim();
                    if (ch.Strum is "down" or "up") e2.Stroke = ch.Strum;
                    if (ch.Notes.Count > 0)
                    {
                        foreach (var cn in ch.Notes)
                        {
                            int st2 = nstr - cn.String;
                            if (st2 >= 1 && st2 <= nstr)
                            {
                                // the fingering may only be written in the chord template
                                int finger = cn.LeftHand >= 0 ? cn.LeftHand : tpl != null && cn.String >= 0 && cn.String < 6 ? tpl.Fingers[cn.String] : -1;
                                var raw = new RawNote(st2, cn.Fret, cn.Mute ? NoteKind.Dead : NoteKind.Normal) { Bend = cn.Bend, Tech = cn.Tech, SlideTo = cn.SlideTo, Finger = finger };
                                if (cn.LinkNext) linking.Add(raw);
                                e2.Notes.Add(raw);
                                e2.Dur = Math.Max(e2.Dur, DurTicks(times, t2, cn.Sustain, tk2));
                            }
                        }
                    }
                    else if (tpl != null)
                    {
                        // repeated chord with no notes of its own: taken from the template
                        for (int s = 0; s < Math.Min(nstr, 6); s++)
                            if (tpl.Frets[s] >= 0)
                            {
                                var raw = new RawNote(nstr - s, tpl.Frets[s], ch.Mute ? NoteKind.Dead : NoteKind.Normal) { Tech = ch.Tech, Finger = tpl.Fingers[s] };
                                if (ch.LinkNext) linking.Add(raw);
                                e2.Notes.Add(raw);
                            }
                    }
                    if (e2.Notes.Count == 0) continue;
                    byTick[tk2] = e2;
                }
            }
            var beats = new List<RawBeat>();
            int mi = 0;
            foreach (int tk3 in byTick.Keys.OrderBy(x => x))
            {
                var e3 = byTick[tk3];
                if (e3.Notes.Count == 0) continue;
                while (mi + 1 < measures.Count && measures[mi + 1].Start <= tk3) mi++;
                if (tk3 < measures[0].Start - 60) continue;      // before the first bar there is nothing to play
                beats.Add(new RawBeat { Tick = tk3, Dur = Math.Max(e3.Dur, 120), Notes = e3.Notes, Text = "", Measure = measures[mi].Number, Stroke = e3.Stroke, Chord = e3.Chord });
            }
            ResolveLinks(beats, linking);
            return beats;
        }

        static int DurTicks(double[] times, double t, double sustain, int tick0)
        {
            if (sustain <= 0.001) return 0;
            return Math.Max(0, (int)Math.Round(TickAt(times, t + sustain), MidpointRounding.AwayFromZero) - tick0);
        }

        // ------------------------------------------------------------ cover and audio
        static string Cover(Psarc ps, string dir)
        {
            string best = ""; long bestN = 0;
            foreach (var n in ps.Find("gfxassets/album_art/", ".dds"))
            {
                long sz = ps.SizeOf(n);
                if (sz > bestN && sz < 400000) { best = n; bestN = sz; }
            }
            if (best == "") return "";
            using var img = new Image();
            if (img.LoadDdsFromBuffer(ps.Read(best)) != Error.Ok) return "";
            if (img.IsCompressed()) img.Decompress();
            img.SavePng(dir.PathJoin("cover.png"));
            return "cover.png";
        }

        string Audio(Psarc ps, string dir)
        {
            string wem = ""; long wemN = 0;
            foreach (var n in ps.Names.Where(n => n.StartsWith("audio/", StringComparison.OrdinalIgnoreCase) && n.EndsWith(".wem", StringComparison.OrdinalIgnoreCase)))
            {
                long sz = ps.SizeOf(n);
                if (sz > wemN) { wem = n; wemN = sz; }
            }
            if (wem == "") { Warnings.Add(I18n.T("The file has no audio.")); return ""; }
            Rep(0.76, I18n.T("Extracting the audio…"));
            string tempBase = System.IO.Path.GetFullPath(dir.PathJoin($"audio_{Guid.NewGuid():N}"));
            string wemPath = tempBase + ".wem", wav = tempBase + ".wav", ogg = tempBase + ".ogg";
            try
            {
                using (var stream = System.IO.File.Create(wemPath))
                    if (!ps.CopyTo(wem, stream, Cancelled)) { Warnings.Add(I18n.T("Could not write the audio.")); return ""; }
                if (IsCancelled()) return "";
                Rep(0.82, I18n.T("Decoding the audio…"));
                bool wemOk;
                string wemErr;
                using (var wemStream = System.IO.File.OpenRead(wemPath))
                    wemOk = WemDecoder.TryConvertToOgg(wemStream, ogg, out wemErr, Cancelled);
                if (IsCancelled()) return "";
                if (wemOk)
                {
                    System.IO.File.Move(ogg, dir.PathJoin("audio.ogg"), true);
                    return "audio.ogg";
                }
                GD.PushWarning($"[psarc] built-in WEM decoder failed ({wemErr}); trying vgmstream fallback.");
                var (vgm, ffmpeg) = _audioTools ??= Tools();
                if (vgm == "")
                {
                    Warnings.Add(I18n.T(OperatingSystem.IsWindows()
                        ? "Could not decode this audio format (for non-Vorbis .wem, install vgmstream-cli: winget install vgmstream.vgmstream)."
                        : "Could not decode this audio format (for non-Vorbis .wem, install vgmstream-cli: yay -S vgmstream-cli-bin)."));
                    return "";
                }
                int code = Run(vgm, "-o", wav, wemPath);
                if (IsCancelled()) return "";
                if (code != 0 || !System.IO.File.Exists(wav))
                {
                    GD.PushWarning($"[psarc] {System.IO.Path.GetFileName(vgm)} exited with {code}");
                    Warnings.Add(I18n.T("vgmstream could not decode the audio."));
                    return "";
                }
                if (ffmpeg == "")
                {
                    System.IO.File.Move(wav, dir.PathJoin("audio.wav"), true);
                    Warnings.Add(I18n.T("Without ffmpeg the audio stays as WAV (it takes a lot of space)."));
                    return "audio.wav";
                }
                Rep(0.88, I18n.T("Compressing the audio…"));
                int c2 = Run(ffmpeg, "-nostdin", "-y", "-loglevel", "error", "-i", wav, "-c:a", "libvorbis", "-threads", "1", "-q:a", "5", ogg);
                if (IsCancelled()) return "";
                if (c2 != 0 || !System.IO.File.Exists(ogg))
                {
                    GD.PushWarning($"[psarc] {System.IO.Path.GetFileName(ffmpeg)} exited with {c2}");
                    Warnings.Add(I18n.T("ffmpeg could not compress the audio."));
                    return "";
                }
                System.IO.File.Move(ogg, dir.PathJoin("audio.ogg"), true);
                return "audio.ogg";
            }
            catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
            {
                Warnings.Add(I18n.T("Could not write the audio."));
                return "";
            }
            finally
            {
                foreach (string temp in new[] { wemPath, wav, ogg })
                    try { System.IO.File.Delete(temp); } catch { }
            }
        }

        public static string Slug(string s)
        {
            var o = new System.Text.StringBuilder();
            foreach (char ch in s)
                o.Append((ch >= 'a' && ch <= 'z') || (ch >= 'A' && ch <= 'Z') || (ch >= '0' && ch <= '9') || ch == '-' || ch == '_' ? ch : '_');
            return o.Length > 0 ? o.ToString() : "song";
        }
    }
}
