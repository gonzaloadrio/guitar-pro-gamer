using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Godot;

namespace GuitarProGamer
{
    public class CatalogEntry
    {
        public string Title = "", Artist = "", Album = "", Year = "", Path = "", Source = "", Key = "", CoverPath = "", Cover = "", Fold = "";
        public double Bpm, Duration;
        string _sortTitle, _sortArtist;
        public string SortTitle => _sortTitle ??= SongCatalog.Fold(Title);
        public string SortArtist => _sortArtist ??= SongCatalog.Fold(Artist);
        public bool Audio;
        public bool Unconverted => Source == "psarc";
        public long Mtime;
        public List<string> Tracks = new();
        public BestInfo Best = new();
        /// <summary>Playing data (tuning, notes per minute, chords…); null while the song has not been analyzed yet.</summary>
        public SongStats Stats => SongCatalog.StatsFor(Path, Mtime);
    }

    public class TrackStat
    {
        public double Npm; public List<int> Tuning = new();
        public List<SEvent> Shapes = new();
        public HashSet<string> ChordNames = new(StringComparer.OrdinalIgnoreCase);
        public int ChordPct, Notes, MaxFret, FretMask; public bool Adapted;
        public double ChangesPm;      // chord changes per minute
        public double Hard;           // 0–1: how closed the chord shapes are (0 open chords · 0.5 power chords · 1 barre / wide stretch)
        public double Difficulty;
    }

    /// <summary>What it takes to play a song: computed once per file in the background and kept in the catalog cache.</summary>
    public class SongStats
    {
        public const int Ver = 5;
        public List<int> Tuning = new();          // 6th → 1st string, capo applied; empty if there is no plain 6-string track
        public List<TrackStat> Tracks = new();    // same order as CatalogEntry.Tracks
        public List<string> Chords = new();       // most used chord names
        public int NChords;
        public double NpmMin, NpmMax, Difficulty; public int ChordMin, ChordMax, MaxFret;
        public string TuningKey => string.Join(",", Tuning);

        public IEnumerable<TrackStat> Guitar() { var g = Tracks.Where(t => !t.Adapted && t.Notes > 0).ToList(); return g.Count > 0 ? g : Tracks; }

        public void Derive()
        {
            var g = Guitar().ToList();
            if (g.Count == 0) return;
            NpmMin = g.Min(t => t.Npm); NpmMax = g.Max(t => t.Npm);
            ChordMin = g.Min(t => t.ChordPct); ChordMax = g.Max(t => t.ChordPct); MaxFret = g.Max(t => t.MaxFret);
            foreach (var t in Tracks) t.Difficulty = TrackDifficulty(t);
            Difficulty = g.Max(t => t.Difficulty);
            ChangesMax = g.Max(t => t.ChangesPm);
        }

        public double ChangesMax;

        /// <summary>Rough estimate, 1–5. Speed is the base; chords add through how often they change, how closed their
        /// shapes are (weighted by how much of the track is chords) and how many different ones there are; plus high frets.</summary>
        double TrackDifficulty(TrackStat t)
        {
            if (t.Notes == 0) return 1.0;
            // constants tuned on a library of 425 songs so that most land on 3 and few on 1 or 5
            double speed = 4.0 * (t.Npm - 110.0) / 300.0;
            double changes = Math.Clamp(t.ChangesPm / 90.0, 0.0, 1.0) * 0.9;
            double shapes = t.Hard * (t.ChordPct / 100.0) * 0.8;
            double variety = (Math.Min(NChords, 25) - 11) / 20.0 * 0.4 * Math.Min(t.ChordPct / 30.0, 1.0);
            return Math.Clamp(1.0 + speed + changes + shapes + variety + (t.MaxFret > 15 ? 0.3 : 0.0), 1.0, 5.0);
        }

        public JsonObject ToJson()
        {
            var tr = new JsonArray();
            foreach (var t in Tracks)
            {
                var shapes = new JsonArray();
                foreach (var e in t.Shapes)
                {
                    var shape = new JsonArray(e.Chord);
                    foreach (var n in e.Notes) shape.Add(new JsonArray(n.String, n.Fret, n.Finger));
                    shapes.Add(shape);
                }
                tr.Add(new JsonArray(t.Npm, t.ChordPct, t.Notes, t.MaxFret, t.Adapted,
                    Math.Round(t.ChangesPm, 1), Math.Round(t.Hard, 2),
                    new JsonArray(t.Tuning.Select(m => (JsonNode)JsonValue.Create(m)).ToArray()), shapes, new JsonArray(t.ChordNames.Select(n => (JsonNode)JsonValue.Create(n)).ToArray()), t.FretMask));
            }
            var tun = new JsonArray(); foreach (var m in Tuning) tun.Add(m);
            var ch = new JsonArray(); foreach (var c in Chords) ch.Add(c);
            return new JsonObject { ["v"] = Ver, ["tun"] = tun, ["ch"] = ch, ["nch"] = NChords, ["tr"] = tr };
        }

