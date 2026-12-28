using System;
using System.Collections.Generic;

namespace GuitarProGamer
{
    /// <summary>Follows one attack until it can be judged. A plain note is judged on the first reading. A bent note is
    /// read again and again, because the string starts at the fretted pitch and only counts once it gets up there.</summary>
    internal sealed class BendListen
    {
        public double Until;                 // seconds; 0 for notes without a bend
        public double Detune;                // cents the recording is off A = 440
        public double? Cents;                // single notes: distance to the (bent) target of the best reading
        public double Hz;                    // last pitch heard
        public bool Ok;
        public List<int> Extras = new();
        double _reached = -1;

        /// <summary>How close the bent pitch has to be. Small bends get less room, so that not bending never passes.</summary>
        public static double Tolerance(double bend) => bend > 0 ? Math.Min(45.0, bend * 60.0) : 40.0;

        public static bool Bends(List<SNote> notes) => notes.Exists(n => n.Bend > 0);

        /// <summary>Takes one analysis reading; true once the attack can be graded.</summary>
        public bool Feed(AnalysisResult r, List<SNote> notes, double now)
        {
            if (notes.Count == 1)
            {
                if (r.F > 0.0)
                {
                    Hz = r.F;
                    double c = GameJudge.CentsVs(r.F, Chords.MidiFreq(notes[0].Target), notes[0].Bend, Detune);
                    if (Cents == null || Math.Abs(c) < Math.Abs(Cents.Value)) Cents = c;
                    Ok = Math.Abs(Cents.Value) <= Tolerance(notes[0].Bend);
                }
            }
            else if (r.Ok && !Ok) { Ok = true; Extras = r.Extras; }
            if (Ok && _reached < 0) _reached = now;
            // once it is there, give a single note a moment to settle before grading how well it is tuned
            return now >= Until || Ok && (notes.Count > 1 || Math.Abs(Cents.Value) <= 15.0 || now - _reached >= 0.25);
        }
    }
}
