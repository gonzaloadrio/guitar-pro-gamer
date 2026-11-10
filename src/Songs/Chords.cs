using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Godot;

namespace GuitarProGamer
{
    /// <summary>Notes, common open chords (with fingers), chord names and tuning utilities.</summary>
    public static class Chords
    {
        public static readonly int[] GuitarStd = { 64, 59, 55, 50, 45, 40 };   // strings 1..6 in standard tuning
        static readonly string[] NoteNamesEs = { "Do", "Do#", "Re", "Re#", "Mi", "Fa", "Fa#", "Sol", "Sol#", "La", "La#", "Si" };
        public static readonly string[] RootsEn = { "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B" };

        static int[] N(int s, int f, int fi) => new[] { s, f, fi };

        /// <summary>(string, fret, finger). Unlisted strings are not played. Fingers: 1 index … 4 pinky.</summary>
        public static readonly Dictionary<string, int[][]> Shapes = new()
        {
            ["Em"] = new[] { N(6, 0, 0), N(5, 2, 2), N(4, 2, 3), N(3, 0, 0), N(2, 0, 0), N(1, 0, 0) },
            ["Am"] = new[] { N(5, 0, 0), N(4, 2, 2), N(3, 2, 3), N(2, 1, 1), N(1, 0, 0) },
            ["C"] = new[] { N(5, 3, 3), N(4, 2, 2), N(3, 0, 0), N(2, 1, 1), N(1, 0, 0) },
            ["G"] = new[] { N(6, 3, 2), N(5, 2, 1), N(4, 0, 0), N(3, 0, 0), N(2, 0, 0), N(1, 3, 3) },
            ["D"] = new[] { N(4, 0, 0), N(3, 2, 1), N(2, 3, 3), N(1, 2, 2) },
            ["A"] = new[] { N(5, 0, 0), N(4, 2, 1), N(3, 2, 2), N(2, 2, 3), N(1, 0, 0) },
            ["E"] = new[] { N(6, 0, 0), N(5, 2, 2), N(4, 2, 3), N(3, 1, 1), N(2, 0, 0), N(1, 0, 0) },
            ["Dm"] = new[] { N(4, 0, 0), N(3, 2, 2), N(2, 3, 3), N(1, 1, 1) },
            ["E7"] = new[] { N(6, 0, 0), N(5, 2, 2), N(4, 0, 0), N(3, 1, 1), N(2, 0, 0), N(1, 0, 0) },
            ["A7"] = new[] { N(5, 0, 0), N(4, 2, 1), N(3, 0, 0), N(2, 2, 2), N(1, 0, 0) },
            ["D7"] = new[] { N(4, 0, 0), N(3, 2, 2), N(2, 1, 1), N(1, 2, 3) },
            ["G7"] = new[] { N(6, 3, 3), N(5, 2, 2), N(4, 0, 0), N(3, 0, 0), N(2, 0, 0), N(1, 1, 1) },
            ["C7"] = new[] { N(5, 3, 3), N(4, 2, 2), N(3, 3, 4), N(2, 1, 1), N(1, 0, 0) },
            ["B7"] = new[] { N(5, 2, 2), N(4, 1, 1), N(3, 2, 3), N(2, 0, 0), N(1, 2, 4) },
            ["Em7"] = new[] { N(6, 0, 0), N(5, 2, 2), N(4, 0, 0), N(3, 0, 0), N(2, 0, 0), N(1, 0, 0) },
            ["Am7"] = new[] { N(5, 0, 0), N(4, 2, 2), N(3, 0, 0), N(2, 1, 1), N(1, 0, 0) },
            ["Cmaj7"] = new[] { N(5, 3, 3), N(4, 2, 2), N(3, 0, 0), N(2, 0, 0), N(1, 0, 0) },
            ["Dmaj7"] = new[] { N(4, 0, 0), N(3, 2, 1), N(2, 2, 2), N(1, 2, 3) },
            ["Fmaj7"] = new[] { N(4, 3, 3), N(3, 2, 2), N(2, 1, 1), N(1, 0, 0) },
            ["Bm7"] = new[] { N(5, 2, 1), N(4, 0, 0), N(3, 2, 2), N(2, 0, 0), N(1, 2, 3) },
            ["Asus2"] = new[] { N(5, 0, 0), N(4, 2, 1), N(3, 2, 2), N(2, 0, 0), N(1, 0, 0) },
            ["Asus4"] = new[] { N(5, 0, 0), N(4, 2, 1), N(3, 2, 2), N(2, 3, 3), N(1, 0, 0) },
            ["Dsus2"] = new[] { N(4, 0, 0), N(3, 2, 1), N(2, 3, 3), N(1, 0, 0) },
            ["Dsus4"] = new[] { N(4, 0, 0), N(3, 2, 1), N(2, 3, 2), N(1, 3, 3) },
        };

