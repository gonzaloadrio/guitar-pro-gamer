using System;
using System.Collections.Generic;
using System.Threading;
using Godot;

namespace GuitarProGamer
{
    /// <summary>Sound of the guide note and the metronome: samples generated at startup and played with a set of voices.</summary>
    public partial class SynthBank : Node
    {
        const int Mix = 48000, MidiMin = 28, MidiMax = 90;
        readonly Dictionary<int, AudioStreamWav> _notes = new();
        AudioStreamWav _clickHi, _clickLo;
        readonly List<AudioStreamPlayer> _voices = new(), _clickers = new();
        int _next;
        Thread _thread;
        readonly object _lock = new();
        public double VolumeDb = -9.0, ClickDb = -4.0;

        static AudioStreamWav Wav(byte[] data) => new()
        {
            Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = Mix, Stereo = false, Data = data
        };

        static byte[] MakeNoteData(int midi)
        {
            double f = Chords.MidiFreq(midi);
            int n = (int)(Mix * 1.6);
            var d = new byte[n * 2];
            for (int i = 0; i < n; i++)
            {
                double t = (double)i / Mix;
                double env = Math.Min(1.0, t * 400.0) * Math.Exp(-t * 2.6);
                double s = env * (Math.Sin(2 * Math.PI * f * t) + 0.45 * Math.Sin(2.0 * 2 * Math.PI * f * t) + 0.2 * Math.Sin(3.0 * 2 * Math.PI * f * t)) * 0.22;
                short v = (short)(Math.Clamp(s, -1.0, 1.0) * 32000.0);
                d[i * 2] = (byte)(v & 0xFF); d[i * 2 + 1] = (byte)((v >> 8) & 0xFF);
            }
            return d;
        }

        static AudioStreamWav MakeClick(bool accent)
        {
            double f = accent ? 1600.0 : 1000.0, a = accent ? 0.5 : 0.32;
            int n = (int)(Mix * 0.04);
            var d = new byte[n * 2];
            for (int i = 0; i < n; i++)
            {
                double t = (double)i / Mix;
                short v = (short)(a * Math.Sin(2 * Math.PI * f * t) * Math.Exp(-t * 150.0) * 32000.0);
                d[i * 2] = (byte)(v & 0xFF); d[i * 2 + 1] = (byte)((v >> 8) & 0xFF);
            }
            return Wav(d);
        }

        public override void _Ready()
        {
            _clickHi = MakeClick(true);
            _clickLo = MakeClick(false);
            for (int i = 0; i < 14; i++) _voices.Add(NewPlayer());
            for (int i = 0; i < 4; i++) _clickers.Add(NewPlayer());
            _thread = new Thread(Pregen) { IsBackground = true };
            _thread.Start();
        }

        AudioStreamPlayer NewPlayer()
        {
            var pl = new AudioStreamPlayer { Bus = "Click" };
            AddChild(pl);
            return pl;
        }

        void Pregen()
        {
            for (int m = 40; m < 85; m++)
            {
                var data = MakeNoteData(m);
                lock (_lock) _notes[m] = null;           // reserve; the resource is created on the main thread when needed
                lock (_lock) _pending[m] = data;
            }
        }

        readonly Dictionary<int, byte[]> _pending = new();

        AudioStreamWav NoteStream(int midi)
        {
            midi = Math.Clamp(midi, MidiMin, MidiMax);
            AudioStreamWav w;
            byte[] data = null;
            lock (_lock)
            {
                _notes.TryGetValue(midi, out w);
                if (w == null) _pending.Remove(midi, out data);
            }
            if (w != null) return w;
            w = Wav(data ?? MakeNoteData(midi));
            lock (_lock) _notes[midi] = w;
            return w;
        }

        public void Note(int midi, double delay = 0.0)
        {
            var pl = _voices[_next];
            _next = (_next + 1) % _voices.Count;
            pl.Stream = NoteStream(midi);
            pl.VolumeDb = (float)VolumeDb;
            if (delay > 0.0) GetTree().CreateTimer(delay).Timeout += () => pl.Play();
            else pl.Play();
        }

        static double VolDb(double v) => v <= 0.001 ? -80.0 : 20.0 * Math.Log10(v / 0.7);
        /// <summary>Volumes 0–1 (0.7 = the usual level).</summary>
        public void SetGuideVolume(double v) => VolumeDb = -9.0 + VolDb(v);
        public void SetClickVolume(double v) => ClickDb = -4.0 + VolDb(v);

        public void Click(bool accent)
        {
            foreach (var pl in _clickers)
            {
                if (!pl.Playing)
                {
                    pl.Stream = accent ? _clickHi : _clickLo; pl.VolumeDb = (float)ClickDb; pl.Play();
                    return;
                }
            }
            var p0 = _clickers[0];
            p0.Stream = accent ? _clickHi : _clickLo; p0.VolumeDb = (float)ClickDb; p0.Play();
        }

        public void PlayEvent(SEvent ev)
        {
            foreach (var n in ev.Playable()) Note(n.Midi);
        }

        public override void _ExitTree() { _thread?.Join(200); }
    }
}
