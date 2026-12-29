using System;
using System.Collections.Generic;
using System.Linq;

namespace GuitarProGamer
{
    public class RawNote
    {
        public int String, Fret;
        public string Kind = NoteKind.Normal;
        public double Bend;
        public Tech Tech;
        public int SlideTo = -1, GraceFret = -1;
        public int Finger = -1;      // fingering written in the file; -1 = let the app suggest one
        // Guitar Pro writes these on the first note of the pair; LinkPairs moves them to where they are played.
        public bool Hammer;
        public int SlideNext;        // 1 = slide and pick again, 2 = legato slide
        public RawNote(int s, int f, string k = NoteKind.Normal) { String = s; Fret = f; Kind = k; }
        public SNote ToNote(int st, int fret, int midi) => new(st, fret, midi, Kind)
        {
            Bend = Bend, Tech = Tech, SlideTo = SlideTo, GraceFret = GraceFret,
            Shift = Tech.HasFlag(Tech.Harmonic) ? Technique.HarmonicShift(fret) : 0,
        };
    }

    /// <summary>Neutral beat data coming from any reader.</summary>
    public class RawBeat
    {
        public int Tick, Dur, Measure;
        public List<RawNote> Notes = new();
        public string Text = "", Stroke = "", Chord = "";
    }

    /// <summary>Builds a track from neutral data and adapts it to a 6-string guitar:
    /// chord names, pick direction, suggested fingers, hand movements and easy version.</summary>
    public static class TrackBuilder
    {
        const int TPQ = SongModel.TPQ;
        static Dictionary<string, Dictionary<string, int>> _shapeIndex;

        static string Key(IEnumerable<(int s, int f)> pairs) =>
            string.Join(",", pairs.OrderBy(p => p.s).ThenBy(p => p.f).Select(p => $"{p.s}:{p.f}"));

        static Dictionary<string, Dictionary<string, int>> Shapes()
        {
            if (_shapeIndex != null) return _shapeIndex;
            _shapeIndex = new();
            foreach (var (nm, shape) in Chords.Shapes)
            {
                var pairs = new List<(int, int)>();
                var fing = new Dictionary<string, int>();
                foreach (var s in shape)
                {
                    pairs.Add((s[0], s[1]));
                    if (s[1] > 0) fing[$"{s[0]}:{s[1]}"] = s[2];
                }
                _shapeIndex[Key(pairs)] = fing;
            }
            return _shapeIndex;
        }

        /// <summary>Applies hammer-ons, pull-offs and slides to the next note on the same string.</summary>
        public static void LinkPairs(List<RawBeat> beats)
        {
            var last = new Dictionary<int, RawNote>();
            foreach (var beat in beats.OrderBy(b => b.Tick))
                foreach (var n in beat.Notes)
                {
                    if (n.Kind == NoteKind.Tie)
                    {
                        // a tied note passes the mark on to the note that follows it
                        if (last.TryGetValue(n.String, out var held)) { n.Hammer |= held.Hammer; n.SlideNext = Math.Max(n.SlideNext, held.SlideNext); }
                    }
                    else if (n.Kind == NoteKind.Normal && last.TryGetValue(n.String, out var from) && from.Fret != n.Fret)
                    {
                        if (from.Hammer) n.Tech |= n.Fret > from.Fret ? Tech.HammerOn : Tech.PullOff;
                        if (from.SlideNext > 0) { from.Tech |= Tech.Slide; from.SlideTo = n.Fret; }
                        if (from.SlideNext == 2) n.Tech |= Tech.Linked;
                    }
                    last[n.String] = n;
                }
        }

        /// <summary>Folds another voice into the main one: notes that start together become one event.</summary>
        public static List<RawBeat> MergeVoices(List<RawBeat> main, List<RawBeat> other)
        {
            if (other.Count == 0) return main;
            var byTick = new SortedDictionary<int, RawBeat>();
            foreach (var b in main.Concat(other))
            {
                if (!byTick.TryGetValue(b.Tick, out var into)) { byTick[b.Tick] = b; continue; }
                foreach (var n in b.Notes)
                    if (!into.Notes.Exists(x => x.String == n.String)) into.Notes.Add(n);
                into.Dur = Math.Max(into.Dur, b.Dur);
            }
            return byTick.Values.ToList();
        }

