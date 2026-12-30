using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Godot;

namespace GuitarProGamer
{
    /// <summary>Saves and loads converted songs (own .rsong format, JSON text, same as the GDScript version).</summary>
    public static class SongIO
    {
        public const int Version = 1;

        public static JsonObject ToDict(SSong song)
        {
            var tracks = new JsonArray();
            foreach (var t in song.Tracks)
            {
                var ms = new JsonArray();
                foreach (var m in t.Measures) ms.Add(new JsonArray(m.Number, m.Start, m.Length, m.Num, m.Den, m.Marker));
                var evs = new JsonArray();
                foreach (var e in t.Events)
                {
                    var ns = new JsonArray();
                    foreach (var n in e.Notes)
                    {
                        var note = new JsonArray(n.String, n.Fret, n.Midi, n.Kind, n.Finger);
                        // optional tail, so that older files (five values) still load
                        bool extra = n.Tech != Tech.None || n.SlideTo >= 0 || n.GraceFret >= 0;
                        if (n.Bend > 0 || extra) note.Add(Math.Round(n.Bend, 2));
                        if (extra) { note.Add((int)n.Tech); note.Add(n.SlideTo); note.Add(n.GraceFret); }
                        ns.Add(note);
                    }
                    evs.Add(new JsonArray(e.Tick, e.Dur, ns, e.Text, e.Measure, e.Chord, e.Stroke, e.StrokeAuto));
                }
                var tun = new JsonArray(); foreach (var m in t.Tuning) tun.Add(m);
                tracks.Add(new JsonObject { ["name"] = t.Name, ["tuning"] = tun, ["capo"] = t.Capo, ["adapt"] = t.AdaptNote, ["measures"] = ms, ["events"] = evs });
            }
            var bt = new JsonArray(); foreach (var v in song.BeatTimes) bt.Add(Math.Round(v, 3));
            var tempos = new JsonArray(); foreach (var t in song.Tempos) tempos.Add(new JsonArray(t.tick, t.bpm));
            return new JsonObject
            {
                ["version"] = Version, ["title"] = song.Title, ["artist"] = song.Artist, ["album"] = song.Album, ["year"] = song.Year,
                ["tempos"] = tempos, ["audio"] = System.IO.Path.GetFileName(song.AudioPath), ["cover"] = System.IO.Path.GetFileName(song.CoverPath),
                ["beat_times"] = bt, ["cents"] = song.CentOffset, ["tracks"] = tracks
            };
        }

        public static string Save(SSong song, string path)
        {
            using var f = Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Write);
            if (f == null) return I18n.F("Could not write %s", path);
            f.StoreString(ToDict(song).ToJsonString());
            return "";
        }

        static int I(JsonNode n) => (int)Math.Round(Cfg.Num(n));
        static string S(JsonNode n) => n == null ? "" : n.ToString();

        static string ResolveRecording(string path, string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            string audio = path.GetBaseDir().PathJoin(name);
            return Godot.FileAccess.FileExists(audio) ? audio : "";
        }

