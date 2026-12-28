using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace GuitarProGamer
{
    /// <summary>Reader for the compiled arrangements (songs/bin/*/*.sng inside the .psarc). Produces the same RsData as
    /// the XML parser. Layout and keys as documented by the Rocksmith Custom Song Toolkit. Title, artist and the
    /// bass flag are not in this file: they come from the package manifest.</summary>
    public static class RsSng
    {
        static readonly byte[] KeyPc =
        {
            0xCB, 0x64, 0x8D, 0xF3, 0xD1, 0x2A, 0x16, 0xBF, 0x71, 0x70, 0x14, 0x14, 0xE6, 0x96, 0x19, 0xEC,
            0x17, 0x1C, 0xCA, 0x5D, 0x2A, 0x14, 0x2E, 0x3E, 0x59, 0xDE, 0x7A, 0xDD, 0xA1, 0x8A, 0x3A, 0x30
        };
        static readonly byte[] KeyMac =
        {
            0x98, 0x21, 0x33, 0x0E, 0x34, 0xB9, 0x1F, 0x70, 0xD0, 0xA4, 0x8C, 0xBD, 0x62, 0x59, 0x93, 0x12,
            0x69, 0x70, 0xCE, 0xA0, 0x91, 0x92, 0xC0, 0xE6, 0xCD, 0xA6, 0x76, 0xCC, 0x98, 0x38, 0x28, 0x9D
        };

        const uint FretHandMute = 0x08, Mute = 0x020000, Parent = 0x08000000;
        static readonly (uint mask, Tech tech)[] Masks =
        {
            (0x10, Tech.Tremolo), (0x20, Tech.Harmonic), (0x40, Tech.PalmMute), (0x80, Tech.Slap), (0x100, Tech.Pop),
            (0x200, Tech.HammerOn), (0x400, Tech.PullOff), (0x4000, Tech.Tap), (0x8000, Tech.PinchHarmonic),
            (0x10000, Tech.Vibrato), (0x40000, Tech.Ignore), (0x04000000, Tech.Accent),
        };

        static (Tech tech, int slideTo) Techniques(uint mask, int slide, int unpitched)
        {
            Tech t = Tech.None;
            foreach (var (bit, tech) in Masks) if ((mask & bit) != 0) t |= tech;
            if (slide >= 0) return (t | Tech.Slide, slide);
            return unpitched >= 0 ? (t | Tech.SlideOut, unpitched) : (t, -1);
        }
        const int MaxPlain = 64 << 20;

        public static (RsData data, string error) Parse(byte[] bytes, bool mac)
        {
            try { return (ParsePlain(Unpack(bytes, mac ? KeyMac : KeyPc)), null); }
            catch (Exception) { return (null, I18n.T("Unreadable SNG")); }
        }

        /// <summary>Header (magic 0x4A, flags, IV), then AES-256 counter mode over a length + zlib stream.</summary>
        static byte[] Unpack(byte[] bytes, byte[] key)
        {
            if (bytes.Length < 40 || BitConverter.ToUInt32(bytes, 0) != 0x4A) throw new InvalidDataException();
            var plain = Ctr(bytes.AsSpan(24), bytes.AsSpan(8, 16), key);
            int length = BitConverter.ToInt32(plain, 0);
            if (length <= 0 || length > MaxPlain) throw new InvalidDataException();
            var result = new byte[length];
            using var zs = new ZLibStream(new MemoryStream(plain, 4, plain.Length - 4), CompressionMode.Decompress);
            zs.ReadExactly(result);
            return result;
        }

        /// <summary>The counter is big-endian. Encryption and decryption are the same operation.</summary>
        internal static byte[] Ctr(ReadOnlySpan<byte> data, ReadOnlySpan<byte> iv, byte[] key = null)
        {
            using var aes = Aes.Create();
            aes.Key = key ?? KeyPc;
            var counter = iv.ToArray();
            var stream = new byte[16];
            var output = new byte[data.Length];
            for (int i = 0; i < data.Length; i += 16)
            {
                aes.EncryptEcb(counter, stream, PaddingMode.None);
                for (int j = 0; j < Math.Min(16, data.Length - i); j++) output[i + j] = (byte)(data[i + j] ^ stream[j]);
                for (int j = 15; j >= 0 && ++counter[j] == 0; j--) { }
            }
            return output;
        }

        // ------------------------------------------------------------ sections
        static int Count(BinaryReader r, int size)
        {
            int n = r.ReadInt32();
            if (n < 0 || (long)n * size > r.BaseStream.Length - r.BaseStream.Position) throw new InvalidDataException();
            return n;
        }
        static void Skip(BinaryReader r, long bytes)
        {
            if (bytes < 0 || bytes > r.BaseStream.Length - r.BaseStream.Position) throw new InvalidDataException();
            r.BaseStream.Position += bytes;
        }
        static void SkipArray(BinaryReader r, int size) => Skip(r, (long)Count(r, size) * size);
        static string Text(BinaryReader r, int size)
        {
            var b = r.ReadBytes(size);
            int end = Array.IndexOf(b, (byte)0);
            return Encoding.UTF8.GetString(b, 0, end < 0 ? b.Length : end);
        }

        internal static RsData ParsePlain(byte[] bytes)
        {
            var d = new RsData();
            using var r = new BinaryReader(new MemoryStream(bytes));

            for (int i = 0, n = Count(r, 16); i < n; i++)   // beats
            {
                float time = r.ReadSingle();
                int measure = r.ReadInt16(), beat = r.ReadInt16();
                Skip(r, 8);
                d.Ebeats.Add((time, beat == 0 ? measure : -1));
            }
            for (int i = 0, n = Count(r, 44); i < n; i++)   // phrases
            {
                Skip(r, 4);
                int maxDiff = r.ReadInt32();
                Skip(r, 4);
                d.Phrases.Add((Text(r, 32), maxDiff));
            }
            for (int i = 0, n = Count(r, 72); i < n; i++)   // chord templates
            {
                Skip(r, 4);
                var t = new RsTemplate();
                for (int s = 0; s < 6; s++) { byte f = r.ReadByte(); t.Frets[s] = f == 255 ? -1 : f; }
                for (int s = 0; s < 6; s++) { byte f = r.ReadByte(); t.Fingers[s] = f == 255 ? -1 : f; }
                Skip(r, 24);
                t.Name = Text(r, 32);
                d.Templates.Add(t);
            }
            var chordMasks = new uint[Count(r, 2376)][];    // per-string techniques of chords
            var chordBends = new float[chordMasks.Length][];
            var chordShapes = new Tech[chordMasks.Length][];
            var chordSlides = new (int slide, int unpitched)[chordMasks.Length][];
            for (int i = 0; i < chordMasks.Length; i++)
            {
                chordMasks[i] = new uint[6];
                for (int s = 0; s < 6; s++) chordMasks[i][s] = r.ReadUInt32();
                chordBends[i] = new float[6];
                chordShapes[i] = new Tech[6];
                chordSlides[i] = new (int, int)[6];
                for (int s = 0; s < 6; s++)    // 32 bend points (time, step, flags) and how many are used
                {
                    var points = new (double time, double step)[32];
                    for (int k = 0; k < 32; k++) { points[k].time = r.ReadSingle(); points[k].step = r.ReadSingle(); Skip(r, 4); }
                    var used = points.Take(Math.Clamp(r.ReadInt32(), 0, 32)).ToList();
                    foreach (var p in used) chordBends[i][s] = Math.Max(chordBends[i][s], (float)p.step);
                    // times are those of the first strum, so only the release can be told apart here
                    chordShapes[i][s] = Bends.Shape(double.NegativeInfinity, chordBends[i][s], used);
                }
                var slides = r.ReadBytes(12);
                for (int s = 0; s < 6; s++) chordSlides[i][s] = ((sbyte)slides[s], (sbyte)slides[6 + s]);
                Skip(r, 12);    // vibrato
            }
            // Vocal files carry lyric glyph tables after the lyrics; instrument files have neither.
            int vocals = Count(r, 60);
            if (vocals != 0) throw new InvalidDataException("not an instrument arrangement");
            for (int i = 0, n = Count(r, 24); i < n; i++)   // phrase iterations
            {
                var it = new RsPhraseIter { Phrase = r.ReadInt32(), Time = r.ReadSingle() };
                Skip(r, 4);
                int easy = r.ReadInt32(), medium = r.ReadInt32(), hard = r.ReadInt32();
                if (easy > 0 || medium > 0 || hard > 0) it.Hero = new() { easy, medium, hard };
                d.PhraseIters.Add(it);
            }
            SkipArray(r, 16);    // phrase extra info
            for (int i = 0, n = Count(r, 8); i < n; i++)    // linked difficulties
            {
                Skip(r, 4);
                SkipArray(r, 4);
            }
            SkipArray(r, 260);   // actions
            SkipArray(r, 260);   // events
            SkipArray(r, 8);     // tones
            SkipArray(r, 8);     // dna
            for (int i = 0, n = Count(r, 88); i < n; i++)   // sections
            {
                string name = Text(r, 32).TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9');
                int number = r.ReadInt32();
                float start = r.ReadSingle();
                Skip(r, 48);
                d.Sections.Add((name, number, start));
            }
            for (int i = 0, n = Count(r, 4); i < n; i++) ReadLevel(r, d, chordMasks, chordBends, chordShapes, chordSlides);

            Skip(r, 32 + 8);     // score data, first beat length, start time
            byte capo = r.ReadByte();
            d.Capo = capo == 255 ? 0 : capo;
            Skip(r, 32);         // conversion date
            d.Part = r.ReadInt16();
            d.SongLength = r.ReadSingle();
            for (int i = 0, n = Count(r, 2); i < n; i++)
            {
                short offset = r.ReadInt16();
                if (i < d.Tuning.Length) d.Tuning[i] = offset;
            }
            return d;
        }

        static void ReadLevel(BinaryReader r, RsData d, uint[][] chordMasks, float[][] chordBends, Tech[][] chordShapes, (int slide, int unpitched)[][] chordSlides)
        {
            int difficulty = r.ReadInt32();
            var level = d.Levels[difficulty] = new RsLevel();
            SkipArray(r, 28);    // anchors
            SkipArray(r, 12);    // anchor extensions
            SkipArray(r, 20);    // hand shapes
            SkipArray(r, 20);    // arpeggios
            for (int i = 0, n = Count(r, 67); i < n; i++)
            {
                uint mask = r.ReadUInt32();
                Skip(r, 8);
                float time = r.ReadSingle();
                int str = r.ReadByte(), fret = r.ReadByte();
                Skip(r, 2);
                int chordId = r.ReadInt32(), chordNotesId = r.ReadInt32();
                Skip(r, 8 + 4 + 6);
                int slideTo = r.ReadSByte(), slideOut = r.ReadSByte();
                Skip(r, 5);          // left hand, tap, pick direction, slap, pluck
                int vibrato = r.ReadInt16();
                float sustain = r.ReadSingle();
                float bend = r.ReadSingle();    // highest point of the bend
                var points = new (double time, double step)[Count(r, 12)];    // bend values
                for (int k = 0; k < points.Length; k++) { points[k].time = r.ReadSingle(); points[k].step = r.ReadSingle(); Skip(r, 4); }

                if (chordId == -1)
                {
                    var (tech, to) = Techniques(mask, slideTo, slideOut);
                    if (vibrato > 0) tech |= Tech.Vibrato;
                    tech |= Bends.Shape(time, bend, points.ToList());
                    level.Notes.Add(new RsNote { Time = time, String = str, Fret = fret, Sustain = sustain, Bend = bend, Mute = (mask & Mute) != 0, Tech = tech, SlideTo = to, LinkNext = (mask & Parent) != 0 });
                    continue;
                }
                if (chordId < 0 || chordId >= d.Templates.Count) continue;
                var template = d.Templates[chordId];
                var techniques = chordNotesId >= 0 && chordNotesId < chordMasks.Length ? chordMasks[chordNotesId] : null;
                var chord = new RsChord { Time = time, Id = chordId };
                for (int s = 0; s < 6; s++)
                {
                    if (template.Frets[s] < 0) continue;
                    bool dead = (mask & (Mute | FretHandMute)) != 0 || techniques != null && (techniques[s] & (Mute | FretHandMute)) != 0;
                    bool own = techniques != null;
                    var (tech, to) = Techniques(mask | (own ? techniques[s] : 0), own ? chordSlides[chordNotesId][s].slide : -1, own ? chordSlides[chordNotesId][s].unpitched : -1);
                    if (own) tech |= chordShapes[chordNotesId][s];
                    chord.Notes.Add(new RsChordNote { String = s, Fret = template.Frets[s], LeftHand = template.Fingers[s], Sustain = sustain, Bend = own ? chordBends[chordNotesId][s] : 0, Mute = dead,
                        Tech = tech, SlideTo = to, LinkNext = ((mask | (own ? techniques[s] : 0)) & Parent) != 0 });
                }
                level.Chords.Add(chord);
            }
            SkipArray(r, 4);     // average notes per phrase
            SkipArray(r, 4);     // notes per iteration
            SkipArray(r, 4);
        }
    }
}