        /// <summary>Most comfortable (string, fret, midi) to play that note: the lowest possible fret. If it does not fit, it changes octave.</summary>
        public static (int st, int fr, int midi)? FitToGuitar(int midi, List<int> tuning, List<int> exclude = null)
        {
            int low = tuning.Min();
            for (int i = 0; i < 5; i++)
            {
                int bestSt = -1, bestFr = 0;
                for (int st = tuning.Count; st >= 1; st--)
                {
                    if (exclude != null && exclude.Contains(st)) continue;
                    int fr = midi - tuning[st - 1];
                    if (fr >= 0 && fr <= 15 && (bestSt < 0 || fr < bestFr)) { bestSt = st; bestFr = fr; }
                }
                if (bestSt >= 0) return (bestSt, bestFr, midi);
                midi += midi < low ? 12 : -12;
            }
            return null;
        }

        /// <summary>For each note or chord: (Δfret, Δstring) relative to the previous one. Δfret > 0 = towards the guitar body.</summary>
        public static List<(int, double)> ComputeMoves(List<SEvent> events)
        {
            var moves = new List<(int, double)>();
            int hand = -1;
            double prevS = -1;
            bool hasPrev = false;
            foreach (var ev in events)
            {
                var pl = ev.Playable();
                if (pl.Count == 0) { moves.Add((0, 0.0)); continue; }
                int pos = -1;
                double ssum = 0;
                foreach (var n in pl)
                {
                    ssum += n.String;
                    if (n.Fret > 0 && (pos < 0 || n.Fret < pos)) pos = n.Fret;
                }
                double s = ssum / pl.Count;
                int df = 0;
                if (pos > 0 && hand >= 0) df = pos - hand;
                double ds = 0;
                if (hasPrev && Math.Abs(s - prevS) >= 0.5) ds = s - prevS;
                moves.Add((df, ds));
                if (pos > 0) hand = pos;
                prevS = s;
                hasPrev = true;
            }
            return moves;
        }

        static int BisectRight(List<int> arr, int x)
        {
            int lo = 0, hi = arr.Count;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                if (x < arr[mid]) hi = mid; else lo = mid + 1;
            }
            return lo;
        }

        /// <summary>Pick direction suggested by the rhythm (alternate picking): down on the beat, up on the “and”.</summary>
        public static List<string> SuggestStrokes(List<SEvent> events, List<SMeasure> measures)
        {
            var starts = measures.Select(m => m.Start).ToList();
            var o = new List<string>();
            int n = events.Count;
            for (int i = 0; i < n; i++)
            {
                var ev = events[i];
                int mi = Math.Max(BisectRight(starts, ev.Tick) - 1, 0);
                int p = (ev.Tick - starts[mi]) % TPQ;
                int prevGap = i > 0 ? ev.Tick - events[i - 1].Tick : 1000000000;
                int nextGap = i + 1 < n ? events[i + 1].Tick - ev.Tick : 1000000000;
                int gap = Math.Min(prevGap, nextGap);
                int unit = gap <= 260 ? 240 : (gap <= 500 ? 480 : 0);
                if (unit > 0) o.Add(p % unit == 0 && (p / unit) % 2 == 0 ? "down" : "up");
                else o.Add(p == 0 ? "down" : "up");
            }
            return o;
        }

        static void ChordFingers(List<SNote> fretted)
        {
            var fs = fretted.OrderBy(n => n.Fret).ThenByDescending(n => n.String).ToList();
            int low = fs[0].Fret;
            var lows = fs.Where(n => n.Fret == low).ToList();
            int smax = lows.Max(n => n.String), smin = lows.Min(n => n.String);
            bool barre = lows.Count >= 3 || (lows.Count >= 2 && smax - smin >= 3);
            int f = 0;
            foreach (var n in fs)
            {
                if (n.Fret == low && barre) { n.Finger = 1; f = 1; continue; }
                f = Math.Min(4, Math.Max(f + 1, 1 + (n.Fret - low)));
                n.Finger = f;
            }
        }