        // Browsing a library should not construct every track and note.
        internal static (string path, double start) RecordingInfo(string path)
        {
            using var file = Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Read);
            if (file == null) return ("", 0);
            try
            {
                using var doc = System.Text.Json.JsonDocument.Parse(file.GetAsText());
                var root = doc.RootElement;
                if (!root.TryGetProperty("audio", out var audio)) return ("", 0);
                // Converted recordings may have a long silent count-in. Keep a
                // short lead-in so the first attack is audible in full.
                double start = 0;
                if (root.TryGetProperty("beat_times", out var beats) && beats.ValueKind == System.Text.Json.JsonValueKind.Array &&
                    beats.GetArrayLength() > 0 && beats[0].ValueKind == System.Text.Json.JsonValueKind.Number &&
                    beats[0].TryGetDouble(out double first)) start = Math.Max(0, first - .10);
                return (ResolveRecording(path, audio.GetString()), start);
            }
            catch (System.Text.Json.JsonException) { return ("", 0); }
            catch (InvalidOperationException) { return ("", 0); }
        }

        public static (SSong song, string error) LoadFile(string path)
        {
            string txt = Godot.FileAccess.GetFileAsString(path);
            if (txt == "") return (null, I18n.T("Could not read the file."));
            JsonObject d;
            try { d = JsonNode.Parse(txt) as JsonObject; } catch { d = null; }
            if (d == null || d["tracks"] == null) return (null, I18n.T("The file is not a valid converted song."));
            var s = new SSong { Title = S(d["title"]), Artist = S(d["artist"]), Album = S(d["album"]), Year = S(d["year"]), Path = path };
            string dir = path.GetBaseDir();
            s.AudioPath = ResolveRecording(path, S(d["audio"]));
            if (S(d["cover"]) != "" && Godot.FileAccess.FileExists(dir.PathJoin(S(d["cover"])))) s.CoverPath = dir.PathJoin(S(d["cover"]));
            if (d["cents"] != null) s.CentOffset = Cfg.Num(d["cents"]);
            if (d["beat_times"] is JsonArray bta) s.BeatTimes = bta.Select(v => Cfg.Num(v)).ToArray();
            if (d["tempos"] is JsonArray ta) foreach (var t in ta) s.Tempos.Add((I(t[0]), Cfg.Num(t[1])));
            foreach (var tdn in (JsonArray)d["tracks"])
            {
                var td = (JsonObject)tdn;
                var tr = new STrack { Name = S(td["name"]), Capo = td["capo"] != null ? I(td["capo"]) : 0, AdaptNote = S(td["adapt"]) };
                foreach (var m in (JsonArray)td["tuning"]) tr.Tuning.Add(I(m));
                foreach (var m in (JsonArray)td["measures"])
                    tr.Measures.Add(new SMeasure(I(m[0]), I(m[1]), I(m[2]), I(m[3]), I(m[4]), S(m[5])));
                foreach (var e in (JsonArray)td["events"])
                {
                    var ev = new SEvent { Tick = I(e[0]), Dur = I(e[1]) };
                    foreach (var n in (JsonArray)e[2])
                    {
                        var note = new SNote(I(n[0]), I(n[1]), I(n[2]), S(n[3]), I(n[4]));
                        int count = ((JsonArray)n).Count;
                        if (count > 5) note.Bend = Cfg.Num(n[5]);
                        if (count > 8) { note.Tech = (Tech)I(n[6]); note.SlideTo = I(n[7]); note.GraceFret = I(n[8]); }
                        if (note.Tech.HasFlag(Tech.Harmonic)) note.Shift = Technique.HarmonicShift(note.Fret);
                        ev.Notes.Add(note);
                    }
                    ev.Text = S(e[3]); ev.Measure = I(e[4]); ev.Chord = S(e[5]); ev.Stroke = S(e[6]); ev.StrokeAuto = e[7].GetValue<bool>();
                    tr.Events.Add(ev);
                }
                tr.Moves = TrackBuilder.ComputeMoves(tr.Events);
                s.Tracks.Add(tr);
            }
            if (s.Tracks.Count == 0) return (null, I18n.T("The song has no tracks."));
            return (s, "");
        }

        /// <summary>Summary data for the search box, next to the song.</summary>
        public static void SaveMeta(SSong song, string path)
        {
            using var f = Godot.FileAccess.Open(System.IO.Path.ChangeExtension(path, "meta.json"), Godot.FileAccess.ModeFlags.Write);
            f?.StoreString(SongCatalog.MetaOf(song).ToJsonString());
        }
    }

    public static class SongLoader
    {
        public static readonly string[] Supported = { "gp3", "gp4", "gp5", "gpx", "gp", "rsong" };

        public static (SSong song, string error) Load(string path)
        {
            string ext = path.GetExtension().ToLowerInvariant();
            if (!Supported.Contains(ext))
                return (null, I18n.T("Unsupported format: use a Guitar Pro file (.gp3 .gp4 .gp5 .gpx or .gp) or a converted song (.rsong)."));
            try
            {
                if (ext == "rsong") return SongIO.LoadFile(path);
                if (ext == "gp5")
                {
                    string lesson = SongFolder.UpdatedLesson(path);
                    if (lesson != path) return GpBinary.ParseBytes(Godot.FileAccess.GetFileAsBytes(lesson), path);
                }
                if (ext is "gp3" or "gp4" or "gp5") return GpBinary.Parse(path);
                return GpifReader.Parse(path);
            }
            catch (Exception e)
            {
                return (null, I18n.F("Error reading the file: %s (position %d).", e.Message, 0));
            }
        }
    }
}
