using System;
using System.Collections.Generic;

namespace GuitarProGamer
{
    /// <summary>Choose one playable arrangement. A filter must match the same track as all the others.</summary>
    internal static class LibraryTracks
    {
        public static int Level(TrackStat track) => Math.Clamp((int)Math.Round(track.Difficulty), 1, 5);

        public static bool Starter(TrackStat t) => !t.Adapted && t.Notes > 0 && t.MaxFret <= 5 &&
            t.ChordPct == 0 && t.Npm <= 100;

        static int Variant(string name)
        {
            // Converted arrangements have a stable suffix. Other files use measured difficulty.
            if (name.EndsWith(" · easy", StringComparison.OrdinalIgnoreCase)) return 0;
            if (name.EndsWith(" · medium", StringComparison.OrdinalIgnoreCase)) return 1;
            if (name.EndsWith(" · full", StringComparison.OrdinalIgnoreCase)) return 2;
            return -1;
        }

        public static int Choose(List<string> names, SongStats stats, int skill, Func<TrackStat, bool> matches)
        {
            int best = -1;
            double score = double.PositiveInfinity;
            bool guitar = stats?.Tracks.Exists(t => t.Notes > 0 && !t.Adapted) == true;
            for (int i = 0; i < names.Count; i++)
            {
                var t = stats != null && i < stats.Tracks.Count ? stats.Tracks[i] : null;
                if (t != null && (t.Notes == 0 || (guitar && t.Adapted))) continue;
                if (!matches(t)) continue;
                int variant = Variant(names[i]);
                double difficulty = t?.Difficulty ?? 3;
                double cost = skill switch
                {
                    // Prefer a simplified arrangement within the easiest available band.
                    0 => Math.Round(difficulty)*10 + (variant == 0 ? 0 : 2) + difficulty
                        + (t?.ChordPct ?? 0)/100.0 + (t?.MaxFret ?? 0)/30.0 + (t?.Npm ?? 0)/500.0,
                    1 => (variant == 1 ? 0 : 3) + Math.Abs(difficulty - 3),
                    _ => (variant == 2 ? 0 : 5) + 5 - difficulty
                };
                if (cost < score) { score = cost; best = i; }
            }
            return best;
        }

        public static string SearchText(string value) => SongCatalog.Fold(value)
            .Replace("/", "").Replace("’", "").Replace("'", "").Replace(".", "");
    }
}
