using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Godot;

namespace GuitarProGamer
{
    /// <summary>Game judging: detects what you play (Learn, Challenge and free play), scores it and records each pass.</summary>
    public class GameJudge
    {
        readonly Main app;
        AudioEngine Eng => app.Eng;
        SongPlayer Player => app.Player;
        GameSession Sess => app.Sess;
        Analyzer Ana => app.Ana;

        double lastOnset, lastOnsetLatency, waitRejected = -1.0;
        readonly AttackDetector _attacks = new();
        readonly List<double> _newAttacks = new();
        float[] _scanBuf = new float[4096];
        float[] _freeRmsBuf = new float[4096];
        long _scannedFrames;
        WaitJob waitJob;
        // Soft: a note that needs no pick (hammer-on, slide target…), judged by pitch alone.
        class WaitJob { public int Idx; public double Onset, Latency, NextPoll; public bool Single, Soft, Pending; public List<SNote> Notes; public BendListen Listen; }
        class Onset { public int Idx; public double Dt, Eval, Until; public bool Sent, Waiting, Soft; public BendListen Listen = new(); }
        double softRetry;
        readonly List<Onset> onsets = new();
        readonly HashSet<int> claimed = new();
        int missPtr;
        public bool WasPlaying;
        int startTick;
        bool slowed;
        double previewUntil;
        public void Preview(SEvent ev)
        {
            // Avoid counting the reference note picked up through the speakers.
            waitJob = null; lastOnset = 0;
            previewUntil = SongPlayer.NowS() + 0.6;
            app.Synth.PlayEvent(ev);
        }
        bool TuningAdapted => app.Shown != null && app.Songs?.BaseTrack != null && !app.Shown.Tuning.SequenceEqual(app.Songs.BaseTrack.Tuning);
        public bool IsRanked => !TuningAdapted && GameSession.Ranked(app.Mode, Player.HasLoop,
            startTick > (Player.Track?.Measures[0].Start ?? 0), Cfg.GetI("easy", 0), slowed ? 0 : Player.Speed);
        public void SpeedChanged() { if (Player.Speed < 1 && (Player.Playing || Sess.Results.Count > 0)) slowed = true; }

        public void SkipTarget()
        {
            if (!Player.WaitMode || !Player.Waiting) return;
            waitJob = null;
            lastOnset = 0;
            Sess.BannerUntil = 0;
            Sess.Add(Player.Ei, "miss");
            Player.Release();
        }
        // ---- guitar with the song stopped: if you play what is on screen (notes or chords), it is celebrated
        double freePrev, freeOnset, freeT0, freeCool;
        public class FreeJob { public string Id; public int Idx; public bool Single, Ok, Done; public List<SNote> Notes; }
        public List<FreeJob> FreeJobs = new();

        public GameJudge(Main a) { app = a; }

        public void ResetRun()
        {
            Sess.Reset();
            FreeJobs.Clear();
            startTick = (int)Math.Ceiling(Player.Pos);
            slowed = false; previewUntil = 0;
            lastOnset = 0;
            onsets.Clear(); claimed.Clear();
            missPtr = Math.Max(Player.Ei, 0);
            _scannedFrames = Eng.FramesIn;
            _attacks.Reset();
            waitRejected = -1;
            waitJob = null;
            app.Game?.UpdateHud();
        }

        double Comp() => Eng.OutputLatency() + Cfg.GetD("latency_ms", 30) / 1000.0;

        void Score(int idx, string grade, double? dt = null, double? cents = null, List<int> extras = null)
        {
            if (app.Shown == null || idx < 0 || idx >= app.Shown.Events.Count) return;
            Sess.Add(idx, grade, dt, cents, extras);
        }

        List<(int s, int midi)> UnplayedFor(List<SNote> notes)
        {
            var o = new List<(int, int)>();
            if (app.Shown == null || notes.Count < 3) return o;
            var played = notes.Select(n => n.String).ToHashSet();
            for (int st = 1; st <= app.Shown.Tuning.Count; st++)
                if (!played.Contains(st)) o.Add((st, app.Shown.Tuning[st - 1]));
            return o;
        }

