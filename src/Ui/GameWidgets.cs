using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Godot;

namespace GuitarProGamer
{
    /// <summary>Song progress strip (Rocksmith-style blocks): see where you are, jump with a click, choose a block by dragging.</summary>
    public partial class SectionBar : Control
    {
        public SongPlayer Player; public string ProgressKey = "";
        public event Action<int> MeasureClicked; public event Action<int, int> LoopSelected; public event Action LoopCleared;
        int _press = -1, _cur = -1; bool _moved;

        public override void _Ready() { MouseFilter = MouseFilterEnum.Stop; CustomMinimumSize = new Vector2(0, 46); }

        (int n, double m0, double cw) Cells()
        {
            int n = Player?.Track?.Measures.Count ?? 0;
            double m0 = 6.0;
            return (n, m0, (Size.X - 2 * m0) / Math.Max(n, 1));
        }

        int MeasureAt(double x) { var c = Cells(); return Math.Clamp((int)((x - c.m0) / c.cw), 0, Math.Max(c.n - 1, 0)); }

        static Color Heat(int pct) => pct <= 0 ? new Color("#ff9a3c") : pct < 60 ? new Color("#ff4d5e") : pct < 80 ? new Color("#ff9a3c") : pct < 92 ? new Color("#e6e04a") : new Color("#46e06a");

        public override void _Draw()
        {
            var font = UiSkin.MainFont;
            if (Player?.Track == null) return;
            var tr = Player.Track;
            var (n, m0, cw) = Cells();
            JsonObject prog = ProgressKey != "" ? (Cfg.ProgEntry(ProgressKey)?["measures"] as JsonObject) : null;
            int curM = 0;
            for (int i = 0; i < n; i++) if (tr.Measures[i].Start <= Player.Pos) curM = i;
            int selA = -1, selB = -1;
            if (_press >= 0 && _moved) { selA = Math.Min(_press, _cur); selB = Math.Max(_press, _cur); }
            else if (Player.HasLoop)
                for (int i = 0; i < n; i++)
                {
                    if (tr.Measures[i].Start >= Player.Loop.a && selA < 0) selA = i;
                    if (tr.Measures[i].Start < Player.Loop.b) selB = i;
                }
            double top = 15, h = Size.Y - 22;
            for (int i = 0; i < n; i++)
            {
                var m = tr.Measures[i];
                var r = new Rect2((float)(m0 + i * cw + 1), (float)top, (float)Math.Max(cw - 2, 1), (float)h);
                var baseC = new Color("#b43bff");
                Color fill;
                if (i < curM) fill = new Color(baseC.R * 0.55f, baseC.G * 0.4f, baseC.B * 0.7f, 0.55f);
                else if (i == curM) fill = new Color("#ff5cf4");
                else fill = baseC;
                DrawRect(r, fill);
                if (i == curM)
                {
                    double frac = Math.Clamp((Player.Pos - m.Start) / Math.Max(m.Length, 1), 0.0, 1.0);
                    DrawRect(new Rect2(r.Position, new Vector2((float)(r.Size.X * frac), r.Size.Y)), new Color(1, 1, 1, 0.32f));
                }
                int pct = prog != null ? Cfg.EI(prog, m.Number.ToString()) : 0;
                if (pct > 0 || i >= curM) DrawRect(new Rect2(r.Position.X, r.End.Y - 3, r.Size.X, 3), pct > 0 ? Heat(pct) : new Color(1f, 0.6f, 0.2f, 0.9f));
                if (selA >= 0 && i >= selA && i <= selB)
                {
                    DrawRect(r, new Color(UiSkin.Gold, 0.4f));
                    DrawRect(r, UiSkin.Gold, false, 1.5f);
                }
                if (m.Marker != "" && cw >= 6)
                    DrawString(font, new Vector2(r.Position.X + 1, 11), I18n.Marker(m.Marker), HorizontalAlignment.Left, -1, 11, UiSkin.Gold);
            }
            var mc = tr.Measures[curM];
            double fr2 = Math.Clamp((Player.Pos - mc.Start) / Math.Max(mc.Length, 1), 0.0, 1.0);
            float x = (float)(m0 + (curM + fr2) * cw);
            DrawLine(new Vector2(x, (float)(top - 3)), new Vector2(x, (float)(top + h + 2)), Colors.White, 2f);
        }

