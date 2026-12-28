using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;

namespace GuitarProGamer
{
    /// <summary>The one folder where the player's songs live: examples, imported files and conversions.
    /// A converted song is a subfolder with cancion.rsong; anything else is a loose file.</summary>
    public static class SongFolder
    {
        const string Bundled = "res://canciones";
        const string Converted = "cancion.rsong";

        public static string Dir() => Cfg.GetS("songs_dir", string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("GPG_TEST"))
            ? Path.Combine(OS.GetSystemDir(OS.SystemDir.Music), "GuitarProGamer", "songs")
            : ProjectSettings.GlobalizePath("user://test_songs"));

        static bool IsSong(string path) => SongLoader.Supported.Contains(path.GetExtension().ToLowerInvariant());

        /// <summary>Copies the examples shipped with the app, once per songs folder: a deleted example stays deleted.</summary>
        public static void InstallExamples()
        {
            string dir = Dir();
            if (Cfg.GetS("examples_in", "") == dir) return;
            try
            {
                Directory.CreateDirectory(dir);
                foreach (var name in DirAccess.GetFilesAt(Bundled).Where(IsSong))
                {
                    string target = Path.Combine(dir, name);
                    if (!File.Exists(target)) File.WriteAllBytes(target, Godot.FileAccess.GetFileAsBytes(Bundled.PathJoin(name)));
                }
                Cfg.Set("examples_in", dir);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { GD.PushWarning($"Examples: {e.Message}"); }
        }

        /// <summary>An installed example, or the bundled copy if it has been removed.</summary>
        public static string Example(string name)
        {
            string path = Path.Combine(Dir(), name);
            return File.Exists(path) ? path : Bundled.PathJoin(name);
        }

        /// <summary>Every song file under a folder, subfolders included.</summary>
        public static IEnumerable<string> Files(string dir)
        {
            if (!Directory.Exists(dir)) return Array.Empty<string>();
            var options = new EnumerationOptions { IgnoreInaccessible = true, RecurseSubdirectories = true,
                AttributesToSkip = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint };
            return Directory.EnumerateFiles(dir, "*", options).Where(IsSong);
        }

        public static bool Contains(string path) => Contains(path, Dir());

        static bool Contains(string path, string dir) =>
            path.StartsWith("res://") || Path.GetFullPath(path).StartsWith(Path.TrimEndingDirectorySeparator(Path.GetFullPath(dir)) + Path.DirectorySeparatorChar,
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

        /// <summary>Copies a song into the folder (the original is not touched) and returns where it is now.
        /// A converted song brings its audio and cover; a file that is already there is not duplicated.</summary>
        public static string Import(string path) => Import(path, Dir());

        static string Import(string path, string dir)
        {
            if (Contains(path, dir)) return path;
            Directory.CreateDirectory(dir);
            bool package = Path.GetFileName(path) == Converted;
            string source = package ? Path.GetDirectoryName(Path.GetFullPath(path))! : path;
            string stem = package ? Path.GetFileName(source) : Path.GetFileNameWithoutExtension(source);
            string ext = package ? "" : Path.GetExtension(source);
            for (int k = 1; ; k++)
            {
                string target = Path.Combine(dir, (k == 1 ? stem : $"{stem} ({k})") + ext);
                string song = package ? Path.Combine(target, Converted) : target;
                if (File.Exists(song) && Same(song, path)) return song;
                if (File.Exists(target) || Directory.Exists(target)) continue;
                if (package)
                {
                    Directory.CreateDirectory(target);
                    foreach (var file in Directory.GetFiles(source)) File.Copy(file, Path.Combine(target, Path.GetFileName(file)));
                }
                else File.Copy(source, target);
                return song;
            }
        }

        static bool Same(string a, string b)
        {
            using var left = File.OpenRead(a);
            using var right = File.OpenRead(b);
            if (left.Length != right.Length) return false;
            Span<byte> x = stackalloc byte[8192], y = stackalloc byte[8192];
            int read;
            while ((read = left.Read(x)) != 0)
            {
                right.ReadExactly(y[..read]);
                if (!x[..read].SequenceEqual(y[..read])) return false;
            }
            return true;
        }

        /// <summary>Imports every song of another folder. Returns how many could not be copied.</summary>
        public static int ImportFolder(string source) => ImportMany(Files(source).ToList(), Dir());

        // The destination is captured on the UI thread. Batch copies never read Cfg.
        internal static int ImportMany(IEnumerable<string> paths, string dir)
        {
            int failed = 0;
            foreach (var path in paths)
                try { Import(path, dir); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { failed++; }
            return failed;
        }
    }
}