        /// <summary>Cents off the target (any neighbouring octave). With a bend the target is the bent pitch.</summary>
        internal static double CentsVs(double f, double target, double bend = 0, double detune = 0)
        {
            if (detune != 0)
            {
                // the guitar may be tuned to the recording or to A = 440: take whichever is closer
                double standard = CentsVs(f, target, bend), tuned = CentsVs(f, target * Math.Pow(2.0, detune / 1200.0), bend);
                return Math.Abs(tuned) < Math.Abs(standard) ? tuned : standard;
            }
            double best = 1e9;
            target *= Math.Pow(2.0, bend / 12.0);
            foreach (int k in new[] { -1, 0, 1 })
            {
                double c = 1200.0 * Math.Log(f * Math.Pow(2.0, k) / target) / Math.Log(2.0);
                if (Math.Abs(c) < Math.Abs(best)) best = c;
            }
            return best;
        }

        double Detune => app.Song?.CentOffset ?? 0;

        void SubmitListen(string id, List<SNote> notes)
        {
            double rate = Eng.MixRate();
            if (notes.Count == 1)
            {
                var (buf, len) = Eng.RentSnapshotWindow("in", 4096);
                Ana.Submit(new AnalysisJob { Id = id, Kind = "pitch", X = buf, Length = len, Pooled = true, Fs = rate, Gate = GateAn() });
            }
            else
            {
                var (buf, len) = Eng.RentSnapshotWindow("in", 8192);
                Ana.Submit(new AnalysisJob
                {
                    Id = id, Kind = "chord", X = buf, Length = len, Pooled = true, Fs = rate, Gate = GateAn(),
                    Freqs = notes.Select(n => Chords.MidiFreq(n.Target) * Math.Pow(2.0, n.Bend / 12.0)).ToList(),
                    Midis = notes.Select(n => n.Target + (int)Math.Round(n.Bend)).ToList(), Unplayed = UnplayedFor(notes)
                });
            }
        }

        /// <summary>Minimum input signal to count an attack as good (noise gate): anything below is string noise.</summary>
        public double Gate()
        {
            double db = Cfg.GetD("gate_db2", -70.0);
            if (db <= -70.0) return 0.004;      // filter off: only the usual minimum floor
            return Math.Pow(10.0, db / 20.0);
        }

        /// <summary>Value sent to the analyzer (0 = no filter).</summary>
        public double GateAn() => Cfg.GetD("gate_db2", -70.0) <= -70.0 ? 0.0 : Gate();

        public static double DbLevel(double rms) => Math.Clamp((20.0 * Math.Log10(Math.Max(rms, 1e-6)) + 70.0) / 60.0, 0.0, 1.0);

        static double Rms(ReadOnlySpan<float> x)
        {
            double sq = 0;
            foreach (var v in x) sq += v * v;
            return Math.Sqrt(sq / Math.Max(x.Length, 1));
        }

        public List<int> FreeCandidates()
        {
            var tr = Player.Track;
            var o = new List<int>();
            var seen = new HashSet<string>();
            var ets = Player.EventTicks;
            double hi = Player.Pos + app.Game.HorizonTicks;
            int i = SongPlayer.BisectLeft(ets, Player.Pos - 60.0);
            while (i < ets.Length && ets[i] <= hi && o.Count < 6)
            {
                var notes = tr.Events[i].Playable();
                if (notes.Count > 0)
                {
                    string key = string.Join(",", notes.Select(n => n.String * 100 + n.Fret));
                    if (seen.Add(key)) o.Add(i);
                }
                i++;
            }
            return o;
        }