        /// <summary>Barre chords → a similar, easier open shape.</summary>
        public static readonly Dictionary<string, string> EasyAlt = new() { ["F"] = "Fmaj7", ["Bm"] = "Bm7", ["B"] = "B7" };

        static readonly (int[] iv, string suf)[] Templates =
        {
            (new[] { 0, 4, 7 }, ""), (new[] { 0, 3, 7 }, "m"), (new[] { 0, 7 }, "5"), (new[] { 0, 4, 7, 10 }, "7"), (new[] { 0, 4, 7, 11 }, "maj7"),
            (new[] { 0, 3, 7, 10 }, "m7"), (new[] { 0, 5, 7 }, "sus4"), (new[] { 0, 2, 7 }, "sus2"), (new[] { 0, 3, 6 }, "dim"), (new[] { 0, 4, 8 }, "aug"),
            (new[] { 0, 4, 7, 9 }, "6"), (new[] { 0, 3, 7, 9 }, "m6"), (new[] { 0, 2, 4, 7 }, "add9"), (new[] { 0, 3, 6, 10 }, "m7b5"),
        };

        static readonly Dictionary<string, string> Quality = new()
        {
            [""] = "major", ["m"] = "minor", ["5"] = "fifth (power chord)", ["7"] = "seventh", ["maj7"] = "major with major seventh",
            ["m7"] = "minor with seventh", ["sus4"] = "suspended 4", ["sus2"] = "suspended 2", ["dim"] = "diminished",
            ["aug"] = "augmented", ["6"] = "with sixth", ["m6"] = "minor with sixth", ["add9"] = "with added ninth", ["m7b5"] = "half-diminished",
        };

        /// <summary>Colors of each string (6 = the thickest … 1 = the thinnest). Two palettes: "a" (Rocksmith-like) and "b".</summary>
        public static readonly Dictionary<string, Dictionary<int, Color>> StringColors = new()
        {
            ["a"] = new() { [6] = new Color("#ff3b3b"), [5] = new Color("#ffd23a"), [4] = new Color("#3b9bff"), [3] = new Color("#ff8f2e"), [2] = new Color("#46e06a"), [1] = new Color("#c35bff") },
            ["b"] = new() { [6] = new Color("#46e06a"), [5] = new Color("#ff3b3b"), [4] = new Color("#ffd23a"), [3] = new Color("#3b9bff"), [2] = new Color("#ff8f2e"), [1] = new Color("#c35bff") },
        };

        public static int Mod(int a, int b) => ((a % b) + b) % b;

        /// <summary>Note name for a pitch class: letters in English, solfège in Spanish.</summary>
        public static string NoteName(int pc) => (I18n.Lang == "es" ? NoteNamesEs : RootsEn)[Mod(pc, 12)];
        public static string MidiName(int m) => $"{NoteName(Mod(m, 12))}{(int)Math.Floor(m / 12.0) - 1}";
        public static double MidiFreq(double m) => 440.0 * Math.Pow(2.0, (m - 69.0) / 12.0);
        public static string TuningNames(IEnumerable<int> midis) => string.Join(" ", midis.Select(m => NoteName(Mod(m, 12))));