        public override void _GuiInput(InputEvent e)
        {
            if (Player?.Track == null) return;
            if (e is InputEventMouseButton mb && mb.ButtonIndex == MouseButton.Left)
            {
                if (mb.Pressed)
                {
                    if (mb.DoubleClick) { LoopCleared?.Invoke(); _press = -1; return; }
                    _press = MeasureAt(mb.Position.X); _cur = _press; _moved = false;
                }
                else if (_press >= 0)
                {
                    if (_moved) LoopSelected?.Invoke(Math.Min(_press, _cur) + 1, Math.Max(_press, _cur) + 1);
                    else MeasureClicked?.Invoke(_press + 1);
                    _press = -1; _moved = false; QueueRedraw();
                }
            }
            else if (e is InputEventMouseMotion mm && _press >= 0)
            {
                int c = MeasureAt(mm.Position.X);
                if (c != _press) _moved = true;
                _cur = c; QueueRedraw();
            }
        }
    }

    /// <summary>Chord diagram cards (used by the play screen and the chord trainer).</summary>
    public static class ChordCard
    {
        /// <summary>A card with the chord name and its diagram (thick string on the left). k = relative size of text and dots.</summary>
        public static void Draw(CanvasItem c, Rect2 r, SEvent ev0, bool isNow, double k, double flash = 0.0, bool stdOk = true, bool showNow = true)
        {
            var font = UiSkin.MainFont;
            var ev = ev0; bool otherPos = false;
            if (stdOk && Chords.Shapes.ContainsKey(ev0.Chord))
            {
                var std = ChordUtil.Standard(ev0.Chord);
                if (ChordUtil.ShapeKey(std) != ChordUtil.ShapeKey(ev0)) { ev = std; otherPos = true; }
            }
            c.DrawStyleBox(UiSkin.Box(isNow ? new Color(0.1f, 0.14f, 0.26f, 0.92f) : new Color(0.06f, 0.08f, 0.16f, 0.8f), isNow ? UiSkin.Accent : UiSkin.Border, 12, isNow ? 2 : 1, Vector4.Zero), r);
            if (flash > 0.0)
            {
                var gc = UiSkin.Green;
                for (int g = 0; g < 3; g++)
                    c.DrawStyleBox(UiSkin.Box(new Color(0, 0, 0, 0), new Color(gc, (float)(0.5 * flash / (1.0 + g))), 14, 3, Vector4.Zero), r.Grow((float)(2.0 + g * 5.0 * (1.0 - flash) + 3.0)));
                c.DrawStyleBox(UiSkin.Box(new Color(gc, (float)(0.22 * (1.0 - Math.Pow(1.0 - flash, 2.0)))), new Color(gc, (float)flash), 12, 3, Vector4.Zero), r);
            }
            var col = isNow ? UiSkin.Accent : UiSkin.Text;
            int fs = (int)Math.Round(28 * k);
            c.DrawString(font, new Vector2(r.Position.X, r.Position.Y + fs + 3), ev.Chord, HorizontalAlignment.Center, r.Size.X, fs, col);
            if (isNow && showNow) c.DrawString(font, new Vector2(r.Position.X, r.Position.Y + fs + 19), I18n.T("NOW"), HorizontalAlignment.Center, r.Size.X, 11, UiSkin.Dim);
            if (otherPos && isNow) c.DrawString(font, new Vector2(r.Position.X, r.End.Y - 8f), I18n.T("in the song: another position"), HorizontalAlignment.Center, r.Size.X, 10, UiSkin.Dim);
            var played = new Dictionary<int, SNote>();
            int minF = 99, maxF = 0;
            foreach (var nt in ev.Playable())
                if (nt.String >= 1 && nt.String <= 6)
                {
                    played[nt.String] = nt;
                    if (nt.Fret > 0) { minF = Math.Min(minF, nt.Fret); maxF = Math.Max(maxF, nt.Fret); }
                }
            int bas = 1;
            if (maxF > 4) bas = minF;
            double head = fs + (isNow && showNow ? 26.0 : 14.0);
            double inset = 16.0 + 6.0 * k;
            double gx0 = r.Position.X + inset, gx1 = r.End.X - inset;
            double sx = (gx1 - gx0) / 5.0;
            double avail = r.End.Y - (r.Position.Y + head + 14.0) - 8.0;
            double fy = Math.Min(sx * 1.25, avail / 4.0);
            double gw = sx * 5.0;
            gx0 = r.Position.X + (r.Size.X - gw) * 0.5; gx1 = gx0 + gw;
            double gy0 = r.Position.Y + head + 14.0;
            if (flash > 0.0)
            {
                int cs = (int)Math.Round((34 + 26 * flash) * k);
                c.DrawString(font, new Vector2(r.End.X - cs - 6f, r.Position.Y + cs + 2f), "✔", HorizontalAlignment.Center, cs, cs, new Color(UiSkin.Green, (float)Math.Min(1.0, flash * 1.6)));
            }
            double gy1 = gy0 + fy * 4.0;
            double lw = Math.Max(1.0, 1.5 * k);
            for (int f = 0; f < 5; f++)
            {
                bool nut = f == 0 && bas == 1;
                c.DrawLine(new Vector2((float)gx0, (float)(gy0 + f * fy)), new Vector2((float)gx1, (float)(gy0 + f * fy)), nut ? UiSkin.Text : UiSkin.Border.Lightened(0.25f), (float)(nut ? 4.0 * k : lw));
            }
            for (int si = 0; si < 6; si++)
                c.DrawLine(new Vector2((float)(gx0 + si * sx), (float)gy0), new Vector2((float)(gx0 + si * sx), (float)gy1), UiSkin.Dim.Darkened(0.2f), (float)lw);
            if (bas > 1)
                c.DrawString(font, new Vector2((float)(gx0 - 14.0 * k - 6), (float)(gy0 + fy * 0.5 + 5)), bas.ToString(), HorizontalAlignment.Right, (float)(14.0 * k + 6), (int)Math.Round(13 * k), UiSkin.Gold);
            double rad = Math.Min(fy * 0.4, sx * 0.4);
            for (int st = 1; st <= 6; st++)
            {
                double x = gx0 + (6 - st) * sx;
                if (!played.TryGetValue(st, out var nt))
                {
                    c.DrawString(font, new Vector2((float)(x - 6), (float)(gy0 - 5)), "×", HorizontalAlignment.Center, 12, (int)Math.Round(15 * k), UiSkin.Dim);
                    continue;
                }
                if (nt.Fret == 0) c.DrawArc(new Vector2((float)x, (float)(gy0 - 8 * k - 2)), (float)(4.5 * k + 1.0), 0, Mathf.Tau, 16, UiSkin.Text, 1.6f);
                else
                {
                    double y = gy0 + (nt.Fret - bas + 0.5) * fy;
                    var dc = Chords.StringColors["a"][st];
                    c.DrawCircle(new Vector2((float)x, (float)y), (float)rad, dc);
                    if (nt.Finger > 0 && rad > 6.0)
                    {
                        int tfs = (int)Math.Round(rad * 1.25);
                        c.DrawString(font, new Vector2((float)(x - rad), (float)(y + tfs * 0.36)), nt.Finger.ToString(), HorizontalAlignment.Center, (float)(rad * 2.0), tfs, new Color("#06101a"));
                    }
                }
            }
        }
    }