        public void CheckFree()
        {
            double now = SongPlayer.NowS();
            int want = Eng.WindowSize(1024);
            if (_freeRmsBuf.Length < want) _freeRmsBuf = new float[want];
            int got = Eng.CopySnapshot("in", _freeRmsBuf, want);
            double rms = Rms(_freeRmsBuf.AsSpan(0, got));
            if (rms > Gate() && rms > 1.5 * Math.Max(freePrev, 0.004) && now > freeCool) freeOnset = now;
            freePrev = rms;
            if (FreeJobs.Count == 0)
            {
                if (freeOnset > 0.0 && now - freeOnset >= 0.18)
                {
                    freeOnset = 0.0;
                    var tr = Player.Track;
                    foreach (int idx in FreeCandidates())
                    {
                        var notes = tr.Events[idx].Playable();
                        string id = $"free_{idx}";
                        SubmitListen(id, notes);
                        FreeJobs.Add(new FreeJob { Id = id, Idx = idx, Single = notes.Count == 1, Notes = notes });
                    }
                    freeT0 = now;
                }
                return;
            }
            bool allDone = true;
            foreach (var j in FreeJobs)
            {
                if (j.Done) continue;
                var r = Ana.Take(j.Id);
                if (r == null) { allDone = false; continue; }
                j.Done = true;
                if (j.Single) j.Ok = r.F > 0.0 && Math.Abs(CentsVs(r.F, Chords.MidiFreq(j.Notes[0].Target), j.Notes[0].Bend, Detune)) <= Math.Min(35.0, BendListen.Tolerance(j.Notes[0].Bend));
                else j.Ok = r.Ok && r.Extras.Count == 0;
            }
            if (allDone || now - freeT0 > 1.5)
            {
                FreeJob best = null;
                foreach (var j in FreeJobs)
                    if (j.Ok && (best == null || j.Notes.Count > best.Notes.Count)) best = j;
                FreeJobs = new();
                if (best != null) { freeCool = now + 0.25; CelebrateFree(best.Idx); }
            }
        }

        void CelebrateFree(int idx)
        {
            var ev = Player.Track.Events[idx];
            double t = Time.GetTicksMsec() / 1000.0;
            Sess.Fx.Add(new FxEvent { Restart = true, T = t });
            Sess.Fx.Add(new FxEvent { Idx = idx, Grade = "perfect", T = t, Free = true });
            app.Game.CelebrateChord(idx);
            var pl = ev.Playable();
            string shownName = ev.Chord != "" && pl.Count > 1 ? ev.Chord : (pl.Count == 1 ? Chords.NoteName(pl[0].Target) : "");
            string banner = I18n.T("Correct!");
            if (shownName != "") banner = I18n.F(pl.Count > 1 ? "Chord %s correct!" : "Note %s correct!", shownName);
            Sess.BannerText = banner; Sess.BannerUntil = t + 1.4;
        }

        public void CheckLearnDeadline()
        {
            // An attack inside the window gets time for pitch/chord analysis, even at its last instant.
            double onset = waitJob?.Onset ?? lastOnset;
            double onsetLatency = waitJob?.Latency ?? lastOnsetLatency;
            double analysisUntil = 0;
            double offset = onset - onsetLatency - Player.ArmedTime;
            if (onset > 0 && onset != waitRejected && offset >= -SongPlayer.LearnWindow && offset <= Player.LateWindow)
            {
                double extra = .30;
                if (Player.CurrentEvent() is SEvent target)
                {
                    var pl = target.Playable();
                    if (BendListen.Bends(pl)) extra = BendWindow + .25;
                    else if (pl.Count > 1) extra = ChordWindow + .10;
                }
                analysisUntil = onset + extra;
            }
            Player.CheckDeadline(SongPlayer.NowS(), Comp(), analysisUntil);
        }

        List<double> ScanAttacks(double now)
        {
            _newAttacks.Clear();
            double rate = Eng.MixRate();
            int hop = (int)Math.Round(rate * AttackDetector.BlockSeconds);
            long end = Eng.FramesIn;
            long unread = end - _scannedFrames;
            if (unread < 0 || unread > 24 * hop)
            {
                // A restart or pause invalidates pending attacks. Rebuild the
                // envelope from recent input without scoring an old pluck.
                _attacks.Reset();
                unread = Math.Min(end, 24 * hop);
            }
            if (unread < hop) return _newAttacks;
            if (_scanBuf.Length < unread) _scanBuf = new float[unread];
            int got = Eng.CopySnapshot("in", _scanBuf, (int)unread);
            _scannedFrames = end - got;
            double gate = Gate();
            for (int offset = 0; offset + hop <= got; offset += hop)
            {
                _scannedFrames += hop;
                if (!_attacks.Push(_scanBuf.AsSpan(offset, hop), gate)) continue;
                double age = (end - _scannedFrames + hop * .5) / rate;
                if (age <= .10) _newAttacks.Add(now - age);
            }
            return _newAttacks;
        }

