using System;
using System.Collections.Generic;
using System.Linq;

namespace GuitarProGamer
{
    /// <summary>One open string at a time. Only consecutive live readings can confirm a string.</summary>
    public sealed class TuningGuide
    {
        // Allow a whole-tone change (e.g. E to Drop D) with a little headroom.
        public const int Tolerance = 7, AdjustmentLimit = 230;
        const double HoldSeconds = 0.7;
        readonly double[] targets;
        readonly List<double> samples = new();
        double last = -1, since = -1;
        public int Step { get; private set; }
        public bool[] Done { get; } = new bool[6];
        public int Count => Done.Count(x => x);
        public double? Cents { get; private set; }
        public double Progress { get; private set; }
        public int Other { get; private set; } = -1;
        public double Target => targets[Step];

        public TuningGuide(IEnumerable<int> midis) => targets = midis.Select(m => Chords.MidiFreq(m)).ToArray();

        public void Select(int index)
        {
            Step = index;
            Done[index] = false;
            Clear();
        }

        public void Clear()
        {
            last = since = -1;
            samples.Clear();
            Cents = null;
            Progress = 0;
            Other = -1;
        }

        public bool Read(double hz, double now)
        {
            if (Count == 6) return false;
            if (now - last > 0.25 || now <= last) Clear();
            if (!double.IsFinite(hz) || hz <= 0) { Clear(); return false; }
            last = now;
            // Keep the measured octave. Folding it can mistake a different string for this one.
            double raw = 1200 * Math.Log2(hz / Target);
            samples.Add(raw);
            if (samples.Count > 3) samples.RemoveAt(0);
            double c = samples.OrderBy(x => x).ElementAt(samples.Count / 2);
            Cents = c;
            Other = -1;
            if (Math.Abs(c) > AdjustmentLimit)
            {
                double nearest = 100;
                for (int i = 0; i < targets.Length; i++)
                {
                    double distance = Math.Abs(c - 1200 * Math.Log2(targets[i] / Target));
                    if (distance < nearest) { nearest = distance; Other = i; }
                }
            }
            if (Math.Abs(raw) > Tolerance || Math.Abs(c) > Tolerance)
            {
                since = -1;
                Progress = 0;
                return false;
            }
            if (since < 0) since = now;
            Progress = Math.Clamp((now - since) / HoldSeconds, 0, 1);
            if (Progress < 1) return false;
            Done[Step] = true;
            if (Count < 6)
                do Step = (Step + 1) % 6; while (Done[Step]);
            Clear();
            return true;
        }
    }
}
