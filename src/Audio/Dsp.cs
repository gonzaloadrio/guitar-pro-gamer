using System;
using System.Collections.Generic;
using System.Linq;

namespace GuitarProGamer
{
    /// <summary>Detect plucks on the sample clock, independently of the rendering frame rate.</summary>
    internal sealed class AttackDetector
    {
        public const double BlockSeconds = .005;
        const int Window = 3, History = 16;
        readonly (double energy, double edge)[] _blocks = new (double, double)[History];
        double _previous;
        int _cooldown;

        public void Reset()
        {
            Array.Clear(_blocks);
            _previous = 0;
            _cooldown = 0;
        }

        // Compare 15 ms windows rather than individual peaks of a low string.
        // A pick can also add a sharp transient without making the note louder.
        public bool Push(ReadOnlySpan<float> block, double gate)
        {
            double energy = 0, edge = 0, spike = 0;
            foreach (double x in block)
            {
                double d = x - _previous;
                energy += x * x;
                edge += d * d;
                spike = Math.Max(spike, d * d);
                _previous = x;
            }
            Array.Copy(_blocks, 0, _blocks, 1, History - 1);
            _blocks[0] = (energy, edge - spike); // Ignore an isolated discontinuity.
            if (_cooldown > 0) { _cooldown--; return false; }
            var (power, brightness) = SumWindow(0);
            double floor = gate * gate * block.Length * Window;
            if (power < floor) return false;

            // Compare against the strongest recent window so beating, vibrato
            // and brief dips in a decaying note do not rearm the same attack.
            double reference = 0, high = 0;
            for (int i = Window; i <= History - Window; i++)
            {
                var (level, transient) = SumWindow(i);
                reference = Math.Max(reference, level);
                high = Math.Max(high, transient);
            }
            // After a deliberate mute the next stroke may be much softer.
            double previous = SumWindow(Window).energy;
            bool muted = previous < floor * .25;
            bool rise = power > 1.5 * 1.5 * reference;
            bool pick = power > .60 * previous && power > .20 * reference && brightness > 2.4 * 2.4 * high;
            if (!muted && !rise && !pick) return false;
            _cooldown = History - 1;
            return true;
        }

        (double energy, double edge) SumWindow(int start)
        {
            double energy = 0, edge = 0;
            for (int i = start; i < start + Window; i++)
            {
                energy += _blocks[i].energy;
                edge += _blocks[i].edge;
            }
            return (energy, edge);
        }
    }

    public struct Spectrum { public float[] Mag; public double Df; }

    /// <summary>Signal analysis: FFT, pitch detection (YIN) and note/string checking by spectrum.</summary>
    public static class Dsp
    {
        public static void Fft(float[] re, float[] im)
        {
            int n = re.Length;
            int j = 0;
            for (int i = 1; i < n; i++)
            {
                int bit = n >> 1;
                while ((j & bit) != 0) { j ^= bit; bit >>= 1; }
                j ^= bit;
                if (i < j)
                {
                    (re[i], re[j]) = (re[j], re[i]);
                    (im[i], im[j]) = (im[j], im[i]);
                }
            }
            for (int length = 2; length <= n; length <<= 1)
            {
                double ang = -2.0 * Math.PI / length;
                double wr = Math.Cos(ang), wi = Math.Sin(ang);
                int half = length >> 1;
                for (int i = 0; i < n; i += length)
                {
                    double cr = 1.0, ci = 0.0;
                    for (int k = 0; k < half; k++)
                    {
                        int a = i + k, b = a + half;
                        double xr = re[b] * cr - im[b] * ci;
                        double xi = re[b] * ci + im[b] * cr;
                        re[b] = (float)(re[a] - xr); im[b] = (float)(im[a] - xi);
                        re[a] += (float)xr; im[a] += (float)xi;
                        double nr = cr * wr - ci * wi;
                        ci = cr * wi + ci * wr;
                        cr = nr;
                    }
                }
            }
        }

        /// <summary>Averages every f samples (simple decimation).</summary>
        public static float[] Decimate(float[] x, int f)
        {
            int n = x.Length / f;
            var o = new float[n];
            for (int i = 0; i < n; i++)
            {
                float s = 0;
                for (int k = 0; k < f; k++) s += x[i * f + k];
                o[i] = s / f;
            }
            return o;
        }

