using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;

namespace GuitarProGamer
{
    /// <summary>LinkNext: the following note on this string carries on from this one without a new pick.</summary>
    public class RsNote { public double Time, Sustain, Bend; public int String, Fret, SlideTo = -1; public bool Mute, LinkNext; public Tech Tech; }
    public class RsChordNote { public int String, Fret, LeftHand = -1, SlideTo = -1; public double Sustain, Bend; public bool Mute, LinkNext; public Tech Tech; }
    public class RsChord { public double Time; public int Id; public string Strum = ""; public List<RsChordNote> Notes = new(); public Tech Tech; public bool Mute, LinkNext; }
    public class RsLevel { public List<RsNote> Notes = new(); public List<RsChord> Chords = new(); }
    public class RsPhraseIter { public double Time; public int Phrase; public List<int> Hero = new(); }
    public class RsTemplate { public string Name = "", Display = ""; public int[] Frets = new int[6], Fingers = new int[6]; }

    /// <summary>Raw data of an arrangement XML (songs/arr/*.xml inside the .psarc). The conversion to a game track is in RsConverter.</summary>
    public class RsData
    {
        public string Title = "", Artist = "", Album = "", Year = "", Arrangement = "";
        public int Part, Capo; public double Offset, SongLength, AvgTempo;
        public int[] Tuning = new int[6];
        public List<(double time, int measure)> Ebeats = new();
        public List<(string name, int number, double start)> Sections = new();
        public List<(string name, int maxDiff)> Phrases = new();
        public List<RsPhraseIter> PhraseIters = new();
        public List<RsTemplate> Templates = new();
        public SortedDictionary<int, RsLevel> Levels = new();
        public bool Bass;
        public double CentOffset;
    }

    static class Bends
    {
        public static Tech Shape(double noteTime, double max, List<(double time, double step)> points)
        {
            if (max <= 0 || points.Count == 0) return Tech.None;
            var t = Tech.None;
            if (points[0].time <= noteTime + 0.02 && points[0].step >= max - 0.25) t |= Tech.PreBend;
            if (points[^1].step <= max - 0.5) t |= Tech.Release;
            return t;
        }
    }

    public static class RsArrangement
    {
        static double F(XmlReader x, string a, double def = 0.0)
        {
            var v = x.GetAttribute(a);
            return v != null && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : def;
        }
        static string S(XmlReader x, string a) => x.GetAttribute(a) ?? "";

        static (Tech tech, int slideTo) Techniques(XmlReader x)
        {
            Tech t = Tech.None;
            void Add(string attr, Tech flag) { if (F(x, attr) > 0) t |= flag; }
            Add("hammerOn", Tech.HammerOn); Add("pullOff", Tech.PullOff); Add("palmMute", Tech.PalmMute); Add("vibrato", Tech.Vibrato);
            Add("tremolo", Tech.Tremolo); Add("harmonic", Tech.Harmonic); Add("harmonicPinch", Tech.PinchHarmonic); Add("tap", Tech.Tap);
            Add("slap", Tech.Slap); Add("pluck", Tech.Pop); Add("accent", Tech.Accent); Add("ignore", Tech.Ignore);
            int slide = (int)F(x, "slideTo", -1), unpitched = (int)F(x, "slideUnpitchTo", -1);
            if (slide >= 0) return (t | Tech.Slide, slide);
            return unpitched >= 0 ? (t | Tech.SlideOut, unpitched) : (t, -1);
        }

