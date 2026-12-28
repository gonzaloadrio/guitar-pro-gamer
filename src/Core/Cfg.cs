using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Godot;

namespace GuitarProGamer
{
    /// <summary>Settings and progress saved in user:// (JSON, same format as the GDScript version).</summary>
    public static class Cfg
    {
        public static JsonObject Data = new();
        public static JsonObject Progress = new();
        static bool _loaded;

        /// <summary>Automated tests use separate files (GPG_TEST=1) so they do not touch your real progress.</summary>
        static string FName(string name) => (OS.GetEnvironment("GPG_TEST") != "" ? "test_" : "") + name;

        static JsonObject Read(string name)
        {
            try
            {
                string path = "user://" + FName(name);
                // Godot uses the application name for user://. Read the previous profile on upgrade.
                if (!Godot.FileAccess.FileExists(path))
                    path = (OS.GetUserDataDir() + " .NET").PathJoin(FName(name));
                using var f = Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Read);
                if (f == null) return new JsonObject();
                return JsonNode.Parse(f.GetAsText()) as JsonObject ?? new JsonObject();
            }
            catch { return new JsonObject(); }
        }

        static void Write(string name, JsonObject d)
        {
            using var f = Godot.FileAccess.Open("user://" + FName(name), Godot.FileAccess.ModeFlags.Write);
            f?.StoreString(d.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        }

        public static void LoadAll()
        {
            if (_loaded) return;
            _loaded = true;
            Data = Read("settings.json");
            Progress = Read("progress.json");
        }

        /// <summary>Reads a JSON number whatever its storage type (in-memory ints/longs or parsed doubles).</summary>
        public static double Num(JsonNode n, double d = 0)
        {
            if (n is not JsonValue v) return d;
            if (v.TryGetValue<double>(out var x)) return x;
            if (v.TryGetValue<long>(out var l)) return l;
            if (v.TryGetValue<int>(out var i)) return i;
            if (v.TryGetValue<float>(out var f)) return f;
            return double.TryParse(v.ToString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var p) ? p : d;
        }

        public static bool Has(string k) { LoadAll(); return Data.ContainsKey(k); }

        public static double GetD(string k, double d = 0)
        {
            LoadAll();
            return Num(Data[k], d);
        }
        public static int GetI(string k, int d = 0) => (int)Math.Round(GetD(k, d));
        public static bool GetB(string k, bool d = false)
        {
            LoadAll();
            try { return Data[k] is JsonValue v ? v.GetValue<bool>() : d; } catch { return d; }
        }
        public static string GetS(string k, string d = "")
        {
            LoadAll();
            try { return Data[k] is JsonValue v ? v.ToString() : d; } catch { return d; }
        }
        public static JsonNode GetNode(string k) { LoadAll(); return Data[k]; }
        public static List<string> GetStrList(string k)
        {
            LoadAll();
            var l = new List<string>();
            if (Data[k] is JsonArray a) foreach (var n in a) if (n != null) l.Add(n.ToString());
            return l;
        }
        public static List<int> GetIntList(string k)
        {
            LoadAll();
            var l = new List<int>();
            if (Data[k] is JsonArray a)
                foreach (var n in a)
                    l.Add((int)Math.Round(Num(n)));
            return l;
        }

        public static void Set(string k, double v, bool save = true) => SetNode(k, JsonValue.Create(v), save);
        public static void Set(string k, int v, bool save = true) => SetNode(k, JsonValue.Create(v), save);
        public static void Set(string k, bool v, bool save = true) => SetNode(k, JsonValue.Create(v), save);
        public static void Set(string k, string v, bool save = true) => SetNode(k, JsonValue.Create(v), save);
        public static void SetList(string k, IEnumerable<string> v, bool save = true)
        {
            var a = new JsonArray();
            foreach (var s in v) a.Add(JsonValue.Create(s));
            SetNode(k, a, save);
        }
        public static void SetList(string k, IEnumerable<int> v, bool save = true)
        {
            var a = new JsonArray();
            foreach (var s in v) a.Add(JsonValue.Create(s));
            SetNode(k, a, save);
        }
        public static void SetNode(string k, JsonNode v, bool save = true)
        {
            LoadAll();
            Data[k] = v;
            if (save) SaveSettings();
        }

        public static void SaveSettings() => Write("settings.json", Data);
        public static void SaveProgress() => Write("progress.json", Progress);

        /// <summary>(level, xp at the start of the level, xp at the end).</summary>
        public static (int lvl, int lo, int hi) LevelOf(long xp)
        {
            int lvl = (int)Math.Sqrt(xp / 2000.0) + 1;
            return (lvl, 2000 * (lvl - 1) * (lvl - 1), 2000 * lvl * lvl);
        }

        public static long Xp { get { LoadAll(); return (long)Num(Progress["xp"]); } set { Progress["xp"] = JsonValue.Create(value); } }

        public static JsonObject Songs()
        {
            LoadAll();
            if (Progress["songs"] is not JsonObject s) { s = new JsonObject(); Progress["songs"] = s; }
            return s;
        }

        /// <summary>Progress entry of a song (by path + track).</summary>
        public static JsonObject ProgEntry(string key, bool create = false)
        {
            var s = Songs();
            if (s[key] is JsonObject e) return e;
            if (!create) return null;
            e = new JsonObject { ["best_score"] = 0, ["best_acc"] = 0, ["stars"] = 0, ["plays"] = 0, ["measures"] = new JsonObject() };
            s[key] = e;
            return e;
        }

        public static int EI(JsonObject o, string k, int d = 0)
        {
            return o != null && o[k] is JsonValue ? (int)Math.Round(Num(o[k], d)) : d;
        }
    }
}
