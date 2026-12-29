using System;
using System.Collections.Generic;
using System.Threading;

namespace GuitarProGamer
{
    /// <summary>Zero-allocation real-time stereo guitar amp DSP mirroring AudioEngine's bus chain.</summary>
    public sealed class AmpDsp
    {
        const float LimCeiling = 0.8912509f; // -1 dBFS
        const float GateFloor = 0.0056234f;  // -45 dBFS
        const float DenormalFloor = 1e-20f;
        const float ReverbFixedGain = 0.015f;
        const float ReverbRoom = 0.55f;
        const float ReverbDamp = 0.55f;
        const int StereoSpread = 23;

        static readonly double[] EqFreqs = { 32.0, 100.0, 320.0, 1000.0, 3200.0, 10000.0 };
        static readonly int[] CombTunings = { 1116, 1188, 1277, 1356, 1422, 1491, 1557, 1617 };
        static readonly int[] AllpassTunings = { 556, 441, 341, 225 };

        readonly struct BiquadCoeffs
        {
            public readonly bool Active;
            public readonly float B0, B1, B2, A1, A2;

            public BiquadCoeffs(bool active, float b0, float b1, float b2, float a1, float a2)
            {
                Active = active;
                B0 = b0;
                B1 = b1;
                B2 = b2;
                A1 = a1;
                A2 = a2;
            }

            public static BiquadCoeffs Bypass => new(false, 1f, 0f, 0f, 0f, 0f);

            public static BiquadCoeffs HighPass(double sr, double freq, double q = 0.70710678)
            {
                double f = Math.Clamp(freq, 10.0, sr * 0.45);
                double w0 = 2.0 * Math.PI * f / sr;
                double cw = Math.Cos(w0), sw = Math.Sin(w0);
                double alpha = sw / (2.0 * q);
                double invA0 = 1.0 / (1.0 + alpha);
                return new BiquadCoeffs(
                    true,
                    (float)(((1.0 + cw) * 0.5) * invA0),
                    (float)(-(1.0 + cw) * invA0),
                    (float)(((1.0 + cw) * 0.5) * invA0),
                    (float)((-2.0 * cw) * invA0),
                    (float)((1.0 - alpha) * invA0));
            }

            public static BiquadCoeffs LowPass(double sr, double freq, double q = 0.70710678)
            {
                double f = Math.Clamp(freq, 200.0, sr * 0.45);
                double w0 = 2.0 * Math.PI * f / sr;
                double cw = Math.Cos(w0), sw = Math.Sin(w0);
                double alpha = sw / (2.0 * q);
                double invA0 = 1.0 / (1.0 + alpha);
                return new BiquadCoeffs(
                    true,
                    (float)(((1.0 - cw) * 0.5) * invA0),
                    (float)((1.0 - cw) * invA0),
                    (float)(((1.0 - cw) * 0.5) * invA0),
                    (float)((-2.0 * cw) * invA0),
                    (float)((1.0 - alpha) * invA0));
            }

            public static BiquadCoeffs PeakingEq(double sr, double freq, double gainDb, double q = 1.41)
            {
                if (Math.Abs(gainDb) < 0.05) return Bypass;
                double f = Math.Clamp(freq, 10.0, sr * 0.45);
                double a = Math.Pow(10.0, gainDb / 40.0);
                double w0 = 2.0 * Math.PI * f / sr;
                double cw = Math.Cos(w0), sw = Math.Sin(w0);
                double alpha = sw / (2.0 * q);
                double invA0 = 1.0 / (1.0 + alpha / a);
                return new BiquadCoeffs(
                    true,
                    (float)((1.0 + alpha * a) * invA0),
                    (float)((-2.0 * cw) * invA0),
                    (float)((1.0 - alpha * a) * invA0),
                    (float)((-2.0 * cw) * invA0),
                    (float)((1.0 - alpha / a) * invA0));
            }
        }

        struct BiquadState
        {
            public float Z1, Z2;

            public void Reset() { Z1 = 0f; Z2 = 0f; }