    /// <summary>Diagrams of the upcoming chords: the current one and the next ones.</summary>
    public partial class ChordPanel : Control
    {
        public SongPlayer Player;
        List<(int idx, bool now)> _items = new();
        string _cacheKey = "";
        bool _stdOk = true;
        readonly Dictionary<int, double> _celebrated = new();

        public void Celebrate(int idx) { _celebrated[idx] = Time.GetTicksMsec() / 1000.0; QueueRedraw(); }

        double FlashOf(int idx)
        {
            if (!_celebrated.TryGetValue(idx, out var t)) return 0.0;
            double a = 1.0 - (Time.GetTicksMsec() / 1000.0 - t) / 1.4;
            if (a <= 0.0) { _celebrated.Remove(idx); return 0.0; }
            return a;
        }

        public bool HasItems => _items.Count > 0;

        public void Refresh()
        {
            if (_celebrated.Count > 0) QueueRedraw();
            if (Player?.Track == null) { _items = new(); return; }
            var tr = Player.Track;
            _stdOk = ChordUtil.IsStandard(tr);
            var ev = tr.Events;
            double pos = Player.Pos;
            int cur = -1;
            int i = Player.BisectEvents(pos + 1) - 1;
            while (i >= 0)
            {
                if (ev[i].Chord != "" && ev[i].Playable().Count >= 3) { cur = i; break; }
                i--;
            }
            var items = new List<int>();
            if (cur >= 0) items.Add(cur);
            int j = Player.BisectEvents(pos + 1);
            string last = cur >= 0 ? ev[cur].Chord : "";
            while (j < ev.Count && items.Count < 4)
            {
                if (ev[j].Chord != "" && ev[j].Playable().Count >= 3 && ev[j].Chord != last) { items.Add(j); last = ev[j].Chord; }
                j++;
            }
            string key = string.Join(",", items) + "|" + cur;
            if (key != _cacheKey)
            {
                _cacheKey = key;
                _items = items.Select(k => (k, k == cur)).ToList();
                QueueRedraw();
            }
        }