        public static SongStats FromJson(JsonObject j)
        {
            try
            {
                if (j == null || (int)Cfg.Num(j["v"]) != Ver) return null;
                var s = new SongStats { NChords = (int)Cfg.Num(j["nch"]) };
                foreach (var m in (JsonArray)j["tun"]) s.Tuning.Add((int)Cfg.Num(m));
                foreach (var c in (JsonArray)j["ch"]) s.Chords.Add(c.ToString());
                foreach (var t in (JsonArray)j["tr"])
                {
                    var track = new TrackStat { Npm = Cfg.Num(t[0]), ChordPct = (int)Cfg.Num(t[1]), Notes = (int)Cfg.Num(t[2]), MaxFret = (int)Cfg.Num(t[3]), Adapted = t[4].GetValue<bool>(), ChangesPm = Cfg.Num(t[5]), Hard = Cfg.Num(t[6]), Tuning = t[7].AsArray().Select(m => (int)Cfg.Num(m)).ToList() };
                    track.FretMask = (int)Cfg.Num(t[10]);
                    foreach (var name in t[9].AsArray()) track.ChordNames.Add(name.ToString());
                    foreach (var shape in t[8].AsArray())
                    {
                        var ev = new SEvent { Chord = shape[0].ToString() };
                        foreach (var n in shape.AsArray().Skip(1))
                            ev.Notes.Add(new SNote((int)Cfg.Num(n[0]), (int)Cfg.Num(n[1]), 0, NoteKind.Normal, (int)Cfg.Num(n[2])));
                        track.Shapes.Add(ev);
                    }
                    s.Tracks.Add(track);
                }
                s.Derive();
                return s;
            }
            catch { return null; }
        }

        static double Sec(SSong s, double tick)
        {
            if (s.BeatTimes.Length > 1) return s.AudioTimeAt(tick);
            double t = 0, last = 0, bpm = s.Tempos.Count > 0 ? s.Tempos[0].bpm : 120.0;
            foreach (var (tk, b) in s.Tempos)
            {
                if (tk >= tick) break;
                if (tk > last) { t += (tk - last) / SongModel.TPQ * 60.0 / bpm; last = tk; }
                bpm = b;
            }
            return t + (tick - last) / SongModel.TPQ * 60.0 / Math.Max(bpm, 1.0);
        }