            public float Process(float x, in BiquadCoeffs c)
            {
                if (!c.Active) return x;
                float y = c.B0 * x + Z1;
                Z1 = c.B1 * x - c.A1 * y + Z2;
                Z2 = c.B2 * x - c.A2 * y;
                if (MathF.Abs(Z1) < DenormalFloor) Z1 = 0f;
                if (MathF.Abs(Z2) < DenormalFloor) Z2 = 0f;
                return y;
            }
        }

        sealed class Comb
        {
            readonly float[] _buf;
            int _idx;
            float _filterStore;

            public Comb(int size) { _buf = new float[Math.Max(size, 1)]; }

            public void Reset()
            {
                Array.Clear(_buf, 0, _buf.Length);
                _idx = 0;
                _filterStore = 0f;
            }

            public float Process(float input, float feedback, float damp1, float damp2)
            {
                float output = _buf[_idx];
                _filterStore = output * damp2 + _filterStore * damp1;
                if (MathF.Abs(_filterStore) < DenormalFloor) _filterStore = 0f;
                _buf[_idx] = input + _filterStore * feedback;
                if (++_idx >= _buf.Length) _idx = 0;
                return output;
            }
        }

        sealed class Allpass
        {
            readonly float[] _buf;
            int _idx;

            public Allpass(int size) { _buf = new float[Math.Max(size, 1)]; }

            public void Reset()
            {
                Array.Clear(_buf, 0, _buf.Length);
                _idx = 0;
            }

            public float Process(float input)
            {
                float bufOut = _buf[_idx];
                float output = -input + bufOut;
                float next = input + bufOut * 0.5f;
                if (MathF.Abs(next) < DenormalFloor) next = 0f;
                _buf[_idx] = next;
                if (++_idx >= _buf.Length) _idx = 0;
                return output;
            }
        }

        sealed class AmpParams
        {
            public readonly float TrimGain;
            public readonly float GateThr;
            public readonly bool DistEnabled;
            public readonly float DistPreGain;
            public readonly float DistDrive;
            public readonly float DistPostGain;
            public readonly float RevWet;
            public readonly float MasterGain;
            public readonly bool Muted;
            public readonly BiquadCoeffs Hp;
            public readonly BiquadCoeffs[] Eq;
            public readonly BiquadCoeffs Lp;

            public AmpParams(
                float trimGain, float gateThr,
                bool distEnabled, float distPreGain, float distDrive, float distPostGain,
                float revWet, float masterGain, bool muted,
                BiquadCoeffs hp, BiquadCoeffs[] eq, BiquadCoeffs lp)
            {
                TrimGain = trimGain;
                GateThr = gateThr;
                DistEnabled = distEnabled;
                DistPreGain = distPreGain;
                DistDrive = distDrive;
                DistPostGain = distPostGain;
                RevWet = revWet;
                MasterGain = masterGain;
                Muted = muted;
                Hp = hp;
                Eq = eq;
                Lp = lp;
            }

            public AmpParams WithMuted(bool muted) => new(
                TrimGain, GateThr, DistEnabled, DistPreGain, DistDrive, DistPostGain,
                RevWet, MasterGain, muted, Hp, Eq, Lp);
        }

        readonly object _paramLock = new();
        readonly Dictionary<string, double> _lastRaw = new();
        AmpParams _params;
        double _sampleRate = 48000.0;

        BiquadState _hpState;
        BiquadState[] _eqStates = new BiquadState[EqFreqs.Length];
        BiquadState _lpState;

        Comb[] _combL = Array.Empty<Comb>();
        Comb[] _combR = Array.Empty<Comb>();
        Allpass[] _allpassL = Array.Empty<Allpass>();
        Allpass[] _allpassR = Array.Empty<Allpass>();

        float _distLp;
        float _gateGain = 1f;
        int _gateHold;
        int _gateHoldSamples;
        float _gateAttackCoeff;
        float _gateReleaseCoeff;
        float _distHfCoeff;
        float _muteGain = 1f;
        float _muteStep = 0.005f;
        float _limGain = 1f;
        float _limReleaseCoeff;

