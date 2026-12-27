using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;

namespace GuitarProGamer
{
    /// <summary>Guitar Pro 6 (.gpx) and 7/8 (.gp) reader: the score is an XML (score.gpif) inside a custom container
    /// (.gpx: compressed BCFZ + BCFS file system) or inside a normal ZIP (.gp).</summary>
    public static class GpifReader
    {
        const int TPQ = SongModel.TPQ;
        const long MaxFile = 120000000;
        static readonly Dictionary<string, int> NoteTicks = new()
        {
            ["whole"] = 3840, ["half"] = 1920, ["quarter"] = 960, ["eighth"] = 480, ["16th"] = 240, ["32nd"] = 120, ["64th"] = 60, ["128th"] = 30
        };

        // ------------------------------------------------------------ containers
        static int I32(byte[] b, int o) => b[o] | (b[o + 1] << 8) | (b[o + 2] << 16) | (b[o + 3] << 24);

        /// <summary>Decompresses the Guitar Pro 6 BCFZ container (bits, with references to what was already written).</summary>
        public static byte[] BcfzDecompress(byte[] data)
        {
            int expected = I32(data, 4);
            if (expected <= 0 || expected > 300000000) return Array.Empty<byte>();
            int srcLen = data.Length - 8;
            int Bit(int p) => (data[8 + (p >> 3)] >> (7 - (p & 7))) & 1;
            long nbits = (long)srcLen * 8;
            var o = new List<byte>(expected);
            int pos = 0;
            while (o.Count < expected)
            {
                if (pos + 1 > nbits) break;
                int flag = Bit(pos); pos++;
                if (flag == 1)
                {
                    if (pos + 4 > nbits) break;
                    int sizeBits = 0;
                    for (int i = 0; i < 4; i++) { sizeBits = (sizeBits << 1) | Bit(pos); pos++; }
                    if (pos + 2 * sizeBits > nbits) break;
                    int offset = 0;
                    for (int i = 0; i < sizeBits; i++) { offset |= Bit(pos) << i; pos++; }
                    int size = 0;
                    for (int i = 0; i < sizeBits; i++) { size |= Bit(pos) << i; pos++; }
                    int take = Math.Min(offset, size);
                    int start = o.Count - offset;
                    if (take <= 0 || start < 0) return Array.Empty<byte>();
                    for (int k = 0; k < take; k++) o.Add(o[start + k]);
                }
                else
                {
                    if (pos + 2 > nbits) break;
                    int n = 0;
                    for (int i = 0; i < 2; i++) { n |= Bit(pos) << i; pos++; }
                    for (int k = 0; k < n; k++)
                    {
                        if (pos + 8 > nbits) break;
                        int sh = pos & 7, bi = pos >> 3;
                        int b;
                        if (sh == 0) b = data[8 + bi];
                        else b = 8 + bi + 1 < data.Length ? ((data[8 + bi] << sh) | (data[8 + bi + 1] >> (8 - sh))) & 0xFF : (data[8 + bi] << sh) & 0xFF;
                        pos += 8;
                        o.Add((byte)b);
                    }
                }
            }
            if (o.Count > expected) o.RemoveRange(expected, o.Count - expected);
            return o.ToArray();
        }

        /// <summary>Looks for a file inside the Guitar Pro 6 BCFS file system.</summary>
        public static byte[] BcfsFile(byte[] fsIn, string wanted)
        {
            if (fsIn.Length < 8 || System.Text.Encoding.ASCII.GetString(fsIn, 0, 4) != "BCFS") return Array.Empty<byte>();
            var fs = new byte[fsIn.Length - 4];
            Array.Copy(fsIn, 4, fs, 0, fs.Length);
            const int sector = 0x1000;
            int off = sector;
            while (off + sector <= fs.Length)
            {
                if (I32(fs, off) == 2)
                {
                    var sb = new System.Text.StringBuilder();
                    for (int i = off + 4; i < off + 4 + 127; i++)
                    {
                        if (fs[i] == 0) break;
                        sb.Append((char)fs[i]);
                    }
                    if (sb.ToString() == wanted)
                    {
                        int size = I32(fs, off + 0x8C);
                        var content = new List<byte>();
                        int p = off + 0x94;
                        while (p + 4 <= off + sector)
                        {
                            int blk = I32(fs, p);
                            if (blk == 0) break;
                            int s0 = blk * sector, s1 = Math.Min((blk + 1) * sector, fs.Length);
                            if (s0 < fs.Length) for (int k = s0; k < s1; k++) content.Add(fs[k]);
                            p += 4;
                        }
                        if (content.Count > size) content.RemoveRange(size, content.Count - size);
                        return content.ToArray();
                    }
                }
                off += sector;
            }
            return Array.Empty<byte>();
        }