        public void CheckWait()
        {
            double now = SongPlayer.NowS();
            foreach (double attack in ScanAttacks(now))
            {
                if (attack < previewUntil) continue;
                // The queue may change during pitch analysis or a long bend.
                lastOnset = attack;
                lastOnsetLatency = Comp();
            }
            if (now < previewUntil) return;
            if (!Player.Waiting || Player.Track == null) { waitJob = null; return; }
            var ev = Player.CurrentEvent();
            if (ev == null) return;
            var notes = ev.Playable();
            if (waitJob == null)
            {
                // no pick to wait for: keep listening until the pitch shows up
                double latency = Comp();
                if (ev.NoPick && now - Player.ArmedTime > latency + .12 && now - softRetry > .08 && !(lastOnset > 0 && now - lastOnset < .25))
                {
                    softRetry = now;
                    SubmitListen("wait", notes);
                    waitJob = new WaitJob { Idx = Player.Ei, Onset = Player.ArmedTime + latency, Latency = latency, Single = notes.Count == 1, Soft = true, Pending = true, Notes = notes,
                        Listen = new BendListen { Detune = Detune, Until = BendListen.Bends(notes) ? now + BendWindow : 0 } };
                    return;
                }
                double settle = notes.Count > 1 ? 0.14 : 0.10;
                if (lastOnset > 0 && lastOnset - lastOnsetLatency >= Player.ArmedTime - SongPlayer.LearnWindow && now - lastOnset > settle && now - lastOnset < 1.5 && lastOnset != waitRejected)
                {
                    SubmitListen("wait", notes);
                    double until = BendListen.Bends(notes) ? lastOnset + BendWindow : notes.Count > 1 ? lastOnset + ChordWindow : 0;
                    waitJob = new WaitJob { Idx = Player.Ei, Onset = lastOnset, Latency = lastOnsetLatency, Single = notes.Count == 1, Pending = true, NextPoll = now + 0.04, Notes = notes,
                        Listen = new BendListen { Detune = Detune, Until = until } };
                }
                return;
            }
            var job = waitJob;
            if (job.Idx != Player.Ei || !Player.Waiting) { waitJob = null; return; }
            if (!job.Pending)
            {
                if (now >= job.NextPoll) { SubmitListen("wait", job.Notes); job.Pending = true; }
                return;
            }
            var r = Ana.Take("wait");
            if (r == null) return;
            job.Pending = false;
            if (!job.Listen.Feed(r, job.Notes, now))
            {
                job.NextPoll = now + 0.04;
                return;
            }    // still bending or waiting for the chord strum to settle
            waitJob = null;
            bool ok = job.Listen.Ok;
            double? cents = job.Listen.Cents;
            var extras = job.Listen.Extras;
            if (ok)
            {
                string grade = "perfect";
                if (cents != null)
                {
                    grade = GameSession.TierCents(cents.Value);
                    if (grade == "") grade = "ok";
                }
                Sess.BannerUntil = 0;
                double? offsetMs = job.Soft ? null : (job.Onset - job.Latency - Player.ArmedTime) * 1000;
                Score(job.Idx, grade, offsetMs, cents, extras);
                Player.Release();
                if (lastOnset == job.Onset) lastOnset = 0.0;
            }
            else if (!job.Soft)
            {
                waitRejected = job.Onset;
                // Give immediate feedback without scoring a miss while Learn waits for a retry.
                Sess.Retry(job.Idx, now);
                double heard = job.Listen.Hz;
                Sess.BannerText = !job.Single ? I18n.T("Check the open strings") :
                    heard > 0 ? I18n.F("Heard %s · try %s", Chords.MidiName((int)Math.Round(69 + 12 * Math.Log2(heard / 440))), Chords.MidiName(notes[0].Target)) :
                    I18n.T("Play one string clearly");
                Sess.BannerUntil = now + 2.0;
                if (job.Single && notes[0].Fret == 0 && notes[0].Bend == 0 && cents >= 75)
                {
                    var live = app.Live.State;
                    bool fretted = live.Active && live.Markers.Count == 1 &&
                        live.Markers[0].String == notes[0].String && live.Markers[0].Fret > 0;
                    Sess.BannerText = I18n.F(fretted ? "Release the fret and play string %d open" :
                        "Play: string %d open", notes[0].String);
                }
                else if (cents != null && Math.Abs(cents.Value) <= 100.0)
                {
                    Sess.BannerText = I18n.F("Out of tune: %s (%+d cents)", I18n.T(cents > 0 ? "sharp" : "flat"), (int)Math.Round(cents.Value));
                    Sess.BannerUntil = SongPlayer.NowS() + 1.2;
                }
                if (BendListen.Bends(notes)) BendReminder(notes);
            }
        }