        public AmpDsp()
        {
            foreach (var p in AudioEngine.Params) _lastRaw[p.key] = p.def;
            Prepare(48000.0);
        }

        public void Prepare(double sampleRate)
        {
            double sr = sampleRate > 8000.0 ? sampleRate : 48000.0;
            _sampleRate = sr;

            double scale = sr / 44100.0;
            _combL = new Comb[CombTunings.Length];
            _combR = new Comb[CombTunings.Length];
            for (int i = 0; i < CombTunings.Length; i++)
            {
                _combL[i] = new Comb((int)Math.Round(CombTunings[i] * scale));
                _combR[i] = new Comb((int)Math.Round((CombTunings[i] + StereoSpread) * scale));
            }
            _allpassL = new Allpass[AllpassTunings.Length];
            _allpassR = new Allpass[AllpassTunings.Length];
            for (int i = 0; i < AllpassTunings.Length; i++)
            {
                _allpassL[i] = new Allpass((int)Math.Round(AllpassTunings[i] * scale));
                _allpassR[i] = new Allpass((int)Math.Round((AllpassTunings[i] + StereoSpread) * scale));
            }

            _hpState.Reset();
            for (int i = 0; i < _eqStates.Length; i++) _eqStates[i].Reset();
            _lpState.Reset();
            _distLp = 0f;
            _gateGain = 1f;
            _gateHold = 0;
            _limGain = 1f;

            _gateHoldSamples = Math.Max(1, (int)Math.Round(0.120 * sr));
            _gateAttackCoeff = (float)(1.0 - Math.Exp(-1.0 / (0.0005 * sr)));
            _gateReleaseCoeff = (float)(1.0 - Math.Exp(-1.0 / (0.040 * sr)));
            _distHfCoeff = (float)(1.0 - Math.Exp(-2.0 * Math.PI * 2500.0 / sr));
            _muteStep = (float)(1.0 / Math.Max(1.0, 0.005 * sr));
            _limReleaseCoeff = (float)(1.0 - Math.Exp(-1.0 / (0.050 * sr)));

            bool mutedState;
            lock (_paramLock)
            {
                mutedState = _params?.Muted ?? false;
                _muteGain = mutedState ? 0f : 1f;
                Volatile.Write(ref _params, BuildParams(_lastRaw, mutedState, sr));
            }
            // Pre-JIT Process() before real-time ASIO callbacks start, then reset filter/reverb state.
            var z = new float[4];
            Process(z, z, 2, z, z, z.Length);
            _hpState.Reset();
            for (int i = 0; i < _eqStates.Length; i++) _eqStates[i].Reset();
            _lpState.Reset();
            for (int i = 0; i < _combL.Length; i++) { _combL[i].Reset(); _combR[i].Reset(); }
            for (int i = 0; i < _allpassL.Length; i++) { _allpassL[i].Reset(); _allpassR[i].Reset(); }
            _distLp = 0f;
            _gateGain = 1f;
            _gateHold = 0;
            _limGain = 1f;
            _muteGain = mutedState ? 0f : 1f;
        }

        public void SetParams(IReadOnlyDictionary<string, double> p, bool muted)
        {
            if (p == null) return;
            lock (_paramLock)
            {
                foreach (var kv in p) _lastRaw[kv.Key] = kv.Value;
                Volatile.Write(ref _params, BuildParams(_lastRaw, muted, _sampleRate));
            }
        }

        public void SetMuted(bool muted)
        {
            lock (_paramLock)
            {
                var cur = _params;
                if (cur == null) return;
                if (cur.Muted == muted) return;
                Volatile.Write(ref _params, cur.WithMuted(muted));
            }
        }

        static double Get(IReadOnlyDictionary<string, double> p, string key, double def)
            => p.TryGetValue(key, out double v) && double.IsFinite(v) ? v : def;

        static double Db(double v) => (v - 5.0) * 3.0;
        static double DbToLin(double db) => Math.Pow(10.0, db / 20.0);

