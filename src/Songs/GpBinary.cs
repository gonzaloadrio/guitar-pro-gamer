using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace GuitarProGamer
{
    /// <summary>Guitar Pro 3, 4 and 5 reader (.gp3 .gp4 .gp5). Port of the pyguitarpro reader: only the data the app
    /// needs is interpreted (notes, durations, tempos, tunings, sections, chords and strumming); the rest is skipped.</summary>
    public class GpBinary
    {
        const int TPQ = SongModel.TPQ;

        sealed class R
        {
            public byte[] D; public int P; public string Err = "";
            public R(byte[] d) { D = d; }
            const string Eof = "unexpected end of file";
            public void Skip(int n) { P += n; if (P > D.Length) Err = I18n.T(Eof); }
            public int U8(int def = -1)
            {
                if (P >= D.Length)
                {
                    if (def >= 0) return def;
                    Err = I18n.T(Eof); return 0;
                }
                return D[P++];
            }
            public int I8() { int v = U8(); return v > 127 ? v - 256 : v; }
            public bool Bool() => U8() != 0;
            public int I16()
            {
                if (P + 2 > D.Length) { Err = I18n.T(Eof); P = D.Length; return 0; }
                int v = D[P] | (D[P + 1] << 8); P += 2;
                return v > 32767 ? v - 65536 : v;
            }
            public int I32()
            {
                if (P + 4 > D.Length) { Err = I18n.T(Eof); P = D.Length; return 0; }
                int v = D[P] | (D[P + 1] << 8) | (D[P + 2] << 16) | (D[P + 3] << 24); P += 4;
                return v;
            }
            public byte[] Raw(int n)
            {
                if (n < 0 || P + n > D.Length) { Err = I18n.T(Eof); P = D.Length; return Array.Empty<byte>(); }
                var o = new byte[n]; Array.Copy(D, P, o, 0, n); P += n; return o;
            }
            public static string Latin1(byte[] b, int len = -1)
            {
                var sb = new StringBuilder();
                int n = len < 0 ? b.Length : Math.Min(len, b.Length);
                for (int i = 0; i < n; i++) sb.Append((char)b[i]);
                return sb.ToString();
            }
            public string ByteSizeString(int count)
            {
                int size = U8(); var b = Raw(count);
                return Latin1(b, size);
            }
            public string IntSizeString()
            {
                int count = I32(); if (count <= 0) return "";
                return Latin1(Raw(count));
            }
            public string IntByteSizeString()
            {
                int count = I32(); if (count <= 0) return "";
                return ByteSizeString(count - 1);
            }
        }

        sealed class TrackDef
        {
            public bool Perc; public string Name = ""; public List<int> Strings = new(); public int Offset; public int ChannelIndex = -1;
            public List<List<RawBeat>> Measures = new();
        }

        sealed class Header { public int Number, Num = 4, Den = 4, Start, Length; public string Marker = ""; public BarRepeat Repeat; }

        R r;
        int[] ver = { 3, 0, 0 };
        int major = 3;
        bool v510;
        readonly List<TrackDef> trackDefs = new();
        readonly List<Header> headers = new();
        List<(int tick, double bpm)> tempoChanges = new();
        readonly Dictionary<string, int> lastFret = new();

        public static (SSong song, string error) Parse(string path)
        {
            byte[] data;
            using (var f = Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Read))
            {
                if (f == null) return (null, I18n.F("Could not open the file (%s)", Godot.FileAccess.GetOpenError().ToString()));
                data = f.GetBuffer((long)f.GetLength());
            }
            return ParseBytes(data, path);
        }

        public static (SSong song, string error) ParseBytes(byte[] data, string path) => new GpBinary().ParseBytesImpl(data, path);

        (SSong, string) ParseBytesImpl(byte[] data, string path)
        {
            r = new R(data);
            string version = r.ByteSizeString(30);
            switch (version)
            {
                case "FICHIER GUITAR PRO v3.00": ver = new[] { 3, 0, 0 }; break;
                case "FICHIER GUITAR PRO v4.00": ver = new[] { 4, 0, 0 }; break;
                case "FICHIER GUITAR PRO v4.06":
                case "FICHIER GUITAR PRO L4.06": ver = new[] { 4, 0, 6 }; break;
                case "FICHIER GUITAR PRO v5.00": ver = new[] { 5, 0, 0 }; break;
                case "FICHIER GUITAR PRO v5.10": ver = new[] { 5, 1, 0 }; break;
                default: return (null, I18n.F("Unsupported Guitar Pro version: “%s”", version));
            }
            major = ver[0];
            v510 = major == 5 && ver[1] >= 1;
            var song = new SSong { Path = path };
            if (major == 5)
            {
                ReadInfo(song, true);
                ReadLyrics();
                if (v510) { r.I32(); r.I32(); r.Skip(11); }
                ReadPageSetup();
                r.IntByteSizeString();
                int tempo = r.I32();
                if (v510) r.Bool();
                r.I8(); r.I32();
                ReadChannels();
                r.Skip(19 * 2);
                r.I32();
                int mcount = r.I32(), tcount = r.I32();
                return Finish(song, tempo, mcount, tcount);
            }
            else
            {
                ReadInfo(song, false);
                r.Bool();
                if (major == 4) ReadLyrics();
                int tempo = r.I32();
                r.I32();
                if (major == 4) r.I8();
                ReadChannels();
                int mcount = r.I32(), tcount = r.I32();
                return Finish(song, tempo, mcount, tcount);
            }
        }

        (SSong, string) Finish(SSong song, int tempo, int mcount, int tcount)
        {
            if (r.Err != "" || mcount <= 0 || mcount > 5000 || tcount <= 0 || tcount > 64)
                return (null, I18n.F("Damaged file or not a valid Guitar Pro file (%s).", r.Err != "" ? r.Err : I18n.T("wrong header")));
            tempoChanges.Add((0, tempo));
            ReadMeasureHeaders(mcount);
            ReadTracks(tcount);
            ReadMeasures();
            if (r.Err != "") return (null, I18n.F("Error reading the file: %s (position %d).", r.Err, r.P));
            var measures = headers.Select(h => new SMeasure(h.Number, h.Start, h.Length, h.Num, h.Den, h.Marker)).ToList();
            var played = trackDefs.Where(t => !t.Perc).ToList();
            var all = played.Select(t => t.Measures.SelectMany(m => m).ToList()).ToList();
            foreach (var beats in all) TrackBuilder.LinkPairs(beats);
            List<List<RawBeat>> unrolled;
            (measures, unrolled, tempoChanges) = Repeats.Unroll(measures, all, tempoChanges, headers.Select(h => h.Repeat).ToList());
            for (int ti = 0; ti < played.Count; ti++)
            {
                var td = played[ti];
                var orig = td.Strings.Select(t => t + td.Offset).ToList();
                var track = TrackBuilder.BuildTrack(td.Name, orig, measures, unrolled[ti], td.Offset);
                if (track != null) song.Tracks.Add(track);
            }
            var uniq = new Dictionary<string, (int, double)>();
            foreach (var t in tempoChanges) uniq[$"{t.tick}:{t.bpm}"] = t;
            song.Tempos = uniq.Values.OrderBy(t => t.Item1).ThenBy(t => t.Item2).Select(t => (t.Item1, t.Item2)).ToList();
            if (song.Title == "") song.Title = System.IO.Path.GetFileNameWithoutExtension(song.Path);
            if (song.Tracks.Count == 0) return (null, I18n.T("The file has no guitar tracks with notes."));
            return (song, "");
        }

        void ReadInfo(SSong song, bool gp5)
        {
            song.Title = r.IntByteSizeString();
            r.IntByteSizeString();
            song.Artist = r.IntByteSizeString();
            r.IntByteSizeString(); r.IntByteSizeString();
            if (gp5) r.IntByteSizeString();
            r.IntByteSizeString(); r.IntByteSizeString(); r.IntByteSizeString();
            int n = r.I32();
            for (int i = 0; i < Math.Clamp(n, 0, 1000); i++) r.IntByteSizeString();
        }

        void ReadLyrics() { r.I32(); for (int i = 0; i < 5; i++) { r.I32(); r.IntSizeString(); } }

        void ReadPageSetup()
        {
            r.I32(); r.I32();
            for (int i = 0; i < 4; i++) r.I32();
            r.I32(); r.I16();
            for (int i = 0; i < 10; i++) r.IntByteSizeString();
        }

        void ReadChannels()
        {
            for (int i = 0; i < 64; i++)
            {
                r.I32();
                for (int k = 0; k < 6; k++) r.I8();
                r.Skip(2);
            }
        }

        void ReadMeasureHeaders(int count)
        {
            Header prev = null;
            int start = TPQ;
            for (int number = 1; number <= count; number++)
            {
                if (major == 5 && number > 1) r.Skip(1);
                int flags = r.U8();
                var h = new Header { Number = number };
                h.Num = (flags & 1) != 0 ? r.I8() : (prev?.Num ?? 4);
                h.Den = (flags & 2) != 0 ? r.I8() : (prev?.Den ?? 4);
                h.Repeat.Open = (flags & 4) != 0;
                if ((flags & 8) != 0) h.Repeat.Close = Math.Max(0, r.I8() - (major == 5 ? 1 : 0));
                if (major == 5)
                {
                    if ((flags & 32) != 0) { h.Marker = r.IntByteSizeString(); r.Skip(4); }
                    if ((flags & 64) != 0) { r.I8(); r.I8(); }
                    if ((flags & 16) != 0) h.Repeat.Endings = r.U8();
                    if ((flags & 3) != 0) r.Skip(4);
                    if ((flags & 16) == 0) r.Skip(1);
                    r.U8();
                }
                else
                {
                    if ((flags & 16) != 0)
                    {
                        // an ending number: every pass up to it not already taken by an earlier ending
                        int number_ = r.U8(), taken = 0;
                        for (int k = headers.Count - 1; k >= 0; k--)
                        {
                            taken |= headers[k].Repeat.Endings;
                            if (headers[k].Repeat.Open) break;
                        }
                        h.Repeat.Endings = ((1 << Math.Clamp(number_, 0, 8)) - 1) & ~taken;
                    }
                    if ((flags & 32) != 0) { h.Marker = r.IntByteSizeString(); r.Skip(4); }
                    if ((flags & 64) != 0) { r.I8(); r.I8(); }
                }
                int dn = (int)((double)(TPQ * 4) / Math.Max(h.Den, 1));
                h.Length = h.Num * dn;
                h.Start = start;
                start += h.Length;
                headers.Add(h);
                prev = h;
                if (r.Err != "") return;
            }
        }

        bool Ver(int a, int b, int c) => ver[0] == a && ver[1] == b && ver[2] == c;

        void ReadTracks(int count)
        {
            for (int i = 0; i < count; i++)
            {
                if (major == 5 && (i == 0 || Ver(5, 0, 0))) r.Skip(1);
                int flags = r.U8();
                var td = new TrackDef { Perc = (flags & 1) != 0 };
                td.Name = r.ByteSizeString(40);
                int scount = r.I32();
                for (int k = 0; k < 7; k++)
                {
                    int t = r.I32();
                    if (scount > k) td.Strings.Add(t);
                }
                r.I32();
                int ci = r.I32() - 1;
                r.I32();
                td.ChannelIndex = ci;
                if (ci == 9) td.Perc = true;
                r.I32();
                td.Offset = r.I32();
                r.Skip(4);
                if (major == 5)
                {
                    r.I16();
                    r.U8(); r.U8(); r.U8();
                    r.I32(); r.I32(); r.I32();
                    r.Skip(12);
                    r.I32(); r.I32(); r.I32();
                    if (Ver(5, 0, 0)) { r.I16(); r.Skip(1); } else r.I32();
                    if (v510) { r.Skip(4); r.IntByteSizeString(); r.IntByteSizeString(); }
                }
                trackDefs.Add(td);
                if (r.Err != "") return;
            }
            if (major == 5) r.Skip(Ver(5, 0, 0) ? 2 : 1);
        }

        void ReadMeasures()
        {
            for (int mi = 0; mi < headers.Count; mi++)
            {
                var h = headers[mi];
                for (int ti = 0; ti < trackDefs.Count; ti++)
                {
                    var td = trackDefs[ti];
                    int nvoices = major == 5 ? 2 : 1;
                    var voice1 = new List<RawBeat>();
                    var voice2 = new List<RawBeat>();
                    for (int vi = 0; vi < nvoices; vi++)
                    {
                        int start = h.Start;
                        int nb = r.I32();
                        if (nb < 0 || nb > 10000) { r.Err = I18n.T("invalid number of beats"); return; }
                        for (int b = 0; b < nb; b++)
                        {
                            var (beat, time) = ReadBeat(td, ti, vi, start, h.Number);
                            if (beat != null) (vi == 0 ? voice1 : voice2).Add(beat);
                            start += time;
                            if (r.Err != "") return;
                        }
                    }
                    td.Measures.Add(TrackBuilder.MergeVoices(voice1, voice2));
                    if (major == 5) r.U8(0);
                }
            }
        }

        static int DurationTime(int value, bool dotted, int enters, int times)
        {
            int t = (int)((double)(TPQ * 4) / value);
            if (dotted) t += t / 2;
            return t * times / enters;
        }

        (RawBeat, int) ReadBeat(TrackDef td, int ti, int vi, int start, int measureNo)
        {
            int flags = r.U8();
            int status = 1;
            if ((flags & 64) != 0) status = r.U8();
            int value = 1 << Math.Clamp(r.I8() + 2, 0, 12);
            bool dotted = (flags & 1) != 0;
            int enters = 1, times = 1;
            if ((flags & 32) != 0)
            {
                switch (r.I32())
                {
                    case 3: enters = 3; times = 2; break;
                    case 5: enters = 5; times = 4; break;
                    case 6: enters = 6; times = 4; break;
                    case 7: enters = 7; times = 4; break;
                    case 9: enters = 9; times = 8; break;
                    case 10: enters = 10; times = 8; break;
                    case 11: enters = 11; times = 8; break;
                    case 12: enters = 12; times = 8; break;
                    case 13: enters = 13; times = 8; break;
                }
            }
            string chordName = "", text = "", stroke = "";
            if ((flags & 2) != 0) chordName = ReadChord(td.Strings.Count);
            if ((flags & 4) != 0) text = r.IntByteSizeString();
            Tech beatTech = Tech.None;
            if ((flags & 8) != 0) stroke = ReadBeatEffects(out beatTech);
            if ((flags & 16) != 0)
            {
                int tempo = ReadMixTableChange();
                if (tempo > 0) tempoChanges.Add((start, tempo));
            }
            int dur = DurationTime(value, dotted, enters, times);
            int stringFlags = r.U8();
            var notes = new List<(RawNote note, int ntype)>();
            for (int sn = 1; sn <= td.Strings.Count; sn++)
            {
                if ((stringFlags & (1 << (7 - sn))) != 0)
                {
                    var n = ReadNote(ti, vi, sn);
                    if (n.HasValue) notes.Add(n.Value);
                }
            }
            if (major == 5)
            {
                int flags2 = r.I16();
                if ((flags2 & 2048) != 0) r.U8();
            }
            int time = status != 0 ? dur : 0;
            RawBeat beat = null;
            if (status == 1 && notes.Count > 0)
            {
                var real = notes.Where(n => n.ntype != 0).Select(n => n.note).ToList();
                foreach (var n in real) n.Tech |= beatTech;
                if (real.Count > 0)
                {
                    if (chordName != "") text = chordName;
                    beat = new RawBeat { Tick = start, Dur = dur, Notes = real, Text = text, Measure = measureNo, Stroke = stroke, Chord = chordName };
                }
            }
            return (beat, time);
        }

        string ReadChord(int stringCount)
        {
            string name = "";
            bool newFormat = r.Bool();
            if (!newFormat)
            {
                name = r.IntByteSizeString();
                int first = r.I32();
                if (first != 0) for (int i = 0; i < 6; i++) r.I32();
            }
            else if (major == 3)
            {
                r.Bool(); r.Skip(3);
                r.I32(); r.I32(); r.I32(); r.I32(); r.I32();
                r.Bool();
                name = r.ByteSizeString(22);
                r.I32(); r.I32(); r.I32(); r.I32();
                for (int i = 0; i < 6; i++) r.I32();
                r.I32();
                for (int i = 0; i < 6; i++) r.I32();
                r.Skip(7 + 1);
            }
            else
            {
                r.Bool(); r.Skip(3);
                r.U8(); r.U8(); r.U8();
                r.I32(); r.I32();
                r.Bool();
                name = r.ByteSizeString(22);
                r.U8(); r.U8(); r.U8();
                r.I32();
                for (int i = 0; i < 7; i++) r.I32();
                r.U8();
                r.Skip(15);
                r.Skip(7 + 1);
                r.Skip(7);
                r.Bool();
            }
            return name;
        }

        static Tech SlapTech(int kind) => kind switch { 1 => Tech.Tap, 2 => Tech.Slap, 3 => Tech.Pop, _ => Tech.None };

        string ReadBeatEffects(out Tech tech)
        {
            string stroke = "";
            tech = Tech.None;
            if (major == 3)
            {
                int f1 = r.U8();
                if ((f1 & 3) != 0) tech |= Tech.Vibrato;
                if ((f1 & 4) != 0) tech |= Tech.Harmonic;
                if ((f1 & 8) != 0) tech |= Tech.PinchHarmonic;
                if ((f1 & 32) != 0) { tech |= SlapTech(r.U8()); r.I32(); }
                if ((f1 & 64) != 0) stroke = ReadStroke();
            }
            else
            {
                int f1 = r.I8(), f2 = r.I8();
                if ((f1 & 3) != 0) tech |= Tech.Vibrato;
                if ((f1 & 32) != 0) tech |= SlapTech(r.I8());
                if ((f2 & 4) != 0) ReadBend();
                if ((f1 & 64) != 0) stroke = ReadStroke();
                if ((f2 & 2) != 0) r.I8();
            }
            return stroke;
        }

        string ReadStroke()
        {
            int down = r.I8(), up = r.I8();
            string dir = up > 0 ? "up" : down > 0 ? "down" : "";
            if (major == 5 && dir != "") dir = dir == "up" ? "down" : "up";   // in GP5 the directions are inverted
            return dir;
        }

        /// <summary>Highest point of the bend in semitones (the file counts 50 per semitone).</summary>
        double ReadBend() => ReadBend(out _);

        double ReadBend(out Tech shape)
        {
            r.I8(); r.I32();
            int pc = r.I32(), top = 0;
            var points = new List<(double time, double step)>();
            for (int i = 0; i < Math.Clamp(pc, 0, 200); i++) { int at = r.I32(), value = r.I32(); r.Bool(); top = Math.Max(top, value); points.Add((at, value / 50.0)); }
            shape = Bends.Shape(0, top / 50.0, points);
            return Math.Min(top / 50.0, 6.0);
        }

        int ReadMixTableChange()
        {
            int tempo, volume, balance, chorus, reverb, phaser, tremolo;
            if (major == 5)
            {
                r.I8(); r.I32(); r.I32(); r.I32();
                if (Ver(5, 0, 0)) { r.I16(); r.Skip(1); r.Skip(1); } else r.I32();
                volume = r.I8(); balance = r.I8(); chorus = r.I8(); reverb = r.I8(); phaser = r.I8(); tremolo = r.I8();
                r.IntByteSizeString();
                tempo = r.I32();
            }
            else
            {
                r.I8();
                volume = r.I8(); balance = r.I8(); chorus = r.I8(); reverb = r.I8(); phaser = r.I8(); tremolo = r.I8();
                tempo = r.I32();
            }
            foreach (var v in new[] { volume, balance, chorus, reverb, phaser, tremolo }) if (v >= 0) r.I8();
            if (tempo >= 0)
            {
                r.I8();
                if (major == 5 && v510) r.Bool();
            }
            if (major >= 4) r.I8();
            if (major == 5)
            {
                r.I8();
                if (v510) { r.IntByteSizeString(); r.IntByteSizeString(); }
            }
            return Math.Max(tempo, 0);
        }

        (RawNote note, int ntype)? ReadNote(int ti, int vi, int stringNo)
        {
            int flags = r.U8();
            int ntype = 1;
            if ((flags & 32) != 0) ntype = r.U8();
            if (major < 5 && (flags & 1) != 0) { r.I8(); r.I8(); }
            if ((flags & 16) != 0) r.I8();
            int fret = 0;
            string key = $"{ti}:{vi}:{stringNo}";
            if ((flags & 32) != 0)
            {
                int rawFret = r.I8();
                int value = rawFret;
                if (ntype == 2) value = lastFret.TryGetValue(key, out var lf) ? lf : -1;
                fret = major == 5 ? (value >= 0 && value < 100 ? value : 0) : Math.Clamp(value, 0, 99);
                lastFret[key] = fret;
            }
            int finger = -1;
            if ((flags & 128) != 0) { finger = r.I8(); r.I8(); }
            if (major == 5)
            {
                if ((flags & 1) != 0) r.Skip(8);
                r.U8();
            }
            string kind = ntype == 2 ? NoteKind.Tie : ntype == 3 ? NoteKind.Dead : NoteKind.Normal;
            var note = new RawNote(stringNo, fret, kind) { Finger = finger };
            if ((flags & 64) != 0 || major == 5 && (flags & 2) != 0) note.Tech |= Tech.Accent;
            if ((flags & 8) != 0) ReadNoteEffects(note);
            return (note, ntype);
        }

        void Grace(RawNote note, int fret) { note.Tech |= Tech.Grace; note.GraceFret = Math.Max(fret, 0); }

        void ReadNoteEffects(RawNote note)
        {
            Tech shape = Tech.None;
            if (major == 3)
            {
                int f = r.U8();
                if ((f & 1) != 0) { note.Bend = ReadBend(out shape); note.Tech |= shape; }
                if ((f & 2) != 0) note.Hammer = true;
                if ((f & 4) != 0) note.SlideNext = 1;
                if ((f & 16) != 0) { Grace(note, r.I8()); r.U8(); r.U8(); r.I8(); }
                return;
            }
            int f1 = r.I8(), f2 = r.I8();
            if ((f1 & 1) != 0) { note.Bend = ReadBend(out shape); note.Tech |= shape; }
            if ((f1 & 2) != 0) note.Hammer = true;
            if ((f1 & 16) != 0)
            {
                Grace(note, r.I8());
                if (major == 5) r.Skip(4);
                else { r.U8(); r.U8(); r.I8(); }
            }
            if ((f2 & 2) != 0) note.Tech |= Tech.PalmMute;
            if ((f2 & 4) != 0) { r.I8(); note.Tech |= Tech.Tremolo; }
            if ((f2 & 8) != 0)
            {
                if (major == 5)
                {
                    int s = r.U8();
                    if ((s & 3) != 0) note.SlideNext = (s & 2) != 0 ? 2 : 1;
                    else if ((s & 12) != 0) { note.Tech |= Tech.SlideOut; note.SlideTo = (s & 4) != 0 ? Math.Max(0, note.Fret - 4) : note.Fret + 4; }
                }
                else
                {
                    int s = r.I8();
                    if (s is 1 or 2) note.SlideNext = s;
                    else if (s is 3 or 4) { note.Tech |= Tech.SlideOut; note.SlideTo = s == 3 ? Math.Max(0, note.Fret - 4) : note.Fret + 4; }
                }
            }
            if ((f2 & 16) != 0)
            {
                int ht = r.I8();
                note.Tech |= ht == 1 ? Tech.Harmonic : Tech.PinchHarmonic;
                if (major == 5)
                {
                    if (ht == 2) { r.U8(); r.I8(); r.U8(); }
                    else if (ht == 3) r.U8();
                }
            }
            if ((f2 & 32) != 0) { r.I8(); r.I8(); }
            if ((f2 & 64) != 0) note.Tech |= Tech.Vibrato;
        }
    }
}
