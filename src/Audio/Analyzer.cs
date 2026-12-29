using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace GuitarProGamer
{
    public class AnalysisJob
    {
        public string Id = "", Kind = "pitch";       // pitch | chord | live
        public float[] X; public int YinLength = -1; public double Fs;
        public double Gate;                          // 0 = no filter
        public List<double> Freqs = new(); public List<int> Midis = new(); public List<(int s, int midi)> Unplayed = new();
    }

    public class AnalysisResult
    {
        public bool Quiet, Ok; public double F, Rms; public List<int> Extras = new(); public bool[] Heard;
    }

    /// <summary>Analysis thread: computes the pitch (YIN) and the spectrum without blocking the drawing.</summary>
    public class Analyzer
    {
        Thread _thread;
        readonly SemaphoreSlim _sem = new(0);
        readonly object _lock = new();
        readonly List<AnalysisJob> _jobs = new();
        readonly Dictionary<string, AnalysisResult> _results = new();
        volatile bool _quit;

        public void Start()
        {
            if (_thread != null) return;
            _quit = false;
            _thread = new Thread(Run) { IsBackground = true, Name = "Analyzer" };
            _thread.Start();
        }

        public void Stop()
        {
            if (_thread == null) return;
            _quit = true;
            _sem.Release();
            _thread.Join(500);
            _thread = null;
        }

        /// <summary>Queues a job; id identifies the result. A previous pending job with the same id is replaced.</summary>
        public void Submit(AnalysisJob job)
        {
            lock (_lock)
            {
                _jobs.RemoveAll(j => j.Id == job.Id);
                _jobs.Add(job);
            }
            _sem.Release();
        }

        public AnalysisResult Take(string id)
        {
            lock (_lock)
            {
                if (_results.Remove(id, out var r)) return r;
                return null;
            }
        }

        void Run()
        {
            while (true)
            {
                _sem.Wait();
                if (_quit) return;
                AnalysisJob job = null;
                lock (_lock)
                {
                    if (_jobs.Count > 0) { job = _jobs[0]; _jobs.RemoveAt(0); }
                }
                if (job == null) continue;
                var res = new AnalysisResult();
                try
                {
                    if (job.Kind == "live")
                    {
                        int tailLen = Math.Min(job.X.Length, Math.Max(512, (int)Math.Round(job.Fs * 0.04)));
                        res.Rms = TailRms(job.X, job.X.Length - tailLen, tailLen);
                        if (job.Gate > 0 && res.Rms < job.Gate * 0.75)
                        {
                            res.Quiet = true;
                            res.F = 0.0;
                        }
                        else
                        {
                            int yinLen = job.YinLength > 0 ? Math.Min(job.X.Length, job.YinLength) : job.X.Length;
                            float[] yinBuf = job.X;
                            if (yinLen < job.X.Length)
                            {
                                yinBuf = new float[yinLen];
                                Array.Copy(job.X, job.X.Length - yinLen, yinBuf, 0, yinLen);
                            }
                            res.F = Dsp.Yin(yinBuf, job.Fs);
                            if (job.Freqs != null && job.Freqs.Count >= 2)
                            {
                                var sp = Dsp.ComputeSpectrum(job.X, job.Fs);
                                var heard = new bool[job.Freqs.Count];
                                for (int i = 0; i < job.Freqs.Count; i++)
                                    heard[i] = Dsp.NoteHeard(sp, job.Freqs[i]);
                                res.Heard = heard;
                            }
                        }
                    }
                    else if (job.Gate > 0 && PeakRms(job.X) < job.Gate)
                    {
                        res.Quiet = true;          // below the minimum level to count: noise
                        if (job.Kind == "pitch") res.F = 0.0; else { res.Ok = false; res.Extras = new(); }
                    }
                    else if (job.Kind == "pitch") res.F = Dsp.Yin(job.X, job.Fs);
                    else
                    {
                        var sp = Dsp.ComputeSpectrum(job.X, job.Fs);
                        bool ok = Dsp.NotesHeard(sp, job.Freqs);
                        res.Ok = ok;
                        res.Extras = ok && job.Unplayed.Count > 0 ? Dsp.ExtraStrings(sp, job.Midis, job.Unplayed) : new List<int>();
                    }
                }
                catch (Exception) { res.F = 0; res.Ok = false; }
                lock (_lock) _results[job.Id] = res;
            }
        }

        /// <summary>Level (RMS) of the loudest piece of the signal, in blocks of 512 samples.</summary>
        public static double PeakRms(float[] x)
        {
            double best = 0;
            for (int i = 0; i < x.Length; i += 512)
            {
                int n = Math.Min(512, x.Length - i);
                double sq = 0;
                for (int j = 0; j < n; j++) sq += x[i + j] * x[i + j];
                best = Math.Max(best, Math.Sqrt(sq / n));
            }
            return best;
        }

        static double TailRms(float[] x, int start, int len)
        {
            if (len <= 0) return 0;
            double sq = 0;
            for (int i = 0; i < len; i++) sq += x[start + i] * x[start + i];
            return Math.Sqrt(sq / len);
        }
    }
}