        public static SongStats Compute(SSong song)
        {
            var st = new SongStats();
            var names = new Dictionary<string, int>();
            foreach (var t in song.Tracks)
            {
                var shapes = new List<SEvent>();
                var chordsOnTrack = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                int notes = 0, chords = 0, maxFret = 0, fretMask = 0; int first = -1, last = -1;
                int changes = 0; double hard = 0; string prevShape = "";
                foreach (var e in t.Events)
                {
                    int pc = 0, lo = 99, hi = 0, open = 0;
                    foreach (var n in e.Notes) if (n.Playable)
                    {
                        if (n.Fret is >= 0 and <= 24) fretMask |= 1 << n.Fret;
                        pc++; maxFret = Math.Max(maxFret, n.Fret);
                        if (n.Fret == 0) open++; else { lo = Math.Min(lo, n.Fret); hi = Math.Max(hi, n.Fret); }
                    }
                    if (pc == 0) continue;
                    notes++;
                    if (pc >= 2)
                    {
                        chords++;
                        if (e.Chord != "") chordsOnTrack.Add(e.Chord);
                        if (shapes.Count < 3 && e.Chord != "" && shapes.All(s => s.Chord != e.Chord))
                            shapes.Add(new SEvent { Chord = e.Chord, Notes = e.Playable() });
                        string shape = string.Join(" ", e.Notes.Where(n => n.Playable).OrderBy(n => n.String).Select(n => $"{n.String}:{n.Fret}"));
                        if (prevShape != "" && shape != prevShape) changes++;
                        prevShape = shape;
                        // open chords are the easy ones; closed shapes need a barre or a firm grip, wide ones a stretch
                        bool wide = hi - lo >= 4;
                        hard += wide ? 1.0 : open > 0 ? 0.0 : pc >= 4 ? 1.0 : 0.5;
                    }
                    if (first < 0) first = e.Tick;
                    last = e.Tick;
                    if (!t.Adapted && pc >= 2 && e.Chord != "") names[e.Chord] = names.GetValueOrDefault(e.Chord) + 1;
                }
                double span = notes > 1 ? Sec(song, last) - Sec(song, first) : 0.0;
                st.Tracks.Add(new TrackStat { FretMask = fretMask, ChordNames = chordsOnTrack, Shapes = shapes, Tuning = t.Adapted ? new() : t.Tuning.AsEnumerable().Reverse().Select(m => m - t.Capo).ToList(), ChangesPm = span > 5.0 ? changes / (span / 60.0) : 0.0, Hard = chords > 0 ? hard / chords : 0.0, Npm = span > 5.0 ? notes / (span / 60.0) : 0.0, ChordPct = chords > 0 ? Math.Max(1, (int)Math.Round(100.0 * chords / notes)) : 0, Notes = notes, MaxFret = maxFret, Adapted = t.Adapted });
                if (st.Tuning.Count == 0 && t.Tuning.Count == 6 && !t.Adapted)
                    for (int k = 5; k >= 0; k--) st.Tuning.Add(t.Tuning[k] - t.Capo);
            }
            st.NChords = names.Count;
            st.Chords = names.OrderByDescending(kv => kv.Value).Take(16).Select(kv => kv.Key).ToList();
            st.Derive();
            return st;
        }
    }

    public class BestInfo { public int Stars, Acc, Plays, Score; }

    /// <summary>List of all available songs (examples, Guitar Pro files and converted .psarc songs)
    /// with their data for the search box. Keeps a cache in user://catalogo.json to open fast.</summary>
    public static class SongCatalog
    {
        public const string ExamplesDir = "res://canciones";
        static readonly string[] GpExt = { "gp3", "gp4", "gp5", "gpx", "gp" };
        const string Cache = "user://catalogo.json";

        public static string ConvDir() => Cfg.GetS("conv_dir", ProjectSettings.GlobalizePath("user://convertidas"));

        /// <summary>Progress key of a song (converted songs are all named “cancion.rsong”; they are told apart by their folder).</summary>
        public static string KeyFor(string path)
        {
            if (path.GetExtension().ToLowerInvariant() == "rsong") return path.GetBaseDir().GetFile() + ".rsong";
            return path.GetFile();
        }

        public static JsonObject MetaOf(SSong song)
        {
            var bpms = song.Tempos.Select(t => t.bpm).OrderBy(x => x).ToList();
            double bpm = bpms.Count == 0 ? 0.0 : bpms[bpms.Count / 2];
            double dur = song.BeatTimes.Length > 1 ? song.BeatTimes[^1] - song.BeatTimes[0] : 0.0;
            var tr = new JsonArray(); foreach (var t in song.Tracks) tr.Add(t.Name);
            return new JsonObject
            {
                ["title"] = song.Title, ["artist"] = song.Artist, ["album"] = song.Album, ["year"] = song.Year, ["bpm"] = Math.Round(bpm, 1),
                ["tracks"] = tr, ["audio"] = song.AudioPath != "", ["cover"] = System.IO.Path.GetFileName(song.CoverPath), ["duration"] = Math.Round(dur)
            };
        }

        // ---------------------------------------------------------------- playing data (background analysis)
        static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (long mt, SongStats st)> _stats = new();
        static readonly object _ioLock = new();
        static readonly object _analysisLock = new();
        static List<CatalogEntry> _last;
        static volatile bool _busy;
        /// <summary>Grows every time a song is analyzed, so the views know when to refresh.</summary>
        public static volatile int StatsVersion;
        public static volatile int StatsPending;
        public static bool Analyzing => _busy;

        public static SongStats StatsFor(string path, long mtime) => _stats.TryGetValue(path, out var v) && v.mt == mtime ? v.st : null;