        public override void _Draw()
        {
            if (Player?.Track == null || _items.Count == 0) return;
            var tr = Player.Track;
            float pad = 6f;
            int nNext = _items.Count - 1;
            float topH = (float)(Size.Y * (nNext > 0 ? 0.5 : 1.0)) - pad * 1.5f;
            var big = new Rect2(pad, pad, Size.X - pad * 2f, topH);
            ChordCard.Draw(this, big, tr.Events[_items[0].idx], _items[0].now, 1.0, FlashOf(_items[0].idx), _stdOk);
            if (nNext > 0)
            {
                int rows = nNext <= 2 ? 1 : 2;
                float cw = (Size.X - pad * 3f) / 2f;
                float y0 = big.End.Y + pad;
                float ch = (Size.Y - y0 - pad * rows) / rows;
                for (int k = 0; k < nNext; k++)
                {
                    var r = new Rect2(pad + (k % 2) * (cw + pad), y0 + (k / 2) * (ch + pad), cw, ch);
                    ChordCard.Draw(this, r, tr.Events[_items[k + 1].idx], false, 0.62, FlashOf(_items[k + 1].idx), _stdOk);
                }
            }
        }
    }

    /// <summary>Output level bar (peak + no-signal warning).</summary>
    public partial class MeterBar : Control
    {
        public AudioEngine Eng;
        public override void _Draw()
        {
            DrawRect(new Rect2(Vector2.Zero, Size), new Color(0, 0, 0, 0.45f));
            if (Eng == null) return;
            float pk = (float)Math.Clamp(Eng.OutPeak, 0.0, 1.0);
            var col = pk < 0.7f ? UiSkin.Green : pk < 0.95f ? UiSkin.Gold : UiSkin.Red;
            DrawRect(new Rect2(0, 0, Size.X * pk, Size.Y), col);
            bool silent = Time.GetTicksMsec() / 1000.0 - Math.Max(Eng.LastSignal, Eng.StartedAt) > 8.0;
            string t = silent && Eng.Running ? I18n.T("no input signal: is the cable plugged in? is the guitar volume up?") : (Eng.Running ? "" : I18n.T("audio off"));
            if (t != "") DrawString(UiSkin.MainFont, new Vector2(0, Size.Y - 4), t, HorizontalAlignment.Center, Size.X, 12, UiSkin.Text);
        }
    }

