using System;
using System.Collections.Generic;
using System.Linq;

namespace GuitarProGamer
{
    /// <summary>Repeat signs of a bar. Close = extra times the section is played; Endings = bit mask of the passes
    /// that play this bar (0 = every pass).</summary>
    public struct BarRepeat { public bool Open; public int Close, Endings; }

    /// <summary>Writes repeats and alternate endings out bar by bar, in the order they are played.
    /// Directions such as D.S. or Coda are not followed.</summary>
    public static class Repeats
    {
        const int MaxBars = 4000;

        public static List<int> Order(IReadOnlyList<BarRepeat> bars)
        {
            var o = new List<int>();
            int start = 0, pass = 1, jumpedFrom = -1;
            for (int i = 0; i < bars.Count && o.Count < MaxBars; i++)
            {
                var b = bars[i];
                // past the repeated section and its endings: a later close sign goes back to here, not further
                if (jumpedFrom >= 0 && i > jumpedFrom && b.Endings == 0) { start = i; pass = 1; jumpedFrom = -1; }
                if (b.Open && i != start) { start = i; pass = 1; jumpedFrom = -1; }
                if (b.Endings != 0 && (b.Endings & (1 << (pass - 1))) == 0) continue;
                o.Add(i);
                if (b.Close > 0 && (pass <= b.Close || b.Endings != 0 && NextEndingExists(bars, i, pass + 1)))
                {
                    pass++;
                    jumpedFrom = Math.Max(jumpedFrom, i);
                    i = start - 1;
                }
            }
            return o;
        }

        static bool NextEndingExists(IReadOnlyList<BarRepeat> bars, int from, int pass)
        {
            for (int i = from + 1; i < bars.Count && bars[i].Endings != 0; i++)
                if ((bars[i].Endings & (1 << (pass - 1))) != 0) return true;
            return false;
        }

        /// <summary>Renumbers bars, notes and tempo changes following the played order.</summary>
        public static (List<SMeasure> measures, List<List<RawBeat>> tracks, List<(int tick, double bpm)> tempos) Unroll(
            List<SMeasure> measures, List<List<RawBeat>> tracks, List<(int tick, double bpm)> tempos, IReadOnlyList<BarRepeat> bars)
        {
            var order = Order(bars);
            if (order.SequenceEqual(Enumerable.Range(0, measures.Count))) return (measures, tracks, tempos);
            var sorted = tempos.Select((t, i) => (t.tick, t.bpm, i)).OrderBy(t => t.tick).ThenBy(t => t.i).ToList();
            var byBar = tracks.Select(t => t.ToLookup(b => b.Measure)).ToList();
            var om = new List<SMeasure>();
            var ot = tracks.Select(_ => new List<RawBeat>()).ToList();
            var tempoOut = new List<(int tick, double bpm)>();
            double bpm = double.NaN;
            int start = measures.Count > 0 ? measures[0].Start : SongModel.TPQ;
            foreach (int i in order)
            {
                var m = measures[i];
                int shift = start - m.Start;
                om.Add(new SMeasure(om.Count + 1, start, m.Length, m.Num, m.Den, m.Marker));
                for (int t = 0; t < tracks.Count; t++)
                    foreach (var b in byBar[t][m.Number])
                        ot[t].Add(new RawBeat { Tick = b.Tick + shift, Dur = b.Dur, Measure = om.Count, Notes = b.Notes, Text = b.Text, Stroke = b.Stroke, Chord = b.Chord });
                // the tempo in force at this bar, then the changes inside it
                double at = double.NaN;
                foreach (var t in sorted) if (t.tick <= m.Start) at = t.bpm;
                if (!double.IsNaN(at) && at != bpm) { tempoOut.Add((om.Count == 1 ? 0 : start, at)); bpm = at; }
                foreach (var t in sorted)
                    if (t.tick > m.Start && t.tick < m.Start + m.Length) { tempoOut.Add((t.tick + shift, t.bpm)); bpm = t.bpm; }
                start += m.Length;
            }
            return (om, ot, tempoOut);
        }
    }
}