        /// <summary>Fundamental frequency (Hz) with YIN, or 0 if there is no clear note.</summary>
        public static double Yin(float[] xIn, double fs, double fmin = 45.0, double fmax = 1200.0, double thr = 0.15)
        {
            const int dec = 4;
            var x = Decimate(xIn, dec);
            double fd = fs / dec;
            double mean = 0;
            foreach (var v in x) mean += v;
            mean /= Math.Max(x.Length, 1);
            for (int i = 0; i < x.Length; i++) x[i] -= (float)mean;
            const int N = 512;
            int tmax = Math.Min((int)(fd / fmin), x.Length - N);
            if (tmax < 16) return 0.0;
            double e = 0;
            for (int i = x.Length - N; i < x.Length; i++) e += x[i] * x[i];
            if (Math.Sqrt(e / N) < 0.003) return 0.0;
            int blen = N + tmax;
            int nfft = 1;
            while (nfft < N + blen) nfft <<= 1;
            var ar = new float[nfft]; var ai = new float[nfft]; var br = new float[nfft]; var bi = new float[nfft];
            for (int i = 0; i < N; i++) ar[i] = x[i];
            for (int i = 0; i < blen; i++) br[i] = x[i];
            Fft(ar, ai); Fft(br, bi);
            var cr = new float[nfft]; var ci = new float[nfft];
            for (int k = 0; k < nfft; k++)
            {
                float rr = ar[k] * br[k] + ai[k] * bi[k];
                float ii = ar[k] * bi[k] - ai[k] * br[k];
                cr[k] = rr; ci[k] = -ii;
            }
            Fft(cr, ci);
            var cs = new double[blen + 1];
            for (int i = 0; i < blen; i++) cs[i + 1] = cs[i] + x[i] * x[i];
            var d = new float[tmax];
            for (int tau = 1; tau < tmax; tau++)
                d[tau] = (float)(cs[N] + (cs[tau + N] - cs[tau]) - 2.0 * cr[tau] / nfft);
            var cm = new float[tmax];
            cm[0] = 1f;
            double run = 0;
            for (int tau = 1; tau < tmax; tau++)
            {
                run += d[tau];
                cm[tau] = (float)(d[tau] * tau / Math.Max(run, 1e-12));
            }
            int tmin = Math.Max((int)(fd / fmax), 1);
            var mins = new List<int>();
            double best = 1e9;
            for (int i = tmin; i < tmax - 1; i++)
                if (cm[i] < cm[i - 1] && cm[i] <= cm[i + 1] && cm[i] < 0.4) { mins.Add(i); best = Math.Min(best, cm[i]); }
            if (mins.Count == 0) return 0.0;
            double lim = best + (best < thr ? 0.12 : 0.0);
            double t = mins[0];
            foreach (var i in mins) if (cm[i] <= lim) { t = i; break; }
            int ti = (int)t;
            if (ti > 0 && ti < tmax - 1)
            {
                double y0 = cm[ti - 1], y1 = cm[ti], y2 = cm[ti + 1];
                double den = y0 - 2.0 * y1 + y2;
                if (den != 0.0) t += 0.5 * (y0 - y2) / den;
            }
            return fd / t;
        }

        /// <summary>Magnitude spectrum (Hann window) of the last 8192 samples decimated by half → bins of ~5.86 Hz.</summary>
        public static Spectrum ComputeSpectrum(float[] xIn, double fs)
        {
            var x = Decimate(xIn, 2);
            int n = 1;
            while (n * 2 <= x.Length) n *= 2;
            var re = new float[n]; var im = new float[n];
            double wsum = 0;
            int off = x.Length - n;
            for (int i = 0; i < n; i++)
            {
                double w = 0.5 - 0.5 * Math.Cos(2.0 * Math.PI * i / (n - 1));
                re[i] = (float)(x[off + i] * w);
                wsum += w;
            }
            Fft(re, im);
            int half = n / 2;
            var mag = new float[half];
            for (int k = 0; k < half; k++) mag[k] = (float)(Math.Sqrt(re[k] * re[k] + im[k] * im[k]) * 2.0 / wsum);
            return new Spectrum { Mag = mag, Df = (fs / 2.0) / n };
        }

        public static (bool ok, double peak, double med) Band(Spectrum sp, double f)
        {
            var mag = sp.Mag; double df = sp.Df;
            double half = Math.Max(f * 0.0146, 6.0);
            int lo = Math.Max((int)Math.Ceiling((f - half) / df), 1);
            int hi = Math.Min((int)Math.Floor((f + half) / df), mag.Length - 1);
            int alo = Math.Max((int)Math.Ceiling((f - 70.0) / df), 1);
            int ahi = Math.Min((int)Math.Floor((f + 70.0) / df), mag.Length - 1);
            double peak = 0;
            for (int k = lo; k <= hi; k++) peak = Math.Max(peak, mag[k]);
            var around = new List<float>();
            for (int k = alo; k <= ahi; k++) if (k < lo || k > hi) around.Add(mag[k]);
            around.Sort();
            double med = around.Count > 0 ? around[(int)(around.Count * 0.35)] : 0.0;   // background level (35th percentile)
            return (hi >= lo && around.Count > 0, peak, med);
        }

        /// <summary>Does a single target frequency sound in the spectrum?</summary>
        public static bool NoteHeard(Spectrum sp, double f)
        {
            var b = Band(sp, f);
            return b.ok && b.peak >= Math.Max(5.0 * b.med, 0.0012);
        }

        /// <summary>Do all the frequencies in freqs sound (fundamental or harmonics)?</summary>
        public static bool NotesHeard(Spectrum sp, IEnumerable<double> freqs)
        {
            foreach (var f in freqs)
                if (!NoteHeard(sp, f)) return false;
            return true;
        }

        /// <summary>Open strings that ring even though the chord does not ask for them. unplayed = (string no., open midi).</summary>
        public static List<int> ExtraStrings(Spectrum sp, IEnumerable<int> expectedMidis, IEnumerable<(int s, int midi)> unplayed)
        {
            var o = new List<int>();
            var exp = expectedMidis.Select(m => Chords.MidiFreq(m)).ToList();
            foreach (var u in unplayed)
            {
                double f = Chords.MidiFreq(u.midi);
                bool skip = false;
                foreach (var e in exp)
                    foreach (var h in new[] { 1, 2, 3, 4 })
                        if (Math.Abs(f / (e * h) - 1.0) < 0.04) skip = true;
                if (skip) continue;
                var b = Band(sp, f);
                if (b.ok && b.peak > Math.Max(8.0 * b.med, 0.0015)) o.Add(u.s);
            }
            return o;
        }
    }
}
