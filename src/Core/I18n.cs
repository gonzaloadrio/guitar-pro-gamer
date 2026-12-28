using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Godot;

namespace GuitarProGamer
{
    /// <summary>Interface language. English is the source language; Spanish is a translation table.
    /// Use I18n.T("English text") for anything shown to the user and I18n.F("fmt %d", args) for printf-style text.</summary>
    public static class I18n
    {
        public static readonly Dictionary<string, string> Langs = new() { { "en", "English" }, { "es", "Español" } };
        public static string Lang = "en";
        static readonly Lazy<Dictionary<string, string>> Reverse = new(() =>
        {
            var reverse = new Dictionary<string, string>();
            foreach (var kv in I18nEs.T) reverse[kv.Value] = kv.Key;
            return reverse;
        });

        public static void Setup()
        {
            Lang = ResolveLanguage(Cfg.GetS("lang", "en"), OS.GetCmdlineUserArgs());
            TranslationServer.SetLocale(Lang);
        }

        internal static string ResolveLanguage(string saved, IEnumerable<string> args)
        {
            string language = Langs.ContainsKey(saved) ? saved : "en";
            foreach (var arg in args)
                if (arg.StartsWith("--lang=") && Langs.ContainsKey(arg[7..])) language = arg[7..];
            return language;
        }

        public static void SetLang(string l)
        {
            if (!Langs.ContainsKey(l)) return;
            Cfg.Set("lang", l);
            Lang = l;
            TranslationServer.SetLocale(l);
        }

        public static string T(string s) => Lang == "es" && I18nEs.T.TryGetValue(s, out var v) ? v : s;

        /// <summary>Translates the format and applies a printf-style formatter (%d %s %f %+.0f %%).</summary>
        public static string F(string fmt, params object[] args) => Sprintf(T(fmt), args);

        // ---- names stored inside song files may be in either language
        public static string Data(string s)
        {
            var groups = s.Split(" · ");
            for (int i = 0; i < groups.Length; i++)
            {
                var parts = groups[i].Split("; ");
                for (int j = 0; j < parts.Length; j++) parts[j] = DataPart(parts[j]);
                groups[i] = string.Join("; ", parts);
            }
            return string.Join(" · ", groups);
        }

        static string DataPart(string s)
        {
            var hit = Lookup(s);
            if (hit != s) return hit;
            int k = s.IndexOf(" (", StringComparison.Ordinal);
            if (k > 0) return Lookup(s.Substring(0, k)) + Lookup(s.Substring(k));
            return s;
        }

        static string Lookup(string s)
        {
            if (Lang == "es") return I18nEs.T.TryGetValue(s, out var v) ? v : s;
            return Reverse.Value.TryGetValue(s, out var r) ? r : s;
        }

        static readonly Regex MarkerRe = new(@"^(.*?)( \d+)?$");
        public static string Marker(string s)
        {
            var m = MarkerRe.Match(s);
            return m.Success ? Data(m.Groups[1].Value) + m.Groups[2].Value : Data(s);
        }

        static readonly Regex FmtRe = new(@"%([+\- 0]*)(\d+)?(?:\.(\d+))?([dsf%])");

        /// <summary>Minimal printf: %d %s %f with flags + - 0, width and precision, and %%.</summary>
        public static string Sprintf(string fmt, params object[] args)
        {
            int ai = 0;
            return FmtRe.Replace(fmt, m =>
            {
                char t = m.Groups[4].Value[0];
                if (t == '%') return "%";
                string flags = m.Groups[1].Value;
                int width = m.Groups[2].Success ? int.Parse(m.Groups[2].Value) : 0;
                int prec = m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : -1;
                object a = ai < args.Length ? args[ai] : "";
                ai++;
                string body;
                switch (t)
                {
                    case 'd':
                        long l = Convert.ToInt64(Math.Round(Convert.ToDouble(a, CultureInfo.InvariantCulture)));
                        body = l.ToString(CultureInfo.InvariantCulture);
                        if (flags.Contains('+') && l >= 0) body = "+" + body;
                        break;
                    case 'f':
                        double d = Convert.ToDouble(a, CultureInfo.InvariantCulture);
                        body = d.ToString("F" + (prec < 0 ? 6 : prec), CultureInfo.InvariantCulture);
                        if (flags.Contains('+') && d >= 0) body = "+" + body;
                        break;
                    default:
                        body = Convert.ToString(a, CultureInfo.InvariantCulture) ?? "";
                        break;
                }
                if (body.Length < width)
                    body = flags.Contains('-') ? body.PadRight(width) : (flags.Contains('0') && t != 's' ? body.PadLeft(width, '0') : body.PadLeft(width));
                return body;
            });
        }
    }
}