    public partial class GateBar : Control
    {
        public double Level, Gate;
        public override void _Draw()
        {
            DrawRect(new Rect2(Vector2.Zero, Size), new Color(0, 0, 0, 0.5f));
            DrawRect(new Rect2(0, 0, (float)(Size.X * Level), Size.Y), Level >= Gate ? UiSkin.Green : new Color("#8a7a5a"));
            DrawRect(new Rect2((float)(Size.X * Gate - 1.0), 0, 2f, Size.Y), Colors.White);
        }
    }

    /// <summary>Spectrogram that scrolls to the left (frequency vertical, logarithmic scale).</summary>
    public partial class SpectroView : Control
    {
        const int Cols = 360, Rows = 96;
        Image _img; ImageTexture _tex;
        public double SensDb = -85.0;

        public override void _Ready()
        {
            _img = Image.CreateEmpty(Cols, Rows, false, Image.Format.Rgb8);
            _img.Fill(UiSkin.Bg2);
            _tex = ImageTexture.CreateFromImage(_img);
        }

        Color ColorOf(double db)
        {
            double v = Math.Clamp((db - SensDb) / (-15.0 - SensDb), 0.0, 1.0);
            if (v < 0.5) return UiSkin.Bg2.Lerp(new Color("#7a2bd8"), (float)(v * 2.0));
            return new Color("#7a2bd8").Lerp(new Color("#7ff3ff"), (float)((v - 0.5) * 2.0));
        }

        public void Push(float[] col)
        {
            _img.BlitRect(_img, new Rect2I(1, 0, Cols - 1, Rows), new Vector2I(0, 0));
            for (int r = 0; r < Rows; r++)
            {
                int idx = Math.Clamp((int)((double)(Rows - 1 - r) / Rows * col.Length), 0, col.Length - 1);
                _img.SetPixel(Cols - 1, r, ColorOf(col[idx]));
            }
            _tex.Update(_img);
            QueueRedraw();
        }

        public override void _Draw()
        {
            DrawTextureRect(_tex, new Rect2(Vector2.Zero, Size), false);
            foreach (int f in new[] { 100, 200, 400, 800, 1600, 3200 })
            {
                float y = (float)(Size.Y * (1.0 - Math.Log(f / 70.0) / Math.Log(5000.0 / 70.0)));
                DrawLine(new Vector2(0, y), new Vector2(Size.X, y), new Color(1, 1, 1, 0.12f), 1f);
                DrawString(UiSkin.MainFont, new Vector2(3, y - 2), $"{f} Hz", HorizontalAlignment.Left, -1, 9, new Color(1, 1, 1, 0.5f));
            }
        }
    }

    /// <summary>Tuner needle: target note, deviation in cents and message.</summary>
    public partial class TunerView : Control
    {
        string _note = "—", _msg = "", _hz = ""; double? _cents; bool _ok;
        public override void _Ready() { CustomMinimumSize = new Vector2(480, 200); }

        public void SetState(string n, double? c, string m, bool ok = false, string hz = "") { _note = n; _cents = c; _msg = m; _ok = ok; _hz = hz; QueueRedraw(); }