        public static (RsData data, string error) Parse(byte[] bytes, Action<double> progress = null)
        {
            var d = new RsData();
            try
            {
                using var ms = new MemoryStream(bytes);
                var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, IgnoreWhitespace = true };
                using var x = XmlReader.Create(ms, settings);
                var stack = new Stack<string>();
                RsLevel curLevel = null; RsChord curChord = null; RsPhraseIter curIter = null;
                RsNote curNote = null; RsChordNote curChordNote = null;
                Tech chordTech = Tech.None; bool chordMute = false, chordLink = false;
                // the points of a bend: one that starts high was bent before picking; one that ends low is let go
                var points = new List<(double time, double step)>();
                void CloseBend()
                {
                    if (points.Count > 0 && (curNote != null || curChordNote != null))
                    {
                        double time = curNote?.Time ?? curChord.Time, max = 0;
                        foreach (var p in points) max = Math.Max(max, p.step);
                        var shape = Bends.Shape(time, max, points);
                        if (curNote != null) curNote.Tech |= shape; else curChordNote.Tech |= shape;
                    }
                    points.Clear();
                }
                int nNodes = 0;
                bool advance = true;
                while (true)
                {
                    if (advance) { if (!x.Read()) break; }
                    advance = true;
                    nNodes++;
                    if (progress != null && nNodes % 4000 == 0) progress(Math.Min(1.0, ms.Position / (double)Math.Max(1, bytes.Length)));
                    if (x.NodeType == XmlNodeType.Element)
                    {
                        string nm = x.Name;
                        string parent = stack.Count > 0 ? stack.Peek() : "";
                        bool empty = x.IsEmptyElement;
                        switch (nm)
                        {
                            case "title": case "arrangement": case "artistName": case "albumName": case "albumYear":
                            case "part": case "offset": case "songLength": case "averageTempo": case "capo":
                                if (parent == "song" && !empty)
                                {
                                    string s = x.ReadElementContentAsString().Trim();
                                    advance = false;                // ReadElementContent already moved on
                                    switch (nm)
                                    {
                                        case "title": d.Title = s; break;
                                        case "arrangement": d.Arrangement = s; break;
                                        case "artistName": d.Artist = s; break;
                                        case "albumName": d.Album = s; break;
                                        case "albumYear": d.Year = s; break;
                                        case "part": int.TryParse(s, out d.Part); break;
                                        case "offset": double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out d.Offset); break;
                                        case "songLength": double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out d.SongLength); break;
                                        case "averageTempo": double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out d.AvgTempo); break;
                                        case "capo": int.TryParse(s, out d.Capo); break;
                                    }
                                    continue;
                                }
                                break;
                            case "tuning":
                                for (int i = 0; i < 6; i++) d.Tuning[i] = (int)F(x, $"string{i}");
                                break;
                            case "arrangementProperties": d.Bass = F(x, "pathBass") > 0.5; break;
                            case "ebeat": d.Ebeats.Add((F(x, "time"), (int)F(x, "measure", -1))); break;
                            case "section": d.Sections.Add((S(x, "name"), (int)F(x, "number"), F(x, "startTime"))); break;
                            case "phrase": d.Phrases.Add((S(x, "name"), (int)F(x, "maxDifficulty"))); break;
                            case "phraseIteration":
                                curIter = new RsPhraseIter { Time = F(x, "time"), Phrase = (int)F(x, "phraseId") };
                                d.PhraseIters.Add(curIter);
                                break;
                            case "heroLevel": if (curIter != null) curIter.Hero.Add((int)F(x, "difficulty")); break;
                            case "chordTemplate":
                                var tp = new RsTemplate { Name = S(x, "chordName"), Display = S(x, "displayName") };
                                for (int i = 0; i < 6; i++) { tp.Frets[i] = (int)F(x, $"fret{i}", -1); tp.Fingers[i] = (int)F(x, $"finger{i}", -1); }
                                d.Templates.Add(tp);
                                break;
                            case "level":
                                curLevel = new RsLevel();
                                d.Levels[(int)F(x, "difficulty")] = curLevel;
                                break;
                            case "note":
                                if (parent == "notes" && curLevel != null)
                                {
                                    var (tech, slideTo) = Techniques(x);
                                    var note = new RsNote { Time = F(x, "time"), String = (int)F(x, "string"), Fret = (int)F(x, "fret"), Sustain = F(x, "sustain"), Bend = F(x, "bend"), Mute = F(x, "mute") > 0.5, Tech = tech, SlideTo = slideTo, LinkNext = F(x, "linkNext") > 0 };
                                    curLevel.Notes.Add(note);
                                    curNote = empty ? null : note;
                                }
                                break;
                            case "bendValue": points.Add((F(x, "time"), F(x, "step"))); break;
                            case "chord":
                                if (parent == "chords" && curLevel != null)
                                {
                                    curChord = new RsChord { Time = F(x, "time"), Id = (int)F(x, "chordId"), Strum = S(x, "strum") };
                                    chordTech = Techniques(x).tech; chordMute = F(x, "fretHandMute") > 0 || F(x, "mute") > 0; chordLink = F(x, "linkNext") > 0;
                                    curChord.Tech = chordTech; curChord.Mute = chordMute; curChord.LinkNext = chordLink;
                                    curLevel.Chords.Add(curChord);
                                }
                                break;
                            case "chordNote":
                                if (curChord != null)
                                {
                                    var (tech, slideTo) = Techniques(x);
                                    var note = new RsChordNote { String = (int)F(x, "string"), Fret = (int)F(x, "fret"), Sustain = F(x, "sustain"), LeftHand = (int)F(x, "leftHand", -1), Bend = F(x, "bend"), Mute = chordMute || F(x, "mute") > 0.5, Tech = chordTech | tech, SlideTo = slideTo, LinkNext = chordLink || F(x, "linkNext") > 0 };
                                    curChord.Notes.Add(note);
                                    curChordNote = empty ? null : note;
                                }
                                break;
                        }
                        if (!empty) stack.Push(nm);
                    }
                    else if (x.NodeType == XmlNodeType.EndElement)
                    {
                        string en = x.Name;
                        if (stack.Count > 0 && stack.Peek() == en) stack.Pop();
                        if (en is "note" or "chordNote") { CloseBend(); curNote = null; curChordNote = null; }
                        if (en == "chord") curChord = null;
                        else if (en == "phraseIteration") curIter = null;
                        else if (en == "level") curLevel = null;
                    }
                }
            }
            catch (Exception) { return (null, I18n.T("Unreadable XML")); }
            progress?.Invoke(1.0);
            return (d, null);
        }
    }
}
