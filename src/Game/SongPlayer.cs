using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace GuitarProGamer
{
    /// <summary>Player: advances the position (in ticks) with the system clock, triggers the metronome and the guide note.</summary>
    public class SongPlayer
    {
        const int TPQ = SongModel.TPQ;

        public event Action<bool> Click;
        public event Action<SEvent> Guide;
        public event Action PassFinished;

        public SSong Song;
        public STrack Track;
        public bool Playing;
        public double Pos;
        public double Speed = 1.0;
        public bool Metronome = true, GuideOn = true, WaitMode;
        public int CountInBars = 1;                   // 0 = none, 1 = one bar of clicks, 2 = two bars
        public (int a, int b) Loop = (-1, -1);        // (start_tick, end_tick) or (-1,-1)
        public bool Waiting;
        public const double LearnWindow = .20;
        public double ArmedTime;
        // A target can be active while the song is still moving.
        public bool Holding { get; private set; }
        public void CheckDeadline(double now, double latency, double analysisUntil)
        {
            if (Waiting && now > Math.Max(ArmedTime + LearnWindow + latency, analysisUntil))
                Holding = true;
        }
        public bool Finished;
        public int Ei, Ci;
        public List<(int tick, bool accent)> Clicks = new();
        public List<int> ClickTicks = new();
        public int[] EventTicks = Array.Empty<int>();
        public List<(double tick, bool accent)> Pre = new();
        public int Pi;
        public bool HasSync; public double SyncPos, SyncTime, SyncTps;     // [tick, seconds, ticks/sec]
        public int PassId;
        public double FreeBpm; public int FreePerBar = 4; public double FreeNext; public int FreeCount;
        long _lastUsec;
        double pausedAt;
        double _lastVp = -1.0, countInTarget;

        public static double NowS() => Time.GetTicksUsec() / 1e6;

        public void SetSong(SSong s) { Song = s; Track = null; Playing = false; }

        public void SetTrack(STrack td)
        {
            Track = td;
            EventTicks = td.Events.Select(e => e.Tick).ToArray();
            Clicks = new(); ClickTicks = new();
            foreach (var m in td.Measures)
            {
                int step = TPQ * 4 / m.Den;
                for (int k = 0; k < m.Num; k++)
                {
                    Clicks.Add((m.Start + k * step, k == 0));
                    ClickTicks.Add(m.Start + k * step);
                }
            }
            Playing = false; Waiting = false;
            SeekTick(td.Measures[0].Start);
        }

        public static int BisectLeft(IList<int> a, double x)
        {
            int lo = 0, hi = a.Count;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                if (a[mid] < x) lo = mid + 1; else hi = mid;
            }
            return lo;
        }
        public int BisectEvents(double x) => BisectLeft(EventTicks, x);

        public void SeekTick(double tick)
        {
            if (Track == null) return;
            int lo = Track.Measures[0].Start;
            Pos = Math.Clamp(tick, lo, Track.EndTick - 1);
            Ei = BisectLeft(EventTicks, Pos - 1);
            Ci = BisectLeft(ClickTicks, Pos);
            pausedAt = 0;
            Waiting = Holding = false; Finished = false; HasSync = false; Pre.Clear(); Pi = 0;
        }

        public void SeekMeasure(int number)
        {
            if (Track != null) SeekTick(Track.Measures[Math.Clamp(number - 1, 0, Track.Measures.Count - 1)].Start);
        }

        public void SetLoop(int mFrom, int mTo)
        {
            if (Track == null || mFrom < 1) { Loop = (-1, -1); return; }
            var ms = Track.Measures;
            var a = ms[Math.Clamp(mFrom - 1, 0, ms.Count - 1)];
            var b = ms[Math.Clamp(Math.Max(mFrom, mTo) - 1, 0, ms.Count - 1)];
            Loop = (a.Start, b.Start + b.Length);
        }

        public bool HasLoop => Loop.a >= 0;

        public void Play(bool countIn = true)
        {
            if (Track == null) return;
            if (Finished || (HasLoop && (Pos < Loop.a || Pos >= Loop.b) && Pre.Count == 0))
            {
                SeekTick(HasLoop ? Loop.a : Track.Measures[0].Start);
                countIn = true;
            }
            // Do not compound a count-in when pausing and resuming it.
            if (Pre.Count > 0 && Pos < countInTarget) SeekTick(countInTarget);
            double start = countInTarget = Pos;
            Pre = new();
            int step = TPQ * 4 / Track.Measures[0].Den;
            if (countIn && !WaitMode)
            {
                int per = Math.Max(Track.Measures[0].Num, 2), nb = per * Math.Clamp(CountInBars, 0, 2);
                for (int k = 0; k < nb; k++) Pre.Add((start - (nb - k) * step, k % per == 0));
            }
            Pi = 0;
            if (Pre.Count > 0) Pos = start - Pre.Count * step;
            if (Waiting && pausedAt > 0) ArmedTime += NowS() - pausedAt;
            pausedAt = 0;
            Playing = true;
            _lastUsec = (long)Time.GetTicksUsec();
            HasSync = false;
        }

        public void Pause()
        {
            if (Playing && Waiting) pausedAt = NowS();
            Playing = false;
        }

        public void Stop()
        {
            Playing = false;
            if (Track != null) SeekTick(HasLoop ? Loop.a : Track.Measures[0].Start);
        }

        public void Release()
        {
            if (!Waiting) return;
            if (Holding) _lastUsec = (long)Time.GetTicksUsec();
            Waiting = Holding = false;
            Ei++;
        }

        public SEvent CurrentEvent() => Track != null && Ei >= 0 && Ei < Track.Events.Count ? Track.Events[Ei] : null;

        public void FreeStart(double bpm, int perBar = 4)
        {
            FreeBpm = bpm; FreePerBar = perBar; FreeNext = NowS(); FreeCount = 0;
        }
        public void FreeStop() { FreeBpm = 0.0; }

        /// <summary>Position to draw: the extrapolated clock minus the output latency (to see what you hear).</summary>
        public double VisualPos(double outLatency)
        {
            if (!Playing || Holding || !HasSync) return Pos;
            double tps = SyncTps;
            double p = Pos - outLatency * tps;
            p = Math.Max(p, Pos - 0.3 * tps);
            if (HasLoop) p = Math.Min(p, Loop.b);
            else if (Track != null) p = Math.Min(p, Track.EndTick);
            if (_lastVp >= 0.0 && p < _lastVp && _lastVp - p < 0.05 * tps) p = _lastVp;
            _lastVp = p;
            return p;
        }

        public void Update()
        {
            long t = (long)Time.GetTicksUsec();
            double dt = Math.Min((t - _lastUsec) / 1e6, 0.1);
            _lastUsec = t;
            if (FreeBpm > 0.0 && !Playing)
            {
                double nowv = NowS();
                while (FreeNext <= nowv)
                {
                    Click?.Invoke(FreeCount % FreePerBar == 0);
                    FreeCount++;
                    FreeNext += 60.0 / FreeBpm;
                }
            }
            if (!Playing || Track == null || Holding) return;
            double bpm = Song.BpmAt(Math.Max(Pos, 0.0));
            double tps = bpm / 60.0 * TPQ * Speed;
            double newPos = Pos + tps * dt;
            // Keep the first event of the next bar out of this pass, including in Learn.
            if (HasLoop) newPos = Math.Min(newPos, Loop.b);
            else if (WaitMode) newPos = Math.Min(newPos, Track.EndTick);
            HasSync = true; SyncPos = newPos; SyncTime = t / 1e6; SyncTps = tps;
            if (Waiting) { Pos = newPos; return; }
            while (Pi < Pre.Count && Pre[Pi].tick < newPos)
            {
                if (Metronome) Click?.Invoke(Pre[Pi].accent);
                Pi++;
            }
            if (Metronome && !WaitMode)
            {
                while (Ci < Clicks.Count && Clicks[Ci].tick < newPos)
                {
                    if (Clicks[Ci].tick >= Pos) Click?.Invoke(Clicks[Ci].accent);
                    Ci++;
                }
            }
            else while (Ci < Clicks.Count && Clicks[Ci].tick < newPos) Ci++;
            while (Ei < Track.Events.Count && Track.Events[Ei].Tick < newPos)
            {
                var ev = Track.Events[Ei];
                if (WaitMode && ev.Playable().Count > 0)
                {
                    ArmedTime = t / 1e6 - (newPos - ev.Tick) / tps;
                    Pos = newPos;
                    Waiting = true;
                    return;
                }
                if (GuideOn && !WaitMode && ev.Tick >= Pos) Guide?.Invoke(ev);
                Ei++;
            }
            Pos = newPos;
            if (HasLoop && Pos >= Loop.b)
            {
                SeekTick(Loop.a);
                PassId++;
                PassFinished?.Invoke();
            }
            else if (Pos >= Track.EndTick)
            {
                Playing = false; Finished = true; PassId++;
                PassFinished?.Invoke();
            }
        }
    }
}