        /// <summary>Suggested fingers: known chord shape if there is one; otherwise barre / “one finger per fret” depending on the position.</summary>
        public static void AssignFingers(List<SEvent> events)
        {
            var idx = Shapes();
            for (int i = 0; i < events.Count; i++)
            {
                var ev = events[i];
                foreach (var n in ev.Notes) n.Finger = 0;
                var fretted = new List<SNote>();
                var pairs = new List<(int, int)>();
                foreach (var n in ev.Playable())
                {
                    pairs.Add((n.String, n.Fret));
                    if (n.Fret > 0) fretted.Add(n);
                }
                if (fretted.Count == 0) continue;
                var k = Key(pairs);
                if (idx.TryGetValue(k, out var map))
                    foreach (var n in fretted) n.Finger = map[$"{n.String}:{n.Fret}"];
                else if (fretted.Count >= 2) ChordFingers(fretted);
                else
                {
                    int nearest = 999;
                    for (int j = Math.Max(0, i - 2); j < Math.Min(events.Count, i + 5); j++)
                        foreach (var m in events[j].Playable())
                            if (m.Fret > 0) nearest = Math.Min(nearest, m.Fret);
                    fretted[0].Finger = Math.Max(1, Math.Min(4, fretted[0].Fret - nearest + 1));
                }
            }
        }

        /// <summary>Builds a track. orig: tuning (midi) with index 0 = string 1.</summary>
        public static STrack BuildTrack(string name, List<int> orig, List<SMeasure> measures, List<RawBeat> beats, int capo = 0)
        {
            var used = new HashSet<int>();
            foreach (var b in beats) foreach (var n in b.Notes) used.Add(n.String);
            string mode = "";
            if (orig.Count <= 5 && orig.Min() < 40) mode = "bass";
            else if (orig.Count >= 7) mode = used.Any(k => k >= 7) ? "seven" : "trim";
            List<int> tuning = mode == "bass" ? Chords.GuitarStd.ToList()
                : (mode == "seven" || mode == "trim") ? orig.Take(6).ToList() : orig.ToList();
            string note = mode switch
            {
                "bass" => "bass adapted to guitar (strings 3-6, one octave higher)",
                "seven" => "this track uses a 7th string (low B): its notes are played one octave higher",
                "trim" => "the file's 7th guitar string is not used in this track, so it was hidden",
                _ => ""
            };
            string suffix = mode == "bass" ? " (bass → guitar)" : mode == "seven" ? " (7th string → octave up)" : "";
            if (mode == "bass" && orig.Count == 5) note += "; the low string of the 5-string bass is raised two octaves";
            var td = new STrack
            {
                Name = (name != "" ? name : "Track").Trim() + suffix,
                Tuning = tuning, AdaptNote = note, Measures = measures.ToList(), Capo = mode == "bass" ? 0 : capo
            };
            int order = 0;
            var fileFingers = new List<(SNote note, int finger)>();
            var tagged = new List<(int tick, int order, SEvent ev)>();
            foreach (var b in beats)
            {
                var notes = new List<SNote>();
                var extras = new List<(RawNote raw, int add)>();
                var fingering = new List<(SNote note, int finger)>();
                void Place(RawNote r, int st, int fret, int midi)
                {
                    var n = r.ToNote(st, fret, midi);
                    notes.Add(n);
                    if (r.Finger >= 0 && fret > 0) fingering.Add((n, r.Finger));
                }
                foreach (var r in b.Notes)
                {
                    int st = r.String, fret = r.Fret;
                    if (mode == "bass")
                    {
                        if (st <= 4) Place(r, st + 2, fret, orig[st - 1] + fret + 12);
                        else extras.Add((r, 24));
                    }
                    else if (mode == "seven" && st > 6) extras.Add((r, 12));
                    else if (mode == "seven" || mode == "trim" || st <= tuning.Count)
                        Place(r, st, fret, orig[st - 1] + fret);
                }
                foreach (var x in extras)
                {
                    var taken = notes.Select(nn => nn.String).ToList();
                    var fit = FitToGuitar(orig[x.raw.String - 1] + x.raw.Fret + x.add, tuning, taken);
                    if (fit == null) continue;
                    var moved = x.raw.ToNote(fit.Value.st, fit.Value.fr, fit.Value.midi);
                    moved.SlideTo = -1; moved.Tech &= ~(Tech.Slide | Tech.SlideOut);    // another position: the target fret no longer applies
                    notes.Add(moved);
                }
                if (notes.Count == 0) continue;
                var ev = new SEvent { Tick = b.Tick, Dur = b.Dur, Notes = notes, Text = b.Text ?? "", Measure = b.Measure, Chord = b.Chord ?? "", Stroke = b.Stroke ?? "" };
                ev.StrokeAuto = ev.Stroke == "";
                tagged.Add((ev.Tick, order++, ev));
                fileFingers.AddRange(fingering);
            }
            if (tagged.Count == 0) return null;
            foreach (var t in tagged.OrderBy(t => t.tick).ThenBy(t => t.order)) td.Events.Add(t.ev);
            td.Moves = ComputeMoves(td.Events);
            var auto = SuggestStrokes(td.Events, td.Measures);
            for (int i = 0; i < td.Events.Count; i++)
            {
                var ev = td.Events[i];
                if (ev.Stroke == "") { ev.Stroke = auto[i]; ev.StrokeAuto = true; }
                if (ev.Chord == "")
                {
                    var mids = ev.Playable().Select(n => n.Midi).ToList();
                    if (mids.Count >= 2) ev.Chord = Chords.IdentifyChord(mids);
                }
            }
            AssignFingers(td.Events);
            foreach (var (n, finger) in fileFingers) n.Finger = Math.Min(finger, 4);
            return td;
        }

