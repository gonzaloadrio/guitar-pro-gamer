using System;
using System.Buffers;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace GuitarProGamer
{
    public class AnalysisJob
    {
        public string Id = "", Kind = "pitch";       // pitch | chord
        public float[] X; public int Length = -1; public bool Pooled; public double Fs;
        public double Gate;                          // 0 = no filter
        public List<double> Freqs = new(); public List<int> Midis = new(); public List<(int s, int midi)> Unplayed = new();
    }

    public class AnalysisResult
    {
        public bool Quiet, Ok; public double F; public List<int> Extras = new();
    }

    /// <summary>Analysis thread: computes the pitch (YIN) and the spectrum without blocking the drawing.</summary>
    public class Analyzer
    {
        static readonly bool DebugChord = Environment.GetEnvironmentVariable("GPG_DEBUG_CHORD") == "1";
        Thread _thread;
        readonly SemaphoreSlim _sem = new(0);
        readonly object _lock = new();
        readonly List<AnalysisJob> _jobs = new();
        readonly Dictionary<string, AnalysisResult> _results = new();
        float[] _specMag;
        volatile bool _quit;

        static void ReleaseJob(AnalysisJob job)
        {
            if (job != null && job.Pooled && job.X != null)
            {
                ArrayPool<float>.Shared.Return(job.X);
                job.X = null;
                job.Pooled = false;
            }
        }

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
            lock (_lock)
            {
                for (int i = 0; i < _jobs.Count; i++) ReleaseJob(_jobs[i]);
                _jobs.Clear();
            }
        }

        /// <summary>Queues a job; id identifies the result. A previous pending job with the same id is replaced.</summary>
        public void Submit(AnalysisJob job)
        {
            lock (_lock)
            {
                for (int i = 0; i < _jobs.Count; i++)
                    if (_jobs[i].Id == job.Id) ReleaseJob(_jobs[i]);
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
                    var span = job.Length >= 0 ? job.X.AsSpan(0, Math.Min(job.Length, job.X.Length)) : job.X.AsSpan();
                    if (job.Gate > 0 && PeakRms(span) < job.Gate)
                    {
                        res.Quiet = true;          // below the minimum level to count: noise
                        if (job.Kind == "pitch") res.F = 0.0; else { res.Ok = false; res.Extras = new(); }
                    }
                    else if (job.Kind == "pitch") res.F = Dsp.Yin(span, job.Fs);
                    else
                    {
                        var sp = Dsp.ComputeSpectrumInto(span, job.Fs, ref _specMag);
                        bool ok = Dsp.NotesHeard(sp, job.Freqs);
                        res.Ok = ok;
                        res.Extras = ok && job.Unplayed.Count > 0 ? Dsp.ExtraStrings(sp, job.Midis, job.Unplayed) : new List<int>();
                        if (DebugChord)
                            Godot.GD.Print($"[chord] id={job.Id} fs={job.Fs:F0} df={sp.Df:F2} ok={ok} extras=[{string.Join(",", res.Extras)}] {Dsp.DiagnoseNotes(sp, job.Freqs)}");
                    }
                }
                catch (Exception) { res.F = 0; res.Ok = false; }
                finally { ReleaseJob(job); }
                lock (_lock) _results[job.Id] = res;
            }
        }

        /// <summary>Level (RMS) of the loudest piece of the signal, in blocks of 512 samples.</summary>
        public static double PeakRms(float[] x) => PeakRms(x.AsSpan());

        /// <summary>Level (RMS) of the loudest piece of the signal, in blocks of 512 samples.</summary>
        public static double PeakRms(ReadOnlySpan<float> x)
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
    }
}