        static AmpParams BuildParams(IReadOnlyDictionary<string, double> p, bool muted, double sr)
        {
            double input = Get(p, "input", 5.0);
            double gain = Get(p, "gain", 5.0);
            double bass = Get(p, "bass", 5.0);
            double mid = Get(p, "mid", 6.0);
            double treble = Get(p, "treble", 5.0);
            double presence = Get(p, "presence", 5.0);
            double reverb = Get(p, "reverb", 2.0);
            double gate = Get(p, "gate", 2.0);
            double master = Get(p, "master", 4.0);

            float trimGain = (float)DbToLin((input - 5.0) * 0.4 * 6.02);
            float gateThr = (float)(gate / 10.0 * 0.02 * 1.4);
            bool distEnabled = gain >= 1.5;
            float distPreGain = (float)DbToLin(Math.Clamp(20.0 * Math.Log10(1.0 + gain * gain * 0.35), 0.0, 40.0));
            float distDrive = (float)Math.Clamp(gain / 10.0, 0.0, 1.0);
            float distPostGain = (float)DbToLin(2.0 - gain * 0.25);

            var eq = new BiquadCoeffs[]
            {
                BiquadCoeffs.PeakingEq(sr, EqFreqs[0], Db(bass) * 0.5),
                BiquadCoeffs.PeakingEq(sr, EqFreqs[1], Db(bass)),
                BiquadCoeffs.PeakingEq(sr, EqFreqs[2], Db(mid) * 0.7),
                BiquadCoeffs.PeakingEq(sr, EqFreqs[3], Db(mid)),
                BiquadCoeffs.PeakingEq(sr, EqFreqs[4], Db(treble) + Db(presence) * 0.4),
                BiquadCoeffs.PeakingEq(sr, EqFreqs[5], Db(presence) * 0.8),
            };

            var hp = BiquadCoeffs.HighPass(sr, 90.0);
            var lp = BiquadCoeffs.LowPass(sr, 7000.0 - gain * 120.0);

            float revWet = (float)(Math.Clamp(reverb, 0.0, 10.0) / 10.0 * 0.45);
            double m = Math.Pow(master / 10.0, 2.0) * 1.2 * AudioEngine.LoudnessComp(gain);
            float masterGain = master > 0.0 ? (float)DbToLin(20.0 * Math.Log10(Math.Max(m, 0.0001)) + 12.0) : 0f;

            return new AmpParams(trimGain, gateThr, distEnabled, distPreGain, distDrive, distPostGain, revWet, masterGain, muted, hp, eq, lp);
        }