        /// <summary>Remaps a 6-string track's frets/strings to the player's guitar tuning (6th..1st string)
        /// keeping concert pitch where possible. Notes and chords that cannot fit on the available strings
        /// move by octaves to stay in key with the original audio.</summary>
        public static STrack AdaptToTuning(STrack td, IReadOnlyList<int> guitarTuning6to1)
        {
            if (td == null || td.Tuning.Count != 6 || guitarTuning6to1 == null || guitarTuning6to1.Count != 6) return td;
            var myTuning = new List<int>(6);
            for (int i = 0; i < 6; i++) myTuning.Add(guitarTuning6to1[5 - i] + td.Capo);
            if (myTuning.SequenceEqual(td.Tuning)) return td;

            int myMin = myTuning.Min(), myMax = myTuning.Max();
            var o = new STrack { Name = td.Name, Tuning = myTuning, Measures = td.Measures, Capo = td.Capo, AdaptNote = td.AdaptNote };
            int handFret = -1;
            var previous = new Dictionary<int, (SNote source, SNote mapped)>();

            foreach (var ev in td.Events)
            {
                var e2 = ev.Copy();
                int used = 0;
                var movable = new List<SNote>();
                // Ties already occupy the previous string, regardless of the order in the file.
                foreach (var n in e2.Notes)
                {
                    if (n.Kind != NoteKind.Tie) continue;
                    if (previous.TryGetValue(n.String, out var prev) && (used & (1 << prev.mapped.String)) == 0)
                    {
                        var held = prev.mapped;
                        n.String = held.String; n.Fret = held.Fret; n.Midi = held.Midi; n.Shift = held.Shift;
                        n.Tech = (n.Tech & ~Tech.Harmonic) | (held.Tech & Tech.Harmonic);
                    }
                    else RemapSingle(n, myTuning, myMin, myMax, handFret, used);
                    used |= 1 << n.String;
                }

                foreach (var n in e2.Notes)
                {
                    if (!n.Playable || n.String < 1 || n.String > 6) continue;
                    if (n.Tech.HasFlag(Tech.Harmonic))
                    {
                        // A natural harmonic is tied to a node on a particular open pitch.
                        // Retain that node when possible, otherwise fret the sounding pitch.
                        if (td.Tuning[n.String - 1] == myTuning[n.String - 1] && (used & (1 << n.String)) == 0)
                        {
                            used |= 1 << n.String;
                            continue;
                        }
                        n.Midi = n.Target;
                        n.Shift = 0;
                        n.Tech &= ~Tech.Harmonic;
                    }
                    movable.Add(n);
                }

                if (movable.Count >= 2)
                    RemapChord(movable, myTuning, myMin, myMax, handFret, used);
                else if (movable.Count == 1)
                {
                    var n = movable[0];
                    // Finish a slide on the starting string even when a shorter reach
                    // would put the same pitch on a different string.
                    if (previous.TryGetValue(n.String, out var from) && from.source.Tech.HasFlag(Tech.Slide) &&
                        from.source.SlideTo == n.Fret && from.mapped.SlideTo >= 0 &&
                        (used & (1 << from.mapped.String)) == 0 &&
                        myTuning[from.mapped.String - 1] + from.mapped.SlideTo == FitPitchToRange(n.Midi, myMin, myMax))
                    {
                        n.String = from.mapped.String;
                        n.Fret = from.mapped.SlideTo;
                        n.Midi = myTuning[n.String - 1] + n.Fret;
                    }
                    else RemapSingle(n, myTuning, myMin, myMax, handFret, used);
                }

                int pos = -1;
                foreach (var n in e2.Notes)
                {
                    if (!n.Playable) continue;
                    used |= 1 << n.String;
                    if (n.Fret > 0 && (pos < 0 || n.Fret < pos)) pos = n.Fret;
                }

                for (int i = 0; i < e2.Notes.Count; i++)
                {
                    var src = ev.Notes[i];
                    var n = e2.Notes[i];
                    bool hasPrev = previous.TryGetValue(src.String, out var prev);
                    if (n.Kind == NoteKind.Dead)
                    {
                        int preferred = hasPrev ? prev.mapped.String : src.String;
                        if ((used & (1 << preferred)) != 0)
                            preferred = Enumerable.Range(1, 6).Where(s => (used & (1 << s)) == 0)
                                .OrderBy(s => Math.Abs(s - src.String)).FirstOrDefault();
                        if (preferred == 0) continue;
                        used |= 1 << preferred;
                        n.String = preferred;
                        n.Fret = Math.Clamp(handFret >= 0 ? handFret : n.Fret, 0, 24);
                        n.Midi = myTuning[n.String - 1] + n.Fret;
                        previous.Remove(src.String);
                        continue;
                    }

                    // Pair slides by original string. An octave change can make the
                    // two ends incompatible even if each pitch alone fits the guitar.
                    if (n.Playable && hasPrev && prev.source.SlideTo == src.Fret && prev.source.Tech.HasFlag(Tech.Slide))
                    {
                        if (prev.mapped.String != n.String || prev.mapped.SlideTo != n.Fret)
                        {
                            ClearSlide(prev.mapped);
                            n.Tech &= ~Tech.Linked;
                        }
                    }
                    if (src.SlideTo >= 0)
                    {
                        n.SlideTo = n.Fret + src.SlideTo - src.Fret;
                        if (n.SlideTo < 0 || n.SlideTo > 24) ClearSlide(n);
                    }
                    previous[src.String] = (src, n);
                }
                if (pos > 0) handFret = pos;
                o.Events.Add(e2);
            }

            o.Moves = ComputeMoves(o.Events);
            AssignFingers(o.Events);
            return o;
        }