        /// <summary>Returns the XML (score.gpif) of the file, or an error.</summary>
        public static (byte[] xml, string error) GpifBytes(string path)
        {
            byte[] data;
            using (var f = Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Read))
            {
                if (f == null) return (null, I18n.F("Could not open the file (%s)", Godot.FileAccess.GetOpenError().ToString()));
                if ((long)f.GetLength() > MaxFile) return (null, I18n.T("The file is too large."));
                data = f.GetBuffer((long)f.GetLength());
            }
            if (data.Length < 8) return (null, I18n.T("This does not look like a valid Guitar Pro 6, 7 or 8 file."));
            if (data[0] == 0x50 && data[1] == 0x4B)
            {
                try
                {
                    using var z = new ZipArchive(new MemoryStream(data), ZipArchiveMode.Read);
                    var e = z.Entries.LastOrDefault(x => x.FullName.ToLowerInvariant().EndsWith("score.gpif"));
                    if (e == null) return (null, I18n.T("The score was not found inside the .gp file."));
                    using var s = e.Open();
                    using var ms = new MemoryStream();
                    s.CopyTo(ms);
                    return (ms.ToArray(), null);
                }
                catch { return (null, I18n.T("The .gp file is damaged (not a valid ZIP).")); }
            }
            string magic = System.Text.Encoding.ASCII.GetString(data, 0, 4);
            if (magic == "BCFZ" || magic == "BCFS")
            {
                var fs = magic == "BCFZ" ? BcfzDecompress(data) : data;
                if (fs.Length == 0) return (null, I18n.T("Damaged .gpx file (could not decompress)."));
                var xml = BcfsFile(fs, "score.gpif");
                if (xml.Length == 0) return (null, I18n.T("The score was not found inside the .gpx file."));
                return (xml, null);
            }
            return (null, I18n.T("This does not look like a valid Guitar Pro 6, 7 or 8 file."));
        }

        // ------------------------------------------------------------ XML helpers
        static XElement Find(XElement n, string tag) => n?.Elements(tag).FirstOrDefault();
        static IEnumerable<XElement> FindAll(XElement n, string tag) => n == null ? Enumerable.Empty<XElement>() : n.Elements(tag);
        static IEnumerable<XElement> Iter(XElement n, string tag) => n == null ? Enumerable.Empty<XElement>() : n.Descendants(tag);
        static string Text(XElement n, string tag, string def = "")
        {
            var c = Find(n, tag);
            if (c == null) return def;
            var t = c.Value.Trim();
            return t == "" ? def : t;
        }
        static string Attr(XElement n, string a, string def = "") => n?.Attribute(a)?.Value ?? def;
        static Dictionary<string, XElement> ById(XElement root, string parentTag, string childTag)
        {
            var o = new Dictionary<string, XElement>();
            foreach (var c in FindAll(Find(root, parentTag), childTag)) o[Attr(c, "id")] = c;
            return o;
        }
        static string[] Tokens(string s) => s.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        static int ToInt(string s, int d = 0) => int.TryParse(s, out var v) ? v : d;
        static double ToD(string s, double d = 0) => double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : d;

        // ------------------------------------------------------------ song
        public static (SSong song, string error) Parse(string path)
        {
            var (xml, err) = GpifBytes(path);
            if (err != null) return (null, err);
            XElement root;
            try
            {
                using var ms = new MemoryStream(xml);
                root = XDocument.Load(ms).Root;
            }
            catch { return (null, I18n.T("The file's score is damaged (invalid XML).")); }
            if (root == null) return (null, I18n.T("The file's score is damaged (invalid XML)."));
            return Build(root, path);
        }

