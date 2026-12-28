using System;
using System.Collections.Generic;
using System.Linq;

namespace GuitarProGamer
{
    /// <summary>Song data models: notes, events (chord or note), bars, tracks and song.
    /// String convention: 1 = the thinnest (high E) … 6 = the thickest. Tuning[0] is string 1.</summary>
    public static class SongModel
    {
        public const int TPQ = 960;   // ticks per quarter note (same as Guitar Pro)
    }

    public static class NoteKind
    {
        public const string Normal = "normal", Tie = "tie", Dead = "dead";
    }

    public class SNote
    {
        public int String = 1, Fret, Midi;
        public string Kind = NoteKind.Normal;
        public int Finger;           // 0 = no finger (open); 1 index … 4 pinky
        public double Bend;          // semitones the string is pushed above the fretted pitch; 0 = no bend

        public Tech Tech;
        public int SlideTo = -1;     // target fret of a slide
        public int GraceFret = -1;
        public int Shift;            // semitones from Midi to what actually sounds (natural harmonics)
        public int Target => Midi + Shift;

        public SNote() { }
        public SNote(int s, int fret, int midi, string kind = NoteKind.Normal, int finger = 0)
        { String = s; Fret = fret; Midi = midi; Kind = kind; Finger = finger; }
        public bool Playable => Kind == NoteKind.Normal;
        public SNote Copy() => new(String, Fret, Midi, Kind, Finger) { Bend = Bend, Tech = Tech, SlideTo = SlideTo, GraceFret = GraceFret, Shift = Shift };
    }

    public class SEvent
    {
        public int Tick, Dur, Measure;
        public List<SNote> Notes = new();
        public string Text = "", Chord = "", Stroke = "";   // Stroke: "down" | "up"
        public bool StrokeAuto = true;                      // true = suggested by the rhythm; false = from the file

        public List<SNote> Playable() => Notes.Where(n => n.Kind == NoteKind.Normal).ToList();
        /// <summary>Counts for the score: something to play that the chart does not mark as optional.</summary>
        public bool Scored => Notes.Exists(n => n.Playable && !n.Tech.HasFlag(Tech.Ignore));
        /// <summary>Every note can sound without a pick attack (hammer-on, pull-off, tap, slide destination).</summary>
        public bool NoPick => Notes.Exists(n => n.Playable) && Notes.TrueForAll(n => !n.Playable || (n.Tech & Technique.NoPick) != 0);

        public SEvent Copy()
        {
            var e = new SEvent { Tick = Tick, Dur = Dur, Text = Text, Measure = Measure, Chord = Chord, Stroke = Stroke, StrokeAuto = StrokeAuto };
            foreach (var n in Notes) e.Notes.Add(n.Copy());
            return e;
        }
    }

    public class SMeasure
    {
        public int Number = 1, Start, Length = 3840, Num = 4, Den = 4;
        public string Marker = "";
        public SMeasure() { }
        public SMeasure(int number, int start, int length, int num, int den, string marker = "")
        { Number = number; Start = start; Length = length; Num = num; Den = den; Marker = marker; }
    }

    public class STrack
    {
        public string Name = "";
        public List<int> Tuning = new();      // midi of each string; index 0 = string 1
        public List<SEvent> Events = new();
        public List<SMeasure> Measures = new();
        public int Capo;
        public string AdaptNote = "";         // warning if the track was adapted to a 6-string guitar
        public List<(int df, double ds)> Moves = new();   // per event: [Δfret, Δstring] relative to the previous note

        public int EndTick => Measures[^1].Start + Measures[^1].Length;
        public bool Adapted => AdaptNote != "";
        public int[] EventTicks() => Events.Select(e => e.Tick).ToArray();
    }

    public class SSong
    {
        public string Title = "", Artist = "", Path = "", Album = "", Year = "";
        public List<(int tick, double bpm)> Tempos = new();
        public List<STrack> Tracks = new();
        public string AudioPath = "", CoverPath = "";              // only for songs converted from .psarc
        public double[] BeatTimes = Array.Empty<double>();         // second of the audio of each beat, from tick 960
        public double CentOffset;                                  // the recording's tuning, in cents from A = 440

        public bool HasAudio => AudioPath != "" && BeatTimes.Length > 0;

        public double AudioTimeAt(double tick)
        {
            int n = BeatTimes.Length;
            if (n < 2) return 0.0;
            double k = (tick - SongModel.TPQ) / SongModel.TPQ;
            int i = Math.Clamp((int)Math.Floor(k), 0, n - 2);
            return BeatTimes[i] + (k - i) * (BeatTimes[i + 1] - BeatTimes[i]);
        }

        public double BpmAt(double tick)
        {
            double bpm = Tempos.Count > 0 ? Tempos[0].bpm : 120.0;
            foreach (var t in Tempos)
            {
                if (t.tick <= tick) bpm = t.bpm; else break;
            }
            return bpm;
        }
    }
}