        static int FitPitchToRange(int midi, int minOpen, int maxOpen)
        {
            while (midi < minOpen) midi += 12;
            while (midi > maxOpen + 24) midi -= 12;
            return midi;
        }

        static void ClearSlide(SNote n)
        {
            n.SlideTo = -1;
            n.Tech &= ~(Tech.Slide | Tech.SlideOut);
        }

        static void RemapSingle(SNote n, List<int> myTuning, int myMin, int myMax, int handFret, int used)
        {
            int midi = FitPitchToRange(n.Midi, myMin, myMax);
            bool shifted = midi != n.Midi;
            int bestS = 0, bestF = 0;
            double bestCost = double.MaxValue;
            for (int s = 1; s <= 6; s++)
            {
                if ((used & (1 << s)) != 0) continue;
                // Prefer exact pitch. If its only string is held, use the nearest
                // octave on a free string rather than interrupting the sustain.
                int open = myTuning[s - 1];
                int f = FitPitchToRange(midi, open, open) - open;
                double cost = 100 * Math.Abs(open + f - midi) + (shifted ? 0.45 : 1.4) * Math.Abs(s - n.String) + 0.12 * f;
                if (!shifted && s == n.String) cost -= 1.8;
                if (f > 19 && n.Fret <= 17) cost += (f - 19) * 2.5;
                if (handFret >= 0)
                {
                    if (f > 0) cost += 0.65 * Math.Abs(f - handFret);
                    else cost += handFret > 6 && n.Fret > 0 ? 2.0 : 0.25 * handFret;
                }
                if (n.SlideTo >= 0 && f + n.SlideTo - n.Fret is >= 0 and <= 24) cost -= 1.5;
                if (cost < bestCost) { bestCost = cost; bestS = s; bestF = f; }
            }
            if (bestS == 0) return;
            n.String = bestS; n.Fret = bestF; n.Midi = myTuning[bestS - 1] + bestF;
        }

