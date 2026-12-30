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
        int NextTargetTick()
        {
            int end = HasLoop ? Loop.b : Track.EndTick;
            for (int i = Ei + 1; i < Track.Events.Count && Track.Events[i].Tick < end; i++)
                if (Track.Events[i].Scored) return Track.Events[i].Tick;
            return end;
        }

        // A little more time on widely spaced targets avoids cutting a recording
        // for a small delay. Keep the original deadline on fast passages.
        public double LateWindow
        {
            get
            {
                if (!Waiting || SyncTps <= 0 || Song?.HasAudio != true || CurrentEvent() is not SEvent target)
                    return LearnWindow;
                double gap = (NextTargetTick() - target.Tick) / SyncTps;
                return Math.Clamp(gap / 4, LearnWindow, .30);
            }
        }
        // A target can be active while the song is still moving.
        public bool Holding { get; private set; }
        public void CheckDeadline(double now, double latency, double analysisUntil)
        {
            if (!Waiting || Holding || now <= Math.Max(ArmedTime + LateWindow + latency, analysisUntil)) return;
            Holding = true;
            _releaseLead = 0;
            // The accompaniment may have advanced during the timing window.
            // A real stop resumes at the unplayed note, with its full duration.
            if (CurrentEvent() is SEvent target)
            {
                Pos = SyncPos = _lastVp = target.Tick;
                SyncTime = now;
            }
        }
        public bool Finished;
        public int Ei, Ci;
        public List<(int tick, bool accent)> Clicks = new();
        public List<int> ClickTicks = new();
        public int[] EventTicks { get; private set; } = Array.Empty<int>();
        int[] _latestEnds = Array.Empty<int>();
        public List<(double tick, bool accent)> Pre = new();
        public int Pi;
        public bool HasSync; public double SyncPos, SyncTime, SyncTps;     // [tick, seconds, ticks/sec]
        public int PassId;
        public double FreeBpm; public int FreePerBar = 4; public double FreeNext; public int FreeCount;
        long _lastUsec;
        double pausedAt;
        double _lastVp = -1.0, countInTarget;
        double _releasePos, _releaseLead;

        public static double NowS() => Time.GetTicksUsec() / 1e6;

        public void SetSong(SSong s) { Song = s; Track = null; Playing = false; }

        public void SetTrack(STrack td)
        {
            Track = td;
            ReindexEvents();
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

        public void ReindexEvents()
        {
            EventTicks = Track.Events.Select(e => e.Tick).ToArray();
            // Durations can overlap. Prefix maxima let the renderer find tails across
            // bar boundaries without scanning the entire track each frame.
            _latestEnds = new int[Track.Events.Count];
            int end = int.MinValue;
            for (int i = 0; i < Track.Events.Count; i++)
            {
                var ev = Track.Events[i];
                _latestEnds[i] = end = Math.Max(end, ev.Tick + Math.Max(0, ev.Dur));
            }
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
        public int FirstStillSounding(double tick) => BisectLeft(_latestEnds, tick);

        public void SeekTick(double tick)
        {
            if (Track == null) return;
            int lo = Track.Measures[0].Start;
            Pos = Math.Clamp(tick, lo, Track.EndTick - 1);
            Ei = BisectLeft(EventTicks, Pos - 1);
            Ci = BisectLeft(ClickTicks, Pos);
            pausedAt = 0;
            _lastVp = -1;
            _releaseLead = 0;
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
            if (Finished || (HasLoop && !Waiting && (Pos < Loop.a || Pos >= Loop.b) && Pre.Count == 0))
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
            // Start the transition where the highway actually stopped. The
            // previous transition can still be in flight on a fast passage.
            double from = LearnPosition();
            _releaseLead = 0;
            if (!Holding && CurrentEvent() is SEvent target && SyncTps > 0)
            {
                int boundary = HasLoop ? Loop.b : Track.EndTick;
                int gap = NextTargetTick() - target.Tick;
                // Analysis finishes after the attack. Rewinding the backing clock
                // by that delay on every note causes repeated audible seeks.
                double maxLead = SyncTps * LearnWindow;
                if (Song.HasAudio) maxLead = Math.Max(maxLead, gap * .5);
                // Leave room for the next attack and smooth out the visual lead
                // before the end of the pass.
                maxLead = Math.Min(maxLead, (boundary - from) / 5);
                double limit = Math.Min(from + maxLead, target.Tick + .8 * gap);
                Pos = SyncPos = _releasePos = Math.Max(target.Tick, Math.Min(Pos, limit));
                _releaseLead = _releasePos - from;
            }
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

        // A confirmed attack must not reveal the entire analysis delay in
        // one frame. Recover it at up to 1.375x, with normal speed at both ends.
        public double LearnPosition()
        {
            double p = Pos;
            if (_releaseLead > 0)
            {
                double u = Math.Clamp((Pos - _releasePos) / (4 * _releaseLead), 0, 1);
                p -= _releaseLead * (1 - u * u * (3 - 2 * u));
            }
            if (Waiting && CurrentEvent() is SEvent target) p = Math.Min(p, target.Tick);
            return p;
        }

        /// <summary>Position to draw, compensating for the audio output buffer.</summary>
        public double VisualPos(double outLatency)
        {
            double p = Pos;
            if (Playing && !Holding && HasSync)
            {
                p -= Math.Min(outLatency, .3) * SyncTps;
                if (HasLoop) p = Math.Min(p, Loop.b);
                else if (Track != null) p = Math.Min(p, Track.EndTick);
            }
            if (WaitMode) p = Math.Min(p, LearnPosition());
            // Immediately after a hold the output buffer can still point before
            // the target. Seeks and loops explicitly reset the visual position.
            if (Playing && HasSync && _lastVp >= 0 && p < _lastVp &&
                (WaitMode || _lastVp - p < .05 * SyncTps)) p = _lastVp;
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
                if (WaitMode && ev.Scored)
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