        /// <summary>Known tunings (6th to 1st string) with their English names.</summary>
        public static readonly (string name, int[] midis)[] KnownTunings =
        {
            ("Standard", new[] { 40, 45, 50, 55, 59, 64 }),
            ("Half step down (E♭)", new[] { 39, 44, 49, 54, 58, 63 }),
            ("Whole step down (D)", new[] { 38, 43, 48, 53, 57, 62 }),
            ("Drop D", new[] { 38, 45, 50, 55, 59, 64 }),
            ("Drop C♯", new[] { 37, 44, 49, 54, 58, 63 }),
            ("Drop C", new[] { 36, 43, 48, 53, 57, 62 }),
            ("DADGAD", new[] { 38, 45, 50, 55, 57, 62 }),
            ("Open G", new[] { 38, 43, 50, 55, 59, 62 }),
            ("Open D", new[] { 38, 45, 50, 54, 57, 62 }),
            ("Open E", new[] { 40, 47, 52, 56, 59, 64 }),
        };

        /// <summary>Short name for lists: "Drop D", or the notes if the tuning has no known name.</summary>
        public static string TuningShort(IEnumerable<int> midis)
        {
            var l = midis.ToList();
            if (l.Count == 0) return "—";
            foreach (var t in KnownTunings) if (t.midis.SequenceEqual(l)) return I18n.T(t.name);
            return TuningNames(l);
        }

        /// <summary>"Drop D (D A D G B E)"; just the notes if the tuning has no known name.</summary>
        public static string TuningLabel(IEnumerable<int> midis)
        {
            var l = midis.ToList();
            foreach (var t in KnownTunings) if (t.midis.SequenceEqual(l)) return $"{I18n.T(t.name)} ({TuningNames(l)})";
            return TuningNames(l);
        }

        /// <summary>Chord name (American notation: Em, A7, C/E…) from the notes; "" if not recognized.</summary>
        public static string IdentifyChord(List<int> midis)
        {
            var pcs = new List<int>();
            int bass = 999;
            foreach (var m in midis)
            {
                int pc = Mod(m, 12);
                if (!pcs.Contains(pc)) pcs.Add(pc);
                bass = Math.Min(bass, m);
            }
            if (pcs.Count < 2) return "";
            pcs.Sort();
            int bassPc = Mod(bass, 12);
            int bestRoot = -1, bestLen = 0;
            string bestSuf = "";
            bool bestRb = false;
            foreach (int root in pcs)
            {
                var iv = pcs.Select(p => Mod(p - root, 12)).OrderBy(x => x).ToArray();
                foreach (var (tiv, suf) in Templates)
                {
                    if (!iv.SequenceEqual(tiv)) continue;
                    bool rb = root == bassPc;
                    bool better;
                    if (bestRoot < 0) better = true;
                    else if (rb != bestRb) better = rb;
                    else better = -tiv.Length > -bestLen;
                    if (better) { bestRoot = root; bestSuf = suf; bestRb = rb; bestLen = tiv.Length; }
                }
            }
            if (bestRoot < 0) return "";
            string name = RootsEn[bestRoot] + bestSuf;
            if (bestRoot != bassPc) name += "/" + RootsEn[bassPc];
            return name;
        }

        static int PcOf(string note)
        {
            int b = note[0] switch { 'C' => 0, 'D' => 2, 'E' => 4, 'F' => 5, 'G' => 7, 'A' => 9, _ => 11 };
            string acc = note.Substring(1);
            return b + (acc == "#" ? 1 : acc == "b" ? -1 : 0);
        }

        static readonly Regex ChordRe = new(@"^([A-G])([#b]?)([^/]*)(?:/([A-G][#b]?))?$");

        /// <summary>“Em” → “E minor” (for those not used to American notation). "" if not understood.</summary>
        public static string ChordLongName(string name)
        {
            var m = ChordRe.Match(name);
            if (!m.Success) return "";
            int pc = PcOf(m.Groups[1].Value + m.Groups[2].Value);
            string root = NoteName(Mod(pc, 12));
            string suf = m.Groups[3].Value;
            string o = Quality.TryGetValue(suf, out var q) ? $"{root} {I18n.T(q)}" : root + suf;
            string bass = m.Groups[4].Value;
            if (bass != "") o += I18n.F(" with %s in the bass", NoteName(Mod(PcOf(bass), 12)));
            return o;
        }
    }
}