        public override void _Draw()
        {
            var font = UiSkin.MainFont;
            DrawStyleBox(UiSkin.Box(UiSkin.Bg2, UiSkin.Border, 12, 1, Vector4.Zero), new Rect2(Vector2.Zero, Size));
            float cx = Size.X * 0.5f;
            DrawString(font, new Vector2(0, 58), _note, HorizontalAlignment.Center, Size.X, 54, _ok ? UiSkin.Green : UiSkin.Gold);
            float y = 90f, w = Size.X - 60f;
            DrawRect(new Rect2(30, y, w, 22), UiSkin.Field);
            DrawRect(new Rect2(cx - w * 0.05f, y, w * 0.1f, 22), new Color(UiSkin.Green, 0.35f));
            for (int k = -50; k <= 50; k += 10)
            {
                float x = cx + k / 50f * w * 0.5f;
                DrawLine(new Vector2(x, y), new Vector2(x, y + (k % 50 == 0 ? 22 : 8)), UiSkin.Dim, 1f);
            }
            DrawString(font, new Vector2(30, y + 40), I18n.T("flat ♭"), HorizontalAlignment.Left, -1, 12, UiSkin.Dim);
            DrawString(font, new Vector2(0, y + 40), I18n.T("in tune"), HorizontalAlignment.Center, Size.X, 12, UiSkin.Dim);
            DrawString(font, new Vector2(Size.X - 90, y + 40), I18n.T("sharp ♯"), HorizontalAlignment.Right, 60, 12, UiSkin.Dim);
            if (_cents is double cc)
            {
                float x = cx + (float)Math.Clamp(cc, -50, 50) / 50f * w * 0.5f;
                var col = Math.Abs(cc) <= 7 ? UiSkin.Green : Math.Abs(cc) <= 25 ? UiSkin.Orange : UiSkin.Red;
                DrawRect(new Rect2(x - 4, y - 8, 8, 38), col);
                DrawString(font, new Vector2(0, y - 14), I18n.F("%+.0f cents", cc), HorizontalAlignment.Center, Size.X, 14, col);
            }
            if (_hz != "") DrawString(font, new Vector2(0, y + 58), _hz, HorizontalAlignment.Center, Size.X, 12, UiSkin.Dim);
            DrawString(font, new Vector2(14, y + 78), _msg, HorizontalAlignment.Left, Size.X - 28, 14, UiSkin.Text);
        }
    }

    public class TrainerState
    {
        public List<(string name, string longName, string label, bool now)> Items = new();
        public int Bpc, Beat; public string Msg = ""; public Color Color = UiSkin.Text;
    }

    /// <summary>Chord-change trainer: two big diagrams, the beat and a message.</summary>
    public partial class TrainerView : Control
    {
        TrainerState _st;
        public override void _Ready() { CustomMinimumSize = new Vector2(560, 360); }
        public void SetState(TrainerState s) { _st = s; QueueRedraw(); }

        public override void _Draw()
        {
            DrawStyleBox(UiSkin.Box(UiSkin.Bg2, UiSkin.Border, 12, 1, Vector4.Zero), new Rect2(Vector2.Zero, Size));
            if (_st == null) return;
            var font = UiSkin.MainFont;
            float half = Size.X * 0.5f;
            for (int k = 0; k < _st.Items.Count; k++)
            {
                var it = _st.Items[k];
                var o = new Vector2(k * half, 0);
                DrawString(font, o + new Vector2(0, 18), it.label, HorizontalAlignment.Center, half, 12, UiSkin.Dim);
                ChordCard.Draw(this, new Rect2(o + new Vector2(10, 24), new Vector2(half - 20, Size.Y - 128)), ChordUtil.Standard(it.name), it.now, 1.0, 0, false, false);
                DrawString(font, o + new Vector2(0, Size.Y - 90), it.longName, HorizontalAlignment.Center, half, 12, UiSkin.Dim);
            }
            for (int b = 0; b < _st.Bpc; b++)
            {
                float x = Size.X * 0.5f + (b - (_st.Bpc - 1) * 0.5f) * 26f;
                DrawCircle(new Vector2(x, Size.Y - 64), 8f, b == _st.Beat ? UiSkin.Gold : UiSkin.Field);
            }
            DrawString(font, new Vector2(0, Size.Y - 30), _st.Msg, HorizontalAlignment.Center, Size.X, 17, _st.Color);
        }
    }
}
