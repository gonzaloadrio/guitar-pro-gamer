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

        public override void _Ready() { MouseFilter = MouseFilterEnum.Stop; CustomMinimumSize = new Vector2(0, 38); }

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
            double top = 21, h = 9; float labelEnd = 0;
            for (int i = 0; i < n; i++)
            {
                var m = tr.Measures[i];
                var r = new Rect2((float)(m0 + i * cw + 1), (float)top, (float)Math.Max(cw - 2, 1), (float)h);
                Color fill = i < curM ? new Color("#268ba3") : i == curM ? UiSkin.Accent : new Color("#2a405a");
                DrawRect(r, fill);
                if (i == curM)
                {
                    double frac = Math.Clamp((Player.Pos - m.Start) / Math.Max(m.Length, 1), 0.0, 1.0);
                    DrawRect(new Rect2(r.Position, new Vector2((float)(r.Size.X * frac), r.Size.Y)), new Color(1, 1, 1, 0.32f));
                }
                int pct = prog != null ? Cfg.EI(prog, m.Number.ToString()) : 0;
                if (pct > 0) DrawRect(new Rect2(r.Position.X, r.End.Y - 3, r.Size.X, 3), Heat(pct));
                if (selA >= 0 && i >= selA && i <= selB)
                {
                    DrawRect(r, new Color(UiSkin.Gold, 0.4f));
                    DrawRect(r, UiSkin.Gold, false, 1.5f);
                }
                if (m.Marker != "" && r.Position.X >= labelEnd)
                {
                    var name = I18n.Marker(m.Marker);
                    DrawString(font, new Vector2(r.Position.X, 14), name, HorizontalAlignment.Left, Size.X - r.Position.X, 13, UiSkin.Cyan);
                    labelEnd = r.Position.X + font.GetStringSize(name, fontSize: 13).X + 12;
                }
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
        public static void Draw(CanvasItem c, Rect2 r, SEvent ev, bool isNow, double k, double flash = 0.0, bool fingers = true, bool menu = false)
        {
            var font = UiSkin.MainFont;
            if (menu)
                c.DrawStyleBox(UiSkin.Box(isNow ? Stage.Field : Stage.Well, isNow ? Stage.Mint : Stage.Rule, 3, isNow ? 2 : 1, Vector4.Zero), r);
            else
                c.DrawStyleBox(UiSkin.Box(isNow ? new Color(0.1f, 0.14f, 0.26f, 0.92f) : new Color(0.06f, 0.08f, 0.16f, 0.8f), isNow ? UiSkin.Accent : UiSkin.Border, 12, isNow ? 2 : 1, Vector4.Zero), r);
            if (flash > 0.0)
            {
                var gc = UiSkin.Green;
                for (int g = 0; g < 3; g++)
                    c.DrawStyleBox(UiSkin.Box(new Color(0, 0, 0, 0), new Color(gc, (float)(0.5 * flash / (1.0 + g))), 14, 3, Vector4.Zero), r.Grow((float)(2.0 + g * 5.0 * (1.0 - flash) + 3.0)));
                c.DrawStyleBox(UiSkin.Box(new Color(gc, (float)(0.22 * (1.0 - Math.Pow(1.0 - flash, 2.0)))), new Color(gc, (float)flash), 12, 3, Vector4.Zero), r);
            }
            var col = menu ? (isNow ? Stage.Mint : Stage.Paper) : (isNow ? UiSkin.Accent : UiSkin.Text);
            int fs = (int)Math.Round(28 * k);
            c.DrawString(font, new Vector2(r.Position.X, r.Position.Y + fs + 3), ev.Chord, HorizontalAlignment.Center, r.Size.X, fs, col);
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
            double head = fs + 14.0;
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
                    var dc = Chords.StringColors[Cfg.GetS("colors", "a")][st];
                    c.DrawCircle(new Vector2((float)x, (float)y), (float)rad, dc);
                    if (nt.Finger > 0 && rad > 6.0 && fingers)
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
        SEvent target, next;
        int targetIndex = -1, loopEnd;
        double flashUntil;
        public bool HasItems => target != null;
        public void Celebrate(int idx)
        {
            if (idx == targetIndex) flashUntil = SongPlayer.NowS() + 0.5;
        }

        public void Refresh()
        {
            var tr = Player.Track;
            if (tr == null) { target = null; return; }
            int i = Player.Waiting ? Player.Ei : Player.BisectEvents(Player.Pos - 1);
            // Keep the just-struck shape visible through its sustain.
            if (!Player.WaitMode && i > 0 && tr.Events[i-1].Tick + tr.Events[i-1].Dur > Player.Pos) i--;
            while (i < tr.Events.Count && !tr.Events[i].Notes.Any(n => n.Playable)) i++;
            if (i >= tr.Events.Count || (Player.HasLoop && tr.Events[i].Tick >= Player.Loop.b)) { target = null; return; }
            if (target != tr.Events[i] || targetIndex != i || loopEnd != Player.Loop.b)
            {
                loopEnd = Player.Loop.b; targetIndex = i; target = tr.Events[i]; next = null;
                bool chord = target.Playable().Count > 1;
                string shape = ChordUtil.ShapeKey(target);
                for (int j = i + 1; j < tr.Events.Count; j++)
                {
                    var candidate = tr.Events[j];
                    if (Player.HasLoop && candidate.Tick >= Player.Loop.b) break;
                    if (!candidate.Notes.Any(n => n.Playable)) continue;
                    if (chord && ChordUtil.ShapeKey(candidate) == shape) continue;
                    next = candidate; break;
                }
            }
            QueueRedraw();
        }

        void LabelAt(string text, float y, int size, Color color, float x = 0) =>
            DrawString(UiSkin.MainFont, new Vector2(x, y), text, HorizontalAlignment.Left, Size.X - x, size, color);

        public override void _Draw()
        {
            if (target == null || Player.Track == null) return;
            var notes = target.Playable();
            bool chord = notes.Count > 1;
            LabelAt(I18n.T(Player.Playing && Player.Waiting ? "PLAY NOW" : "TARGET"), 14, 14, UiSkin.Cyan);
            float h = Math.Min(205, Size.Y - 92);
            if (chord)
            {
                ChordCard.Draw(this, new Rect2(0, 26, Size.X, h), target, true, 1.08,
                    Math.Clamp((flashUntil - SongPlayer.NowS()) * 2, 0, 1), Cfg.GetB("fingers", true));
            }
            else
            {
                var n = notes[0];
                var color = Chords.StringColors[Cfg.GetS("colors", "a")].GetValueOrDefault(n.String, UiSkin.Cyan);
                LabelAt(Chords.MidiName(n.Target), 74, 48, color);
                LabelAt(I18n.F("String %d", n.String), 108, 23, Colors.White);
                LabelAt((n.Fret == 0 ? I18n.T("Open string") : I18n.F("Fret %d", n.Fret)) + (n.Bend > 0 ? "  " + Highway3D.BendLabel(n.Bend) : ""), 139, 23, Colors.White);
                h = 126;
            }
            string how = Technique.Describe(notes);
            if (how != "")
            {
                DrawMultilineString(UiSkin.MainFont, new Vector2(0, h + 36), how, HorizontalAlignment.Left, Size.X, 15, 2, UiSkin.Cyan);
                h += 40;
            }
            if (next == null) return;
            float y = h + 45;
            DrawLine(new Vector2(0, y), new Vector2(Size.X, y), UiSkin.Border);
            LabelAt(I18n.T(chord ? "NEXT CHANGE" : "NEXT"), y + 23, 13, UiSkin.Dim.Lightened(0.35f));
            var ns = next.Playable();
            string text = ns.Count == 1 ? I18n.F("String %d · fret %d", ns[0].String, ns[0].Fret) :
                next.Chord != "" ? next.Chord : I18n.F("%d strings", ns.Count);
            LabelAt(text, y + 51, ns.Count == 1 ? 17 : 24, UiSkin.Text);
        }
    }

    /// <summary>Input peak, with extra resolution at quiet levels.</summary>
    public partial class MeterBar : Control
    {
        public AudioEngine Eng;
        public override void _Draw()
        {
            float level = (float)Math.Sqrt(Math.Clamp(Eng?.InPeak ?? 0, 0, 1));
            for (int i = 0; i < 16; i++)
            {
                Color lit = i >= 14 ? UiSkin.Red : i >= 11 ? UiSkin.Gold : UiSkin.Accent;
                DrawRect(new Rect2(i * Size.X / 16, 0, Size.X / 16 - 2, Size.Y), i < level * 16 ? lit : UiSkin.Border);
            }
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

    public partial class TunerView : Control
    {
        string _title = "", _target = "", _action = "", _help = "";
        Color _color;
        double? _cents;
        double _progress;
        bool[] _done = new bool[6];
        int _step;
        readonly InstrumentModel _model = new(true);
        readonly SubViewport _preview;
        public TunerView()
        {
            CustomMinimumSize = new Vector2(0, 306);
            _preview = new SubViewport
            {
                Size = new(896, 432), TransparentBg = true, OwnWorld3D = true,
                Msaa3D = Viewport.Msaa.Msaa2X, RenderTargetUpdateMode = SubViewport.UpdateMode.Once
            };
            AddChild(_preview);
            _preview.AddChild(_model.Root);
            _model.Root.RotationDegrees = new Vector3(-12, 0, 0);
            _preview.AddChild(new Camera3D { Projection = Camera3D.ProjectionType.Orthogonal,
                KeepAspect = Camera3D.KeepAspectEnum.Width, Size = 8.4f, Position = new(0,0,8), Current = true });
        }

        public void SetState(string title, string target, string action, string help, Color color, double? cents, double progress)
        {
            _title = title; _target = target; _action = action; _help = help;
            _color = color; _cents = cents; _progress = progress;
            QueueRedraw();
        }

        public void SetScene(bool[] done, int step)
        {
            _done = done; _step = step;
            for (int i=0;i<6;i++)
            {
                bool active = i == step && !done[i];
                _model.SetString(i, active ? Stage.Mint : done[i] ? UiSkin.Green : new Color("#acb4c3"), active);
            }
            // The gauge changes continuously, but the guitar only changes on a new string.
            _preview.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
            QueueRedraw();
        }

        public override void _Draw()
        {
            var font = Stage.Body; var bold = Stage.Display;
            DrawStyleBox(UiSkin.Box(Stage.Well, Stage.Rule, 3, 1, Vector4.Zero), new Rect2(Vector2.Zero, Size));
            DrawTextureRect(_preview.GetTexture(), new Rect2(6,2,448,216), false);
            for (int i=0;i<6;i++)
            {
                bool active = i == _step && !_done[i];
                Color col = active ? Stage.Mint : _done[i] ? UiSkin.Green : Stage.Paper;
                float px = 230 + InstrumentModel.PostX(i)*448/8.4f;
                float py = i<3 ? 14 : 204;
                if (active) DrawCircle(new(px,py), 11, col);
                DrawString(bold, new(px-12,py+5), (6-i).ToString(), HorizontalAlignment.Center, 24, 15, active ? Stage.Well : col);
            }
            float x0 = 474, width = Size.X - x0 - 20;
            DrawString(font, new Vector2(x0, 32), _title, HorizontalAlignment.Left, width, 16, Stage.Paper);
            DrawString(bold, new Vector2(x0, 73), _action, HorizontalAlignment.Left, width, 29, _color);
            DrawMultilineString(font, new Vector2(x0, 104), _help, HorizontalAlignment.Left, width, 16, 5, Stage.Paper);
            DrawString(font, new Vector2(x0, 202), _target, HorizontalAlignment.Left, width, 15, Stage.Mint);
            if (_done.All(d => d))
            {
                float cell = (Size.X - 64) / 6;
                for (int i = 0; i < 6; i++)
                    DrawLine(new(32 + i*cell, 252), new(26 + (i+1)*cell, 252), UiSkin.Green, 8);
                return;
            }
            float cx = Size.X / 2, half = cx - 32;
            const float y = 247;
            DrawLine(new(32, y), new(Size.X - 32, y), Stage.Field, 12);
            float zone = half * TuningGuide.Tolerance / 50;
            DrawLine(new(cx-zone, y), new(cx+zone, y), new Color(UiSkin.Green, 0.45f), 12);
            for (int k = -10; k <= 10; k++)
            {
                float x = cx + k * half / 10;
                DrawLine(new(x, y-12), new(x, y-(k%5 == 0 ? 21 : 16)), k == 0 ? UiSkin.Green : Stage.Muted, 2);
            }
            if (_cents is double offset)
            {
                // Keep small offsets readable while still showing which way large offsets move.
                double ratio = Math.Abs(offset) / TuningGuide.Tolerance;
                double maxRatio = (double)TuningGuide.AdjustmentLimit / TuningGuide.Tolerance;
                float distance = ratio <= 1 ? zone * (float)ratio : zone + (half - zone) * (float)(Math.Log(ratio) / Math.Log(maxRatio));
                float x = cx + Math.Sign(offset) * distance;
                DrawLine(new(x, y-16), new(x, y+10), _color, 4);
                DrawCircle(new(x, y), 8, _color);
                if (Math.Abs(offset) <= TuningGuide.Tolerance)
                {
                    DrawLine(new(x0+144, 196), new(Size.X-24, 196), Stage.Field, 8);
                    DrawLine(new(x0+144, 196), new(x0+144+(width-148)*(float)_progress, 196), UiSkin.Green, 8);
                }
            }
            DrawString(font, new(32, 284), I18n.T("Too low"), HorizontalAlignment.Left, -1, 14, Stage.Muted);
            DrawString(bold, new(0, 284), I18n.T("Aim here"), HorizontalAlignment.Center, Size.X, 15, UiSkin.Green);
            DrawString(font, new(Size.X-232, 284), I18n.T("Too high"), HorizontalAlignment.Right, 200, 14, Stage.Muted);
        }
    }

    public class TrainerState
    {
        public List<(string name, string longName, string label, bool now)> Items = new();
        public int Bpc, Beat; public string Msg = ""; public Color Color = Stage.Paper;
    }

    /// <summary>Chord-change trainer: two big diagrams, the beat and a message.</summary>
    public partial class TrainerView : Control
    {
        TrainerState _st;
        public override void _Ready() { CustomMinimumSize = new Vector2(560, 360); }
        public void SetState(TrainerState s) { _st = s; QueueRedraw(); }

        public override void _Draw()
        {
            DrawStyleBox(UiSkin.Box(Stage.Well, Stage.Rule, 3, 1, Vector4.Zero), new Rect2(Vector2.Zero, Size));
            if (_st == null) return;
            var font = Stage.Body;
            float half = Size.X * 0.5f;
            for (int k = 0; k < _st.Items.Count; k++)
            {
                var it = _st.Items[k];
                var o = new Vector2(k * half, 0);
                DrawString(Stage.Display, o + new Vector2(0, 18), it.label.ToUpperInvariant(), HorizontalAlignment.Center, half, 17, Stage.Muted);
                ChordCard.Draw(this, new Rect2(o + new Vector2(10, 24), new Vector2(half - 20, Size.Y - 128)), ChordUtil.Standard(it.name), it.now, 1.0, menu: true);
                DrawString(font, o + new Vector2(0, Size.Y - 90), it.longName, HorizontalAlignment.Center, half, 12, Stage.Muted);
            }
            for (int b = 0; b < _st.Bpc; b++)
            {
                float x = Size.X * 0.5f + (b - (_st.Bpc - 1) * 0.5f) * 26f;
                DrawCircle(new Vector2(x, Size.Y - 64), 8f, b == _st.Beat ? Stage.Gold : Stage.Field);
            }
            DrawString(font, new Vector2(0, Size.Y - 30), _st.Msg, HorizontalAlignment.Center, Size.X, 17, _st.Color);
        }
    }
}