        static void RemapChord(List<SNote> notes, List<int> myTuning, int myMin, int myMax, int handFret, int used)
        {
            int k = notes.Count;
            var origS = new int[k];
            var midis = new int[k];
            int minMidi = int.MaxValue, maxMidi = int.MinValue;
            int origMinS = 99, origMaxS = 0;
            for (int i = 0; i < k; i++)
            {
                origS[i] = notes[i].String;
                midis[i] = notes[i].Midi;
                if (midis[i] < minMidi) minMidi = midis[i];
                if (midis[i] > maxMidi) maxMidi = midis[i];
                if (origS[i] < origMinS) origMinS = origS[i];
                if (origS[i] > origMaxS) origMaxS = origS[i];
            }
            int origGaps = Math.Max(0, (origMaxS - origMinS + 1) - k);

            // If the chord's bass note is below our lowest string, raise the whole chord an octave
            // so power chords / triads keep their clean voicing instead of inverting or colliding.
            int chordOct = 0;
            while (minMidi + chordOct < myMin && maxMidi + chordOct + 12 <= myMax + 20) chordOct += 12;
            while (maxMidi + chordOct > myMax + 24 && minMidi + chordOct - 12 >= myMin) chordOct -= 12;
            for (int i = 0; i < k; i++)
                midis[i] = FitPitchToRange(midis[i] + chordOct, myMin, myMax);

            // Build valid (string, fret) candidates per note.
            var cands = new List<(int s, int f)>[k];
            for (int i = 0; i < k; i++)
            {
                cands[i] = new List<(int, int)>(6);
                for (int s = 1; s <= 6; s++)
                {
                    int f = midis[i] - myTuning[s - 1];
                    if (f >= 0 && f <= 24) cands[i].Add((s, f));
                }
            }

            var chosen = new (int s, int f)[k];
            var best = new (int s, int f)[k];
            double bestCost = double.MaxValue;
            int visited = 0;

            void Search(int idx, int usedMask)
            {
                if (++visited > 4096) return;
                if (idx == k)
                {
                    int minF = 99, maxF = 0, minS = 99, maxS = 0, frettedCount = 0;
                    double sumF = 0, strDiff = 0, monoPen = 0;
                    for (int i = 0; i < k; i++)
                    {
                        int s = chosen[i].s, f = chosen[i].f;
                        if (s < minS) minS = s;
                        if (s > maxS) maxS = s;
                        if (f > 0) { if (f < minF) minF = f; if (f > maxF) maxF = f; frettedCount++; }
                        sumF += f;
                        strDiff += Math.Abs(s - origS[i]);
                        for (int j = i + 1; j < k; j++)
                        {
                            if ((midis[i] < midis[j] && chosen[i].s < chosen[j].s) ||
                                (midis[i] > midis[j] && chosen[i].s > chosen[j].s))
                                monoPen += 3.0;
                        }
                    }
                    int span = frettedCount > 0 ? maxF - minF : 0;
                    double spanCost = span <= 3 ? span * 0.35 : span == 4 ? 2.0 : 2.0 + 9.0 * (span - 3);
                    int gaps = Math.Max(0, (maxS - minS + 1) - k);
                    double gapCost = gaps > origGaps ? 1.6 * (gaps - origGaps) : 0.0;
                    double handCost = handFret >= 0 && frettedCount > 0 ? 0.45 * Math.Abs(minF - handFret) : 0.0;
                    double highCost = maxF > 17 ? (maxF - 17) * 2.5 : 0.0;
                    double cost = spanCost + gapCost + monoPen + handCost + highCost + 0.12 * (sumF / k) + (chordOct == 0 ? 0.4 : 0.08) * strDiff;
                    if (cost < bestCost)
                    {
                        bestCost = cost;
                        Array.Copy(chosen, best, k);
                    }
                    return;
                }
                foreach (var c in cands[idx])
                {
                    int bit = 1 << c.s;
                    if ((usedMask & bit) != 0) continue;
                    chosen[idx] = c;
                    Search(idx + 1, usedMask | bit);
                }
            }

            Search(0, used);

            for (int i = 0; i < k; i++)
            {
                var n = notes[i];
                n.Midi = midis[i];
                if (bestCost < double.MaxValue)
                {
                    n.String = best[i].s;
                    n.Fret = best[i].f;
                }
                else
                {
                    RemapSingle(n, myTuning, myMin, myMax, handFret, used);
                    used |= 1 << n.String;
                }
            }
        }

