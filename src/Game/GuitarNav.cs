using System;
using System.Collections.Generic;
using System.Linq;

namespace GuitarProGamer
{
    /// <summary>Moves through the menu with the guitar: 1st string (thin) = back/up, 6th string (thick) = forward/down,
    /// a strum of all the open strings = enter. It listens for an attack and compares the sound just before and just
    /// after it, so strings that are still ringing from the previous pluck do not count again.</summary>
    public class GuitarNav
    {
        public enum Move { None, Prev, Next, Enter }
        public event Action<Move> Moved;
        readonly Main app;
        double _slow, _lastOnset = -10, _due = -1, _quietUntil;
        Spectrum _pre;

        public GuitarNav(Main a) { app = a; }

        // Discard pending attacks when switching from performance to navigation.
        public void Arm(double now)
        {
            _due = -1; _quietUntil = now + 0.8;
        }

        public static void Navigate(Godot.Control surface, Move move)
        {
            var buttons = surface.FindChildren("*", "Button", true, false).OfType<Godot.Button>()
                .Where(b => b.IsVisibleInTree() && !b.Disabled && b.FocusMode == Godot.Control.FocusModeEnum.All).ToList();
            if (buttons.Count == 0) return;
            int i = buttons.FindIndex(b => b.HasFocus());
            if (move == Move.Enter)
            {
                if (i >= 0)
                {
                    if (buttons[i].ToggleMode) buttons[i].ButtonPressed = !buttons[i].ButtonPressed;
                    buttons[i].EmitSignal(Godot.BaseButton.SignalName.Pressed);
                }
            }
            else buttons[i < 0 ? 0 : (i + (move == Move.Next ? 1 : -1) + buttons.Count) % buttons.Count].GrabFocus();
        }

        static double Rms(float[] x) { double s = 0; foreach (var v in x) s += v * v; return Math.Sqrt(s / Math.Max(x.Length, 1)); }

        /// <summary>Called every frame while the menu is on screen.</summary>
        public void Update(double now)
        {
            var eng = app.Eng;
            if (!eng.Running) return;
            if (_due > 0 && now >= _due)
            {
                _due = -1;
                var post = Dsp.ComputeSpectrum(eng.SnapshotWindow("in", 8192), eng.MixRate());
                var m = Classify(_pre, post, app.Audio.GuitarTuning());
                if (m != Move.None)
                {
                    if (m == Move.Enter) _quietUntil = now + 1.0;      // let the strum fade before listening again
                    Moved?.Invoke(m);
                }
            }
            double level = Rms(eng.SnapshotWindow("in", 512));
            bool attack = level > Math.Max(0.006, _slow * 2.2) && now - _lastOnset > 0.28 && now > _quietUntil && _due < 0;
            _slow += (level - _slow) * (level > _slow ? 0.5 : 0.08);
            if (!attack) return;
            _lastOnset = now;
            _pre = Dsp.ComputeSpectrum(eng.SnapshotWindow("in", 8192), eng.MixRate());
            _due = now + 0.17;                                         // the analysis window (8192 samples) is then filled by the new note
        }

        /// <summary>What was just played, from the spectrum before and after the attack. tuning: midi of the 6th … 1st string.</summary>
        public static Move Classify(Spectrum pre, Spectrum post, IList<int> tuning)
        {
            if (tuning.Count != 6 || post.Mag == null) return Move.None;
            // a string "appeared" if its band is clearly there now and much louder than before the attack
            bool New(double f)
            {
                var b = Dsp.Band(post, f);
                if (!b.ok || b.peak < Math.Max(5.0 * b.med, 0.0012)) return false;
                var a = pre.Mag != null ? Dsp.Band(pre, f) : (false, 0.0, 0.0);
                return b.peak > 2.0 * a.Item2;
            }
            double F(int i) => Chords.MidiFreq(tuning[i]);
            // the 5th, 4th and 3rd strings are not harmonics of the 6th or the 1st (the 2nd is: B is the third harmonic
            // of the low E), so they are the ones that tell a strum from a single string
            int mid = (New(F(1)) ? 1 : 0) + (New(F(2)) ? 1 : 0) + (New(F(3)) ? 1 : 0);
            if (mid >= 2) return Move.Enter;
            if (mid >= 1) return Move.None;                            // some other string or a chord: not a command
            if (New(F(0)) || New(F(0) * 2.0)) return Move.Next;        // 6th string: its fundamental or its octave
            if (New(F(5))) return Move.Prev;                           // 1st string
            return Move.None;
        }
    }
}
