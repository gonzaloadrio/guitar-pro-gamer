using System;
using System.Collections.Generic;
using System.Linq;

namespace GuitarProGamer
{
    /// <summary>Chord shapes helpers shared by the chord panel and the trainer.</summary>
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
    }
}
