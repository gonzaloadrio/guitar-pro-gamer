using System;
using System.Collections.Generic;

namespace GuitarProGamer
{
    /// <summary>How a note is played, beyond string and fret. Stored in .rsong as a number: never renumber.</summary>
    [Flags]
    public enum Tech
    {
        None = 0,
        HammerOn = 1, PullOff = 2,
        Slide = 4,              // to a fret (SNote.SlideTo)
        SlideOut = 8,           // unpitched: the hand leaves towards SlideTo
        PalmMute = 16, Vibrato = 32, Tremolo = 64,
        Harmonic = 128, PinchHarmonic = 256,
        Tap = 512, Slap = 1024, Pop = 2048, Accent = 4096,
        Linked = 8192,          // carries on from the previous note: no new pick
        Ignore = 16384,         // shown, but never scored
        PreBend = 32768, Release = 65536,
        Grace = 131072,         // ornament note just before this one
    }

    public static class Technique
    {
        /// <summary>Techniques that sound the note with the fretting hand, so there may be no pick attack to hear.</summary>
        public const Tech NoPick = Tech.HammerOn | Tech.PullOff | Tech.Linked | Tech.Tap;

        /// <summary>Semitones between the fretted pitch and what a natural harmonic sounds like there.</summary>
        public static int HarmonicShift(int fret) => fret switch
        { 5 => 19, 7 => 12, 4 => 24, 9 => 19, 3 => 28, 16 => 12, _ => 0 };

        /// <summary>Short marks drawn next to the note.</summary>
        public static string Marks(SNote n)
        {
            var o = new List<string>();
            var t = n.Tech;
            if (t.HasFlag(Tech.HammerOn)) o.Add("H");
            if (t.HasFlag(Tech.PullOff)) o.Add("P");
            if (t.HasFlag(Tech.Tap)) o.Add("T");
            if ((t & (Tech.Slide | Tech.SlideOut)) != 0) o.Add((n.SlideTo > n.Fret ? "↗" : "↘") + (t.HasFlag(Tech.Slide) ? n.SlideTo.ToString() : ""));
            if (t.HasFlag(Tech.PalmMute)) o.Add("PM");
            if (t.HasFlag(Tech.Harmonic)) o.Add("◇");
            if (t.HasFlag(Tech.PinchHarmonic)) o.Add("PH");
            if (t.HasFlag(Tech.Vibrato)) o.Add("~");
            if (t.HasFlag(Tech.Tremolo)) o.Add("≋");
            if (t.HasFlag(Tech.Slap)) o.Add("SL");
            if (t.HasFlag(Tech.Pop)) o.Add("POP");
            if (t.HasFlag(Tech.Accent)) o.Add(">");
            if (t.HasFlag(Tech.Grace) && n.GraceFret >= 0) o.Add($"({n.GraceFret})");
            return string.Join(" ", o);
        }

        static readonly (Tech t, string name)[] Names =
        {
            (Tech.HammerOn, "Hammer-on"), (Tech.PullOff, "Pull-off"), (Tech.Tap, "Tapping"), (Tech.Slide, "Slide"), (Tech.SlideOut, "Unpitched slide"),
            (Tech.PalmMute, "Palm mute"), (Tech.Harmonic, "Harmonic"), (Tech.PinchHarmonic, "Pinch harmonic"), (Tech.Vibrato, "Vibrato"),
            (Tech.Tremolo, "Tremolo picking"), (Tech.Slap, "Slap"), (Tech.Pop, "Pop"), (Tech.Accent, "Accent"), (Tech.Linked, "No new pick"),
            (Tech.PreBend, "Bend before picking"), (Tech.Release, "Release the bend"), (Tech.Grace, "Grace note"), (Tech.Ignore, "Not scored"),
        };

        /// <summary>Full names for the target panel.</summary>
        public static string Describe(IEnumerable<SNote> notes)
        {
            Tech all = Tech.None;
            foreach (var n in notes) all |= n.Tech;
            var o = new List<string>();
            foreach (var (t, name) in Names) if (all.HasFlag(t)) o.Add(I18n.T(name));
            return string.Join(" · ", o);
        }
    }
}