        /// <summary>Easier version of a track. level 1: chords in open shapes; level 2: only the lowest note of each chord.</summary>
        public static STrack SimplifyTrack(STrack td, int level)
        {
            if (level <= 0) return td;
            var baseT = td.Tuning.Take(6).Select(m => m - td.Capo).ToList();
            bool standard = baseT.SequenceEqual(Chords.GuitarStd);
            var o = new STrack { Name = td.Name, Tuning = td.Tuning.ToList(), Measures = td.Measures, Capo = td.Capo };
            foreach (var ev in td.Events)
            {
                var e2 = ev.Copy();
                var pl = e2.Playable();
                if (level >= 2 && pl.Count > 1)
                {
                    var low = pl[0];
                    foreach (var n in pl) if (n.Midi < low.Midi) low = n;
                    e2.Notes = new List<SNote> { low };
                }
                else if (level == 1 && pl.Count >= 3)
                {
                    string baseName = e2.Chord.Split('/')[0];
                    string key = Chords.EasyAlt.TryGetValue(baseName, out var alt) ? alt : baseName;
                    if (standard && Chords.Shapes.TryGetValue(key, out var shape))
                        e2.Notes = shape.Select(s => new SNote(s[0], s[1], td.Tuning[s[0] - 1] + s[1], NoteKind.Normal, s[2])).ToList();
                    else if (pl.Count > 3)
                        e2.Notes = pl.OrderBy(n => n.Midi).Take(3).ToList();
                }
                o.Events.Add(e2);
            }
            o.Moves = ComputeMoves(o.Events);
            AssignFingers(o.Events);
            string extra = level == 1 ? "easy version: chords in open shapes" : "easy version: only the lowest note of each chord";
            o.AdaptNote = (td.AdaptNote != "" ? td.AdaptNote + "; " : "") + extra;
            return o;
        }
    }
}