        // A refresh can arrive while a previous batch is still being analyzed.
        // Keep only the newest snapshot and use one worker for the cache.
        internal static void StartAnalysis(List<CatalogEntry> entries)
        {
            lock (_analysisLock)
            {
                _last = entries;
                if (_busy) return;
                _busy = true;
            }
            Task.Run(() =>
            {
                try
                {
                    var todo = entries.Where(e => e.Stats == null).ToList();
                    StatsPending = todo.Count;
                    int done = 0, checkpoint = 60;
                    foreach (var e in todo)
                    {
                        SongStats st = null;
                        try { var (song, _) = SongLoader.Load(e.Path); if (song != null) st = SongStats.Compute(song); } catch { }
                        _stats[e.Path] = (e.Mtime, st ?? new SongStats());
                        StatsPending = todo.Count - (++done);
                        StatsVersion++;
                        // Rewriting the entire library every 60 songs becomes quadratic.
                        if (done == checkpoint && done < todo.Count) { WriteCache(entries); checkpoint *= 2; }
                    }
                    if (done > 0) WriteCache(entries);
                }
                finally
                {
                    lock (_analysisLock)
                    {
                        _busy = false; StatsPending = 0;
                        if (entries != _last) StartAnalysis(_last);
                    }
                }
            });
        }

        static string NormName(string path) => path.GetFile().GetBaseName().Replace("_", " ").Replace("-", " ");

        public static Task<List<CatalogEntry>> ScanAsync(IEnumerable<string> extraPaths = null)
        {
            // Snapshot mutable application state before touching the filesystem on a worker.
            string bas = ConvDir();
            var dirs = Cfg.GetStrList("song_dirs");
            var hidden = Cfg.GetStrList("hidden_songs").ToHashSet();
            var extra = extraPaths?.ToArray();
            var best = ProgressBySong();
            List<CatalogEntry> Read() => ScanFiles(bas, dirs, hidden, extra, best);
            if (dirs.Count == 0 && !DirAccess.DirExistsAbsolute(bas) &&
                (extra == null || extra.All(p => p.StartsWith("res://"))))
                return Task.FromResult(Read());
            return Task.Run(Read);
        }

        static List<CatalogEntry> ScanFiles(string bas, List<string> dirs, HashSet<string> seen,
            string[] extraPaths, Dictionary<string, BestInfo> best)
        {
            var cache = ReadCache();
            var o = new List<CatalogEntry>();
            foreach (var f in DirAccess.GetFilesAt(ExamplesDir))
                if (GpExt.Contains(f.GetExtension().ToLowerInvariant())) Add(o, seen, cache, ExamplesDir.PathJoin(f), "example");
            if (DirAccess.DirExistsAbsolute(bas))
                foreach (var d in DirAccess.GetDirectoriesAt(bas))
                {
                    string rs = bas.PathJoin(d).PathJoin("cancion.rsong");
                    if (Godot.FileAccess.FileExists(rs)) Add(o, seen, cache, rs, "converted");
                }
            foreach (var dd in dirs)
                if (DirAccess.DirExistsAbsolute(dd))
                    foreach (var f in DirAccess.GetFilesAt(dd))
                    {
                        string ext = f.GetExtension().ToLowerInvariant();
                        if (GpExt.Contains(ext)) Add(o, seen, cache, dd.PathJoin(f), "gp");
                        else if (ext == "rsong") Add(o, seen, cache, dd.PathJoin(f), "converted");
                    }
            if (extraPaths != null)
                foreach (var p in extraPaths)
                    if (Godot.FileAccess.FileExists(p))
                        Add(o, seen, cache, p, p.GetExtension().ToLowerInvariant() == "rsong" ? "converted" : "gp");
            foreach (var e in o)
            {
                e.Fold = LibraryTracks.SearchText($"{e.Title} {e.Artist} {e.Album} {e.Year} {string.Join(" ", e.Tracks.Select(t => I18n.Data(t)))}");
                if (best.TryGetValue(e.Key, out var progress)) e.Best = progress;
            }
            return o;
        }

