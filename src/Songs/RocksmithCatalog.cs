using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace GuitarProGamer
{
    // Metadata only. Raw packages never enter SongCatalog's playable cache or analysis queue.
    internal sealed class RocksmithCatalog
    {
        readonly Dictionary<string, (long stamp, long size, CatalogEntry entry)> _cache = new();

        public static string SteamDlc()
        {
            if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("GPG_TEST"))) return "";
            foreach (var root in new[] { ".local/share/Steam", ".steam/steam" })
            {
                string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), root,
                    "steamapps/common/Rocksmith2014/dlc");
                if (Directory.Exists(path)) return path;
            }
            return "";
        }

        // Match the exact output name used by RsConverter. A Mac/PC pair is one song,
        // but two arrangements with the same title need not be the same package.
        internal static IEnumerable<string> Pending(IEnumerable<string> paths, string output)
        {
            var files = paths.ToHashSet();
            foreach (string path in files)
            {
                string stem = Path.GetFileNameWithoutExtension(path);
                bool Converted(string name) => File.Exists(SongFolder.PackagePath(Path.Combine(output, RsConverter.Slug(name))));
                if (Converted(stem)) continue;
                if (stem.EndsWith("_m") || stem.EndsWith("_p"))
                {
                    bool mac = stem.EndsWith("_m");
                    string other = stem[..^1] + (mac ? "p" : "m");
                    if (Converted(other) || mac && files.Contains(Path.Combine(Path.GetDirectoryName(path)!, other + Path.GetExtension(path)))) continue;
                }
                yield return path;
            }
        }

        public List<CatalogEntry> Scan(string[] folders, string output)
        {
            var files = new HashSet<string>();
            var options = new EnumerationOptions { IgnoreInaccessible = true, MatchCasing = MatchCasing.CaseInsensitive };
            foreach (string folder in folders)
            {
                if (!Directory.Exists(folder)) continue;
                // Steam users often organize CDLC in subfolders. Ordinary song folders stay shallow.
                options.RecurseSubdirectories = Path.GetFileName(Path.TrimEndingDirectorySeparator(folder)).Equals("dlc", StringComparison.OrdinalIgnoreCase);
                try { files.UnionWith(Directory.EnumerateFiles(folder, "*.psarc", options)); }
                catch (IOException) { } // A removable folder may have disappeared.
            }
            var entries = new List<CatalogEntry>();
            foreach (string path in Pending(files, output))
            {
                try
                {
                    var file = new FileInfo(path);
                    long stamp = file.LastWriteTimeUtc.Ticks, size = file.Length;
                    if (!_cache.TryGetValue(path, out var cached) || cached.stamp != stamp || cached.size != size)
                        _cache[path] = cached = (stamp, size, ReadPackage(path));
                    if (cached.entry != null) entries.Add(cached.entry);
                }
                catch (Exception err) { Console.Error.WriteLine($"Rocksmith: {path}: {err.Message}"); }
            }
            return entries;
        }

        static CatalogEntry ReadPackage(string path)
        {
            var ps = new Psarc();
            try
            {
                if (ps.Open(path) != "") return null;
                if (RsConverter.Arrangements(ps).Count == 0 && !RsConverter.HasSng(ps)) return null;
                var entry = new CatalogEntry { Path = path, Key = path, Title = Path.GetFileNameWithoutExtension(path),
                    Source = "psarc", Mtime = new DateTimeOffset(File.GetLastWriteTimeUtc(path)).ToUnixTimeSeconds() };
                foreach (string name in ps.Names.Where(n => n.EndsWith(".json") && !n.EndsWith("vocals.json")))
                {
                    try { if (ReadMetadata(ps.Read(name), entry)) break; }
                    catch (JsonException) { } // Try the next arrangement, then fall back to the file name.
                }
                entry.Fold = LibraryTracks.SearchText($"{entry.Title} {entry.Artist} {entry.Album} {entry.Year}");
                return entry;
            }
            finally { ps.Close(); }
        }

        internal static bool ReadMetadata(byte[] bytes, CatalogEntry entry)
        {
            using var doc = JsonDocument.Parse(bytes);
            if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("Entries", out var items)
                || items.ValueKind != JsonValueKind.Object) return false;
            foreach (var item in items.EnumerateObject())
            {
                if (item.Value.ValueKind != JsonValueKind.Object || !item.Value.TryGetProperty("Attributes", out var data)
                    || data.ValueKind != JsonValueKind.Object) continue;
                string Text(string key) => data.TryGetProperty(key, out var value) ? value.ToString().Trim() : "";
                double Number(string key) => data.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Number &&
                    v.TryGetDouble(out double n) && double.IsFinite(n) ? n : 0;
                string title = Text("SongName");
                if (title == "") continue;
                entry.Title = title;
                entry.Artist = Text("ArtistName");
                entry.Album = Text("AlbumName");
                entry.Year = Text("SongYear");
                entry.Bpm = Number("SongAverageTempo");
                entry.Duration = Number("SongLength");
                return true;
            }
            return false;
        }
    }
}
