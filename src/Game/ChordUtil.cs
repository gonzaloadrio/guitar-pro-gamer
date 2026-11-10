using System;
using System.Collections.Generic;
using System.Linq;

namespace GuitarProGamer
{
    /// <summary>Chord shapes helpers shared by the chord panel, the judge and the trainer.</summary>
    public static class ChordUtil
    {
        public static SEvent Standard(string name)
        {
            var e = new SEvent { Chord = name };
            if (Chords.Shapes.TryGetValue(name, out var shape))
                foreach (var sh in shape) e.Notes.Add(new SNote(sh[0], sh[1], Chords.GuitarStd[sh[0] - 1] + sh[1], NoteKind.Normal, sh[2]));
            return e;
        }

        public static string ShapeKey(SEvent ev) =>
            string.Join(",", ev.Playable().Select(n => n.String * 100 + n.Fret).OrderBy(x => x));

        public static bool IsStandard(STrack tr)
        {
            if (tr.Tuning.Count != 6) return false;
            for (int i = 0; i < 6; i++) if (tr.Tuning[i] != Chords.GuitarStd[i]) return false;
            return true;
        }

        /// <summary>Notes expected when hearing this event: for chords with a known shape, the same one that is drawn.</summary>
        public static List<SNote> ExpectedNotes(STrack tr, SEvent ev)
        {
            var notes = ev.Playable();
            if (notes.Count >= 3 && IsStandard(tr) && Chords.Shapes.ContainsKey(ev.Chord)) return Standard(ev.Chord).Playable();
            return notes;
        }
    }
}
