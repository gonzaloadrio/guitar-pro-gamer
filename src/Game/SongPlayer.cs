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
        public (int a, int b) Loop = (-1, -1);        // (start_tick, end_tick) or (-1,-1)
        public bool Waiting;
        public double ArmedTime;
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
        double _lastVp = -1.0;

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
            Waiting = false; Finished = false; HasSync = false;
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
            var b = ms[Math.Clamp(mTo - 1, 0, ms.Count - 1)];
            Loop = (a.Start, b.Start + b.Length);
        }

        public bool HasLoop => Loop.a >= 0;

        public void Play(bool countIn = true)
        {
            if (Track == null) return;
            if (Finished)
            {
                SeekTick(HasLoop ? Loop.a : Track.Measures[0].Start);
                countIn = true;
            }
            double start = Pos;
            Pre = new();
            int step = TPQ * 4 / Track.Measures[0].Den;
            if (countIn && !WaitMode)
                for (int k = 0; k < 3; k++) Pre.Add((start - (3 - k) * step, k == 0));
            Pi = 0;
            if (Pre.Count > 0) Pos = start - 3 * step;
            Playing = true;
            _lastUsec = (long)Time.GetTicksUsec();
            HasSync = false;
        }

        public void Pause() { Playing = false; }

        public void Stop()
        {
            Playing = false;
            if (Track != null) SeekTick(HasLoop ? Loop.a : Track.Measures[0].Start);
        }

        public void Release()
        {
            if (Waiting) { Waiting = false; Ei++; _lastUsec = (long)Time.GetTicksUsec(); }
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
            if (!Playing || Waiting || !HasSync) return Pos;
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
            if (!Playing || Track == null || Waiting) return;
            double bpm = Song.BpmAt(Math.Max(Pos, 0.0));
            double tps = bpm / 60.0 * TPQ * Speed;
            double newPos = Pos + tps * dt;
            HasSync = true; SyncPos = newPos; SyncTime = t / 1e6; SyncTps = tps;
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
                    Pos = ev.Tick; Waiting = true; ArmedTime = NowS();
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