        const double BendWindow = 0.9;      // seconds to get the string up to pitch
        const double ChordWindow = 0.55;    // seconds for a strummed chord to settle and ring cleanly

        void BendReminder(List<SNote> notes)
        {
            var bent = notes.First(n => n.Bend > 0);
            Sess.BannerText = I18n.F("Bend the string: %s", Highway3D.BendLabel(bent.Bend));
            Sess.BannerUntil = SongPlayer.NowS() + 1.5;
        }

        double TickAt(double t)
        {
            double raw = Player.SyncPos + (t - Player.SyncTime) * Player.SyncTps;
            if (Player.HasLoop)
            {
                double lo = Player.Loop.a, hi = Player.Loop.b;
                if (raw < lo && Player.SyncPos >= lo) raw += hi - lo;
                else if (raw >= hi) raw -= hi - lo;
            }
            return raw;
        }

        public void CheckChallenge()
        {
            if (!Player.HasSync || Player.Track == null || Player.Pi < Player.Pre.Count) return;
            SpeedChanged();
            var tr = Player.Track;
            double now = SongPlayer.NowS();
            double tps = Player.SyncTps;
            var ets = Player.EventTicks;
            double latency = Comp();
            double winT = 0.2 * tps;
            double loopLen = Player.HasLoop ? Player.Loop.b - Player.Loop.a : 0.0;
            foreach (double tf in ScanAttacks(now))
            {
                double raw = TickAt(tf - latency);
                (int idx, double d)? best = null;
                var offs = loopLen > 0.0 ? new[] { 0.0, loopLen, -loopLen } : new[] { 0.0 };
                foreach (double off in offs)
                {
                    double r_ = raw + off;
                    int a = SongPlayer.BisectLeft(ets, r_ - winT), b = SongPlayer.BisectLeft(ets, r_ + winT + 1.0);
                    for (int idx = a; idx < b; idx++)
                    {
                        if (ets[idx] < startTick || claimed.Contains(idx) || Sess.Results.ContainsKey(idx) || !tr.Events[idx].Scored) continue;
                        if (Player.HasLoop && !(Player.Loop.a <= ets[idx] && ets[idx] < Player.Loop.b)) continue;
                        double d = r_ - ets[idx];
                        if (best == null || Math.Abs(d) < Math.Abs(best.Value.d)) best = (idx, d);
                    }
                }
                if (best != null)
                {
                    int bi = best.Value.idx;
                    claimed.Add(bi);
                    var played = tr.Events[bi].Playable();
                    foreach (var earlier in onsets) earlier.Listen.Until = Math.Min(earlier.Listen.Until, tf);    // a new pluck ends the bend
                    var onset = new Onset { Idx = bi, Dt = best.Value.d / tps * 1000.0, Eval = tf + (played.Count > 1 ? 0.14 : 0.10), Listen = new BendListen { Detune = Detune } };
                    if (BendListen.Bends(played)) onset.Listen.Until = tf + Math.Clamp(tr.Events[bi].Dur / tps, 0.35, BendWindow);
                    else if (played.Count > 1) onset.Listen.Until = tf + Math.Clamp(tr.Events[bi].Dur / tps, 0.30, 0.42);
                    onsets.Add(onset);
                }
            }
            // Keep the deadline and no-pick notes on this pass. At loop start,
            // wrapping the compensated clock would expire most of the new pass.
            double heard = Player.SyncPos + (now - Player.SyncTime - latency) * tps;
            for (int i = SongPlayer.BisectLeft(ets, heard - .5 * tps); i < ets.Length && ets[i] + .12 * tps <= heard; i++)
            {
                var ev = tr.Events[i];
                if (ets[i] < startTick || !ev.NoPick || !ev.Scored || claimed.Contains(i) || Sess.Results.ContainsKey(i)) continue;
                if (Player.HasLoop && !(Player.Loop.a <= ets[i] && ets[i] < Player.Loop.b)) continue;
                claimed.Add(i);
                var soft = new Onset { Idx = i, Soft = true, Eval = now, Until = now + Math.Clamp(ev.Dur / tps, 0.2, 0.6), Listen = new BendListen { Detune = Detune } };
                if (BendListen.Bends(ev.Playable())) soft.Listen.Until = now + Math.Clamp(ev.Dur / tps, 0.35, BendWindow);
                onsets.Add(soft);
            }
            foreach (var o in onsets.ToList())
            {
                string id = $"challenge_{o.Idx}";
                var notes = tr.Events[o.Idx].Playable();
                if (!o.Sent)
                {
                    if (now >= o.Eval) { SubmitListen(id, notes); o.Sent = true; }
                    continue;
                }
                var r = Ana.Take(id);
                if (r == null) continue;
                if (!o.Listen.Feed(r, notes, now)) { o.Sent = false; o.Eval = now + 0.04; continue; }    // still bending or settling
                if (o.Soft && !o.Listen.Ok && now < o.Until) { o.Sent = false; o.Eval = now + 0.04; continue; }
                onsets.Remove(o);
                double? cents = o.Listen.Cents;
                string ptier = "";
                bool bends = BendListen.Bends(notes);
                if (notes.Count == 1)
                {
                    if (cents != null && (!bends || o.Listen.Ok)) ptier = GameSession.TierCents(cents.Value);
                }
                else if (o.Listen.Ok) ptier = "perfect";
                if (bends && !o.Listen.Ok) BendReminder(notes);
                if (o.Soft) Score(o.Idx, ptier != "" ? ptier : o.Listen.Ok ? "ok" : "miss", null, cents, o.Listen.Extras);
                else Score(o.Idx, GameSession.Worst(GameSession.TierTiming(o.Dt), ptier), o.Dt, cents, o.Listen.Extras);
            }
            double lim = heard - winT;
            while (missPtr < tr.Events.Count && tr.Events[missPtr].Tick < lim)
            {
                int i2 = missPtr++;
                // notes without a pick are graded by the listening above, which runs a little later
                if (!Sess.Results.ContainsKey(i2) && !claimed.Contains(i2) && tr.Events[i2].Scored && !tr.Events[i2].NoPick) Score(i2, "miss");
            }
        }