        static (SSong, string) Build(XElement root, string path)
        {
            var bars = ById(root, "Bars", "Bar");
            var voices = ById(root, "Voices", "Voice");
            var beatsEl = ById(root, "Beats", "Beat");
            var notesEl = ById(root, "Notes", "Note");
            var rhythms = ById(root, "Rhythms", "Rhythm");
            var measures = new List<SMeasure>();
            var mbars = new List<string[]>();
            int start = TPQ, i = 0;
            foreach (var mb in FindAll(Find(root, "MasterBars"), "MasterBar"))
            {
                int num = 4, den = 4;
                var parts = Text(mb, "Time", "4/4").Split('/');
                if (parts.Length == 2 && int.TryParse(parts[0], out var a) && int.TryParse(parts[1], out var b)) { num = a; den = b; }
                int length = num * 3840 / Math.Max(den, 1);
                var sec = Find(mb, "Section");
                string marker = "";
                if (sec != null)
                {
                    marker = Text(sec, "Text");
                    if (marker == "") marker = Text(sec, "Letter");
                }
                measures.Add(new SMeasure(i + 1, start, length, num, den, marker));
                mbars.Add(Tokens(Text(mb, "Bars")));
                start += length;
                i++;
            }
            if (measures.Count == 0) return (null, I18n.T("The file has no bars."));
            var tempos = new List<(int, double)>();
            foreach (var au in Iter(root, "Automation"))
            {
                if (Text(au, "Type") != "Tempo") continue;
                var vt = Tokens(Text(au, "Value"));
                if (vt.Length == 0 || !double.TryParse(vt[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var bpm)) continue;
                int bar = Math.Clamp((int)ToD(Text(au, "Bar", "0")), 0, measures.Count - 1);
                double pos = Math.Clamp(ToD(Text(au, "Position", "0")), 0.0, 1.0);
                int tick = 0;
                if (bar > 0 || pos > 0.0) tick = measures[bar].Start + (int)(pos * measures[bar].Length);
                tempos.Add((tick, bpm));
            }
            if (tempos.Count == 0) tempos.Add((0, 120.0));
            tempos = tempos.OrderBy(t => t.Item1).ThenBy(t => t.Item2).ToList();
            tempos[0] = (0, tempos[0].Item2);
            var mt = Find(root, "MasterTrack");
            var order = Tokens(Text(mt, "Tracks"));
            var tdict = new Dictionary<string, XElement>();
            var tids = new List<string>();
            foreach (var t in FindAll(Find(root, "Tracks"), "Track")) { tdict[Attr(t, "id")] = t; tids.Add(Attr(t, "id")); }
            var ord2 = order.Where(o => tdict.ContainsKey(o)).ToList();
            if (ord2.Count == 0) ord2 = tids;
            var song = new SSong { Path = path };
            var score = Find(root, "Score");
            song.Title = Text(score, "Title");
            song.Artist = Text(score, "Artist");
            if (song.Title == "") song.Title = Path.GetFileNameWithoutExtension(path);
            song.Tempos = tempos;
            for (int posT = 0; posT < ord2.Count; posT++)
            {
                var tr = tdict[ord2[posT]];
                bool perc = Iter(tr, "InstrumentSet").Any(iset => Text(iset, "Type").ToLowerInvariant() == "drumkit");
                if (perc) continue;
                var pitches = new List<int>();
                int capo = 0;
                var cnames = new Dictionary<string, string>();
                foreach (var pr in Iter(tr, "Property"))
                {
                    string pn = Attr(pr, "name");
                    if (pn == "Tuning" && pitches.Count == 0)
                    {
                        foreach (var t in Tokens(Text(pr, "Pitches"))) if (int.TryParse(t, out var pv)) pitches.Add(pv);
                    }
                    else if (pn == "CapoFret") capo = ToInt(Text(pr, "Fret", "0"));
                    else if (pn == "DiagramCollection")
                        foreach (var it in Iter(pr, "Item"))
                            if (it.Attribute("id") != null && Attr(it, "name") != "") cnames[Attr(it, "id")] = Attr(it, "name");
                }
                if (pitches.Count == 0) continue;
                int nstr = pitches.Count;
                var orig = new List<int>();
                for (int k = nstr - 1; k >= 0; k--) orig.Add(pitches[k] + capo);
                var rawBeats = new List<RawBeat>();
                for (int mi = 0; mi < measures.Count; mi++)
                {
                    var ms = measures[mi];
                    if (posT >= mbars[mi].Length || !bars.ContainsKey(mbars[mi][posT])) continue;
                    var bar = bars[mbars[mi][posT]];
                    var vids = Tokens(Text(bar, "Voices")).Where(v => v != "-1").ToList();
                    if (vids.Count == 0 || !voices.ContainsKey(vids[0])) continue;
                    int tick = ms.Start;
                    foreach (var bid in Tokens(Text(voices[vids[0]], "Beats")))
                    {
                        if (!beatsEl.TryGetValue(bid, out var bt)) continue;
                        if (Find(bt, "GraceNotes") != null) continue;
                        var rhN = Find(bt, "Rhythm");
                        XElement rh = null;
                        if (rhN != null) rhythms.TryGetValue(Attr(rhN, "ref"), out rh);
                        int dur = 960;
                        if (rh != null)
                        {
                            dur = NoteTicks.TryGetValue(Text(rh, "NoteValue", "Quarter").ToLowerInvariant(), out var nt0) ? nt0 : 960;
                            var dots = Find(rh, "AugmentationDot");
                            if (dots != null) dur = (int)(dur * (2.0 - Math.Pow(0.5, ToInt(Attr(dots, "count", "1")))));
                            var tup = Find(rh, "PrimaryTuplet");
                            if (tup != null && ToInt(Attr(tup, "num", "1")) > 0)
                                dur = (int)(dur * (double)ToInt(Attr(tup, "den", "1")) / ToInt(Attr(tup, "num", "1")));
                        }
                        var raw = new List<RawNote>();
                        foreach (var nid in Tokens(Text(bt, "Notes")))
                        {
                            if (!notesEl.TryGetValue(nid, out var nt)) continue;
                            var props = new Dictionary<string, XElement>();
                            foreach (var pr in Iter(nt, "Property")) props[Attr(pr, "name")] = pr;
                            if (!props.ContainsKey("String") || !props.ContainsKey("Fret")) continue;
                            if (!int.TryParse(Text(props["String"], "String"), out var sidx) || !int.TryParse(Text(props["Fret"], "Fret"), out var fr)) continue;
                            int st = nstr - sidx;
                            var tie = Find(nt, "Tie");
                            string kind = NoteKind.Normal;
                            if (tie != null && Attr(tie, "destination") == "true") kind = NoteKind.Tie;
                            else if (props.ContainsKey("Muted")) kind = NoteKind.Dead;
                            double bend = 0;
                            if (props.ContainsKey("Bended"))
                                foreach (var point in new[] { "BendOriginValue", "BendMiddleValue", "BendDestinationValue" })
                                    if (props.TryGetValue(point, out var bp) && double.TryParse(Text(bp, "Float"), System.Globalization.CultureInfo.InvariantCulture, out var v))
                                        bend = Math.Max(bend, Math.Min(v / 50.0, 6.0));
                            if (st >= 1 && st <= nstr) raw.Add(new RawNote(st, fr, kind) { Bend = bend });
                        }
                        string sdir = "";
                        foreach (var pr in Iter(bt, "Property"))
                        {
                            string pn2 = Attr(pr, "name");
                            if (pn2 == "Brush" || pn2 == "PickStroke")
                            {
                                var d = Text(pr, "Direction").ToLowerInvariant();
                                if (d == "up" || d == "down") sdir = d;
                            }
                        }
                        if (raw.Count > 0)
                            rawBeats.Add(new RawBeat { Tick = tick, Dur = dur, Notes = raw, Text = Text(bt, "FreeText"), Measure = ms.Number, Stroke = sdir,
                                Chord = cnames.TryGetValue(Text(bt, "Chord"), out var cn) ? cn : "" });
                        tick += dur;
                    }
                }
                var td = TrackBuilder.BuildTrack(Text(tr, "Name", I18n.T("Track")), orig, measures, rawBeats, capo);
                if (td != null) song.Tracks.Add(td);
            }
            if (song.Tracks.Count == 0) return (null, I18n.T("The file has no guitar tracks with notes."));
            return (song, "");
        }
    }
}