        static void Add(List<CatalogEntry> o, HashSet<string> seen, JsonObject cache, string path, string source)
        {
            if (!seen.Add(path)) return;
            long mt = path.StartsWith("res://") ? 0 : (long)Godot.FileAccess.GetModifiedTime(path);
            JsonObject meta = null;
            if (cache[path] is JsonObject c && c["mtime"] != null && (long)Cfg.Num(c["mtime"]) == mt && c["meta"] is JsonObject cm)
            {
                meta = cm;
                if (StatsFor(path, mt) == null && SongStats.FromJson(c["stats"] as JsonObject) is SongStats cs) _stats[path] = (mt, cs);
            }
            else
            {
                meta = LoadMeta(path);
                if (meta == null) return;
            }
            string S(string k) => meta[k]?.ToString() ?? "";
            var e = new CatalogEntry
            {
                Title = S("title"), Artist = S("artist"), Album = S("album"), Year = S("year"), Path = path, Source = source, Mtime = mt,
                Key = KeyFor(path), Cover = S("cover"), Audio = meta["audio"] is JsonValue av && av.TryGetValue<bool>(out var ab) && ab,
                Bpm = meta["bpm"] is JsonValue bv ? Cfg.Num(bv) : 0, Duration = meta["duration"] is JsonValue dv ? Cfg.Num(dv) : 0,
            };
            if (meta["tracks"] is JsonArray ta) foreach (var t in ta) e.Tracks.Add(t.ToString());
            e.CoverPath = e.Cover != "" ? path.GetBaseDir().PathJoin(e.Cover) : "";
            if (e.Title.Trim() == "") e.Title = NormName(path);
            o.Add(e);
        }

        static JsonObject LoadMeta(string path)
        {
            if (path.GetExtension().ToLowerInvariant() == "rsong")
            {
                string mp = path.GetBaseDir().PathJoin("cancion.meta.json");
                if (Godot.FileAccess.FileExists(mp))
                    try { if (JsonNode.Parse(Godot.FileAccess.GetFileAsString(mp)) is JsonObject j && j["title"] != null) return j; } catch { }
            }
            var (song, _) = SongLoader.Load(path);
            return song == null ? null : MetaOf(song);
        }

        static JsonObject ReadCache()
        {
            if (!Godot.FileAccess.FileExists(Cache)) return new JsonObject();
            string text;
            lock (_ioLock) text = Godot.FileAccess.GetFileAsString(Cache);
            try { return JsonNode.Parse(text) as JsonObject ?? new JsonObject(); } catch { return new JsonObject(); }
        }

        static void WriteCache(List<CatalogEntry> entries)
        {
            var d = new JsonObject();
            foreach (var e in entries)
            {
                var tr = new JsonArray(); foreach (var t in e.Tracks) tr.Add(t);
                var row = new JsonObject
                {
                    ["mtime"] = e.Mtime,
                    ["meta"] = new JsonObject { ["title"] = e.Title, ["artist"] = e.Artist, ["album"] = e.Album, ["year"] = e.Year, ["bpm"] = e.Bpm,
                        ["tracks"] = tr, ["audio"] = e.Audio, ["cover"] = e.Cover, ["duration"] = e.Duration }
                };
                if (e.Stats is SongStats st) row["stats"] = st.ToJson();
                d[e.Path] = row;
            }
            string txt = d.ToJsonString();
            lock (_ioLock)
            {
                using var f = Godot.FileAccess.Open(Cache, Godot.FileAccess.ModeFlags.Write);
                f?.StoreString(txt);
            }
        }

        /// <summary>Maximum stars and best percentage of a song across all its tracks.</summary>
        static Dictionary<string, BestInfo> ProgressBySong()
        {
            var result = new Dictionary<string, BestInfo>();
            foreach (var kv in Cfg.Songs())
            {
                int split = kv.Key.LastIndexOf('#');
                if (split < 0 || kv.Value is not JsonObject e) continue;
                string key = kv.Key[..split];
                if (!result.TryGetValue(key, out var best)) result[key] = best = new BestInfo();
                best.Stars = Math.Max(best.Stars, Cfg.EI(e, "stars"));
                best.Acc = Math.Max(best.Acc, Cfg.EI(e, "best_acc"));
                best.Score = Math.Max(best.Score, Cfg.EI(e, "best_score"));
                best.Plays += Cfg.EI(e, "plays");
            }
            return result;
        }

        /// <summary>To search ignoring case and accents.</summary>
        public static string Fold(string s)
        {
            var t = s.ToLowerInvariant();
            foreach (var (a, b) in new[] { ("á", "a"), ("à", "a"), ("ä", "a"), ("é", "e"), ("è", "e"), ("ë", "e"), ("í", "i"), ("ï", "i"),
                ("ó", "o"), ("ö", "o"), ("ú", "u"), ("ü", "u"), ("ñ", "n"), ("_", " "), ("-", " ") })
                t = t.Replace(a, b);
            return t;
        }
    }
}