        public void FinalizePass()
        {
            var tr = Player.Track;
            double now = Time.GetTicksMsec() / 1000.0;
            if (tr == null) return;
            int lo = Math.Max(startTick, Player.HasLoop ? Player.Loop.a : tr.Measures[0].Start);
            int hi = Player.HasLoop ? Player.Loop.b : tr.EndTick;
            var idxs = new List<int>();
            for (int i = 0; i < tr.Events.Count; i++)
            {
                var e = tr.Events[i];
                if (e.Tick >= lo && e.Tick < hi && e.Scored) idxs.Add(i);
            }
            if (app.Mode != 0 && idxs.Count > 0)
            {
                foreach (int i in idxs) if (!Sess.Results.ContainsKey(i)) Score(i, "miss");
                bool allMiss = idxs.All(i => Sess.Results[i].Grade == "miss");
                if (allMiss && !Player.WaitMode) { Sess.BannerText = I18n.T("Pass without playing a single note: it doesn't count"); Sess.BannerUntil = now + 3.0; }
                else RecordPass(tr, idxs, now);
            }
            Sess.NewPass();
            if (Player.HasLoop) { startTick = Player.Loop.a; lo = startTick; }
            lastOnset = 0; waitJob = null;
            onsets.Clear(); claimed.Clear();
            missPtr = SongPlayer.BisectLeft(Player.EventTicks, lo);
            app.Game?.UpdateHud();
        }