        public void Process(float[] inL, float[] inR, int inCount, float[] outL, float[] outR, int frames, VstRack vst = null, bool bypassBase = false)
        {
            if (frames <= 0 || outL == null) return;
            var prm = Volatile.Read(ref _params);
            if (prm == null) return;

            bool hasStereoOut = outR != null;
            bool hasStereoIn = inCount >= 2 && inR != null;
            float muteTarget = prm.Muted ? 0f : 1f;

            if (bypassBase)
            {
                for (int i = 0; i < frames; i++)
                {
                    float l = float.IsFinite(inL[i]) ? inL[i] : 0f;
                    float r = hasStereoIn ? (float.IsFinite(inR[i]) ? inR[i] : 0f) : l;
                    outL[i] = l;
                    if (hasStereoOut) outR[i] = r;
                }
            }
            else
            {
                float revFeedback = ReverbRoom * 0.28f + 0.7f;
                float revDamp1 = ReverbDamp * 0.4f;
                float revDamp2 = 1f - revDamp1;
                float revWet = prm.RevWet;
                bool runRev = revWet > 1e-4f && _combL.Length > 0;

                for (int i = 0; i < frames; i++)
                {
                    float x = hasStereoIn ? (inL[i] + inR[i]) * 0.5f : inL[i];
                    if (!float.IsFinite(x)) x = 0f;

                    // 1. 90 Hz high-pass
                    x = _hpState.Process(x, in prm.Hp);

                    // 2. Smooth noise gate + input trim
                    float gateTarget;
                    if (prm.GateThr <= 0f)
                    {
                        gateTarget = 1f;
                    }
                    else if (MathF.Abs(x) > prm.GateThr)
                    {
                        _gateHold = _gateHoldSamples;
                        gateTarget = 1f;
                    }
                    else if (_gateHold > 0)
                    {
                        _gateHold--;
                        gateTarget = 1f;
                    }
                    else
                    {
                        gateTarget = GateFloor;
                    }
                    float gCoeff = gateTarget > _gateGain ? _gateAttackCoeff : _gateReleaseCoeff;
                    _gateGain += gCoeff * (gateTarget - _gateGain);
                    if (MathF.Abs(_gateGain) < DenormalFloor) _gateGain = 0f;
                    x *= _gateGain * prm.TrimGain;

                    // 3. Atan overdrive with subtle HF split
                    if (prm.DistEnabled)
                    {
                        _distLp += _distHfCoeff * (x - _distLp);
                        if (MathF.Abs(_distLp) < DenormalFloor) _distLp = 0f;
                        float hf = x - _distLp;
                        float driven = MathF.Atan(x * prm.DistPreGain * (1f + prm.DistDrive * 4f)) * (2f / MathF.PI);
                        float hfMix = 0.12f * prm.DistDrive;
                        x = (driven * (1f - hfMix) + hf * hfMix) * prm.DistPostGain;
                    }

                    // 4. 6-band peaking EQ
                    for (int b = 0; b < 6; b++)
                        x = _eqStates[b].Process(x, in prm.Eq[b]);

                    // 5. Cabinet low-pass
                    x = _lpState.Process(x, in prm.Lp);

                    // 6. Stereo Freeverb
                    float l = x, r = x;
                    if (runRev)
                    {
                        float revIn = x * ReverbFixedGain;
                        float wetL = 0f, wetR = 0f;
                        for (int c = 0; c < _combL.Length; c++)
                        {
                            wetL += _combL[c].Process(revIn, revFeedback, revDamp1, revDamp2);
                            wetR += _combR[c].Process(revIn, revFeedback, revDamp1, revDamp2);
                        }
                        for (int a = 0; a < _allpassL.Length; a++)
                        {
                            wetL = _allpassL[a].Process(wetL);
                            wetR = _allpassR[a].Process(wetR);
                        }
                        l = x + wetL * revWet;
                        r = x + wetR * revWet;
                    }

                    l *= prm.MasterGain;
                    r *= prm.MasterGain;
                    outL[i] = float.IsFinite(l) ? l : 0f;
                    if (hasStereoOut) outR[i] = float.IsFinite(r) ? r : 0f;
                }
            }

            // Optional VST3 plugin chain (zero-allocation no-op when empty or bypassed)
            vst?.Process(outL, hasStereoOut ? outR : null, frames);

            // 7. Smooth 5 ms mute ramp + 8. Brickwall limiter at -1 dB (always protects output)
            for (int i = 0; i < frames; i++)
            {
                if (_muteGain < muteTarget) _muteGain = MathF.Min(_muteGain + _muteStep, muteTarget);
                else if (_muteGain > muteTarget) _muteGain = MathF.Max(_muteGain - _muteStep, muteTarget);

                float l = outL[i] * _muteGain;
                float r = hasStereoOut ? outR[i] * _muteGain : l;
                if (!float.IsFinite(l)) l = 0f;
                if (!float.IsFinite(r)) r = 0f;

                float absPeak = MathF.Max(MathF.Abs(l), MathF.Abs(r));
                float targetLim = absPeak > LimCeiling ? LimCeiling / absPeak : 1f;
                if (targetLim < _limGain) _limGain = targetLim;
                else _limGain += _limReleaseCoeff * (1f - _limGain);

                outL[i] = Math.Clamp(l * _limGain, -0.95f, 0.95f);
                if (hasStereoOut) outR[i] = Math.Clamp(r * _limGain, -0.95f, 0.95f);
            }
        }
    }
}