        void RecordPass(STrack tr, List<int> idxs, double now)
        {
            bool learning = Player.WaitMode, ranked = IsRanked;
            double acc = learning ? 100.0 * Sess.Completed / idxs.Count : Sess.Accuracy(idxs.Count);
            int stars = GameSession.StarsFor(acc);
            var e = Cfg.ProgEntry(app.ProgressKey, true);
            var meas = new Dictionary<int, (double sum, int n)>();
            foreach (int i in idxs)
            {
                int m = tr.Events[i].Measure;
                meas.TryGetValue(m, out var a);
                double weight = GameSession.Grades[Sess.Results[i].Grade].Weight;
                a.sum += learning ? (weight == 0 ? 0 : Sess.Retried.Contains(i) ? 0.5 : 1) : weight; a.n++;
                meas[m] = a;
            }
            var mo = e["measures"] as JsonObject ?? new JsonObject();
            e["measures"] = mo;
            // "measures" keeps the best score of each bar; "last_measures" the latest, so that a result screen
            // also shows the bars played in earlier passes or loops.
            var last = e["last_measures"] as JsonObject ?? new JsonObject();
            e["last_measures"] = last;
            foreach (var kv in meas)
            {
                int pct = (int)Math.Round(100.0 * kv.Value.sum / kv.Value.n);
                mo[kv.Key.ToString()] = Math.Max(Cfg.EI(mo, kv.Key.ToString()), pct);
                last[kv.Key.ToString()] = pct;
            }
            bool record = ranked && Sess.Score > Cfg.EI(e, "best_score");
            int prevAcc = Cfg.EI(e, "best_acc");
            e["plays"] = Cfg.EI(e, "plays") + 1;
            if (ranked)
            {
                e["best_score"] = Math.Max(Cfg.EI(e, "best_score"), Sess.Score);
                e["best_acc"] = Math.Max(Cfg.EI(e, "best_acc"), (int)Math.Round(acc));
                e["stars"] = Math.Max(Cfg.EI(e, "stars"), stars);
            }
            long xp0 = Cfg.Xp;
            Cfg.Xp = xp0 + Sess.Score;
            int l0 = Cfg.LevelOf(xp0).lvl, l1 = Cfg.LevelOf(xp0 + Sess.Score).lvl;
            var sum = new RunSummary { Learning = learning, Practice = !ranked, FirstTry = Sess.FirstTry, Completed = Sess.Completed, Total = idxs.Count, Acc = acc, Stars = stars, Score = Sess.Score, MaxCombo = Sess.MaxCombo, Counts = new(Sess.Counts), Record = record, LevelUp = l1 > l0 ? l1 : 0 };
            Sess.Summary = sum;
            Sess.SummaryUntil = now + 6.0;
            if (!Player.HasLoop)
            {
                foreach (var mm in tr.Measures)
                    sum.Meas.Add((mm.Number, Cfg.EI(last, mm.Number.ToString(), -1)));
                var lv = Cfg.LevelOf(xp0 + Sess.Score);
                sum.Full = true;
                sum.Title = app.Song?.Title ?? ""; sum.Artist = app.Song?.Artist ?? ""; sum.Track = app.Game?.CurrentTrackName ?? "";
                sum.PrevAcc = ranked ? prevAcc : 0; sum.XpBefore = xp0; sum.XpAfter = xp0 + Sess.Score; sum.Lvl = lv.lvl; sum.LvlLo = lv.lo; sum.LvlHi = lv.hi;
                Sess.SummaryUntil = 0.0;
                app.ShowResult(sum);
            }
            if (Cfg.GetB("auto_speed", false) && (learning ? 100.0 * Sess.FirstTry / idxs.Count : acc) >= 90.0 && app.SpeedPct < 100.0)
            {
                app.SpeedPct = Math.Min(100.0, app.SpeedPct + 5.0);
                Sess.BannerText = I18n.F("⚡ Mastered! Speed up to %d %%", (int)app.SpeedPct); Sess.BannerUntil = now + 4.0;
            }
            Cfg.SaveProgress();
            app.Game?.RefreshTimeline();
        }
    }
}
