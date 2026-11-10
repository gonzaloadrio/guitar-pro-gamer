using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace GuitarProGamer
{
    /// <summary>The 3D note highway (Rocksmith-style): notes travel along a fretboard towards a hit plane.
    /// X = fret, Y = string, Z = time. The camera glides along the neck following the notes about to come.</summary>
    public partial class Highway3D : Node3D
    {
        public SongPlayer Player; public GameSession Sess; public AudioEngine Engine;
        public bool Arrows = true, Strum = true, ShowChords = true, Fingers = true, ThickTop = true;
        public string Colors = "a";
        public double Zoom = 1.0;
        public double FlashUntil;

        // --- geometry (world units)
        const double FW = 1.15;                 // width of a fret
        const double YTop = 2.3, YStep = 0.46; // top string height / spacing
        const double Far = 27.0;                // far visible distance
        const double ZPerBeat = 5.2;
        const int MaxFret = 24;
        public double Zk => ZPerBeat / SongModel.TPQ * Zoom;      // world units per tick
        public double HorizonTicks => Far / Zk;

        Camera3D _cam;
        public double CamCenter = 4.0, CamSpan = 7.0;
        MeshInstance3D _backdrop; ShaderMaterial _backMat;
        readonly List<MeshInstance3D> _wires = new(); readonly List<Label3D> _fretLabels = new();
        readonly List<MeshInstance3D> _lanes = new();
        MeshInstance3D _hitFrame; ShaderMaterial _hitFrameMat; MeshInstance3D _floor; ShaderMaterial _floorMat;
        readonly List<MeshInstance3D> _stringBars = new(); readonly List<ShaderMaterial> _stringMats = new();
        readonly List<MeshInstance3D> _glowLines = new(); readonly List<ShaderMaterial> _glowMats = new();
        readonly Dictionary<int, (double t, Color c)> _glow = new();
        readonly List<GemSlot> _gems = new(); readonly List<EventSlot> _evs = new();
        readonly List<BeatSlot> _beats = new();
        readonly List<(MeshInstance3D m, ShaderMaterial mat)> _targets = new();
        readonly List<RingSlot> _rings = new(); int _ringNext;
        readonly List<CpuParticles3D> _bursts = new(); int _burstNext;
        CpuParticles3D _ambient;
        Font _numFont, _textFont;
        int _fxSeen;
        (int combo, double t) _mile = (0, -10);
        public int StringCount = 6; bool _camReady;
        double _lastNow;

        class GemSlot { public Node3D Root; public MeshInstance3D Body, Sustain; public ShaderMaterial BodyMat, SusMat; public Label3D Num, Finger; }
        class EventSlot { public Node3D Root; public MeshInstance3D Frame; public ShaderMaterial FrameMat; public Label3D Chord, Stroke, Move; }
        class BeatSlot { public MeshInstance3D M; public ShaderMaterial Mat; public Label3D Num; }
        class RingSlot { public MeshInstance3D M; public ShaderMaterial Mat; public double T0 = -10, Dur = 0.5; }

        static Shader Sh(string n) => GD.Load<Shader>($"res://shaders/{n}.gdshader");
        static ShaderMaterial Mat(string n)
        {
            var m = new ShaderMaterial { Shader = Sh(n) };
            return m;
        }
        static QuadMesh Quad(float w = 1, float h = 1) => new() { Size = new Vector2(w, h) };

        // ---------------------------------------------------------------- geometry helpers
        public double FretX(double fret) => (fret - 0.5) * FW;
        double RowY(int s, int n)
        {
            double step = n <= 1 ? YStep : Math.Min(YStep * 1.25, YStep * 5.0 / (n - 1));
            int row = ThickTop ? (n - s) : (s - 1);
            double top = YTop - (5 - (n - 1)) * 0.0;
            return top - row * step;
        }
        Color col_(int s) => StrCol(s);
        Color StrCol(int s) => Chords.StringColors[Colors].TryGetValue(s, out var c) ? c : new Color("#9a9a9a");

        public override void _Ready()
        {
            _numFont = new SystemFont { FontNames = new[] { "Inter", "Noto Sans", "DejaVu Sans" }, FontWeight = 800 };
            _textFont = new SystemFont { FontNames = new[] { "Inter", "Noto Sans", "DejaVu Sans" }, FontWeight = 700 };
            BuildEnvironment();
            BuildStatic();
        }

        void BuildEnvironment()
        {
            var env = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color("#04060e"),
                AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = Colors_White(0.5f),
            };
            AddChild(new WorldEnvironment { Environment = env });
            _cam = new Camera3D { Fov = 56, Near = 0.1f, Far = 200f, Current = true };
            AddChild(_cam);
            _backdrop = new MeshInstance3D { Mesh = Quad(280, 120), Position = new Vector3(0, 20, -80) };
            _backMat = Mat("backdrop");
            _backdrop.MaterialOverride = _backMat;
            AddChild(_backdrop);
        }

        static Color Colors_White(float a) => new(a, a, a);

        void BuildStatic()
        {
            // fret wires on the hit plane + numbers under them, and receding lanes on the floor
            for (int f = 0; f <= MaxFret; f++)
            {
                var w = new MeshInstance3D { Mesh = Quad(0.06f, 2.85f), Position = new Vector3((float)(f * FW), 0.95f, 0) };
                var m = Mat("fade_glow"); m.RenderPriority = 4;
                m.SetShaderParameter("color", new Color(0.35f, 0.9f, 1f, 0.9f)); m.SetShaderParameter("intensity", 1.1f);
                w.MaterialOverride = m; AddChild(w); _wires.Add(w);
                var lane = new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.035f, 0.02f, (float)Far) }, Position = new Vector3((float)(f * FW), -0.3f, (float)(-Far / 2.0)) };
                var lm = Mat("fade_glow");
                lm.SetShaderParameter("color", new Color(0.3f, 0.75f, 1f, 0.55f)); lm.SetShaderParameter("intensity", 0.9f);
                lane.MaterialOverride = lm; AddChild(lane); _lanes.Add(lane);
                if (f >= 1)
                {
                    bool dot = f is 3 or 5 or 7 or 9 or 12 or 15 or 17 or 19 or 21 or 24;
                    var lbl = new Label3D
                    {
                        Text = f.ToString(), Font = _numFont, FontSize = 96, PixelSize = 0.0062f, Modulate = dot ? new Color("#ffcf4a") : new Color("#ff9d2e"),
                        OutlineSize = 14, OutlineModulate = new Color(0, 0, 0, 0.8f), Shaded = false, DoubleSided = true,
                        Position = new Vector3((float)FretX(f), -0.85f, 0.15f), NoDepthTest = true, FixedSize = false
                    };
                    AddChild(lbl); _fretLabels.Add(lbl);
                }
            }
            // translucent neck under the notes
            _floorMat = Mat("floor"); _floorMat.RenderPriority = -2;
            _floor = new MeshInstance3D { Mesh = Quad(1, 1), MaterialOverride = _floorMat, RotationDegrees = new Vector3(-90, 0, 0) };
            AddChild(_floor);
            // hit frame
            _hitFrame = new MeshInstance3D { Mesh = Quad(), Position = new Vector3(0, 1.0f, 0.02f) };
            _hitFrameMat = Mat("frame"); _hitFrameMat.RenderPriority = 4;
            _hitFrameMat.SetShaderParameter("color", new Color(0.3f, 0.9f, 1f, 1f)); _hitFrameMat.SetShaderParameter("fill", 0.05f); _hitFrameMat.SetShaderParameter("border", 0.07f);
            _hitFrame.MaterialOverride = _hitFrameMat; AddChild(_hitFrame);
            // strings (bars on the hit plane) and strum glow
            for (int s = 1; s <= 6; s++)
            {
                var bar = new MeshInstance3D { Mesh = Quad() };
                var bm = Mat("fade_glow"); bm.RenderPriority = 3; bar.MaterialOverride = bm; AddChild(bar); _stringBars.Add(bar); _stringMats.Add(bm);
                var gl = new MeshInstance3D { Mesh = Quad() };
                var gm = Mat("fade_glow"); gm.RenderPriority = 5; gl.MaterialOverride = gm; gl.Visible = false; AddChild(gl); _glowLines.Add(gl); _glowMats.Add(gm);
            }
            // ambient floating sparks
            _ambient = new CpuParticles3D
            {
                Amount = 90, Lifetime = 9, Preprocess = 9, EmissionShape = CpuParticles3D.EmissionShapeEnum.Box, EmissionBoxExtents = new Vector3(16, 4, 16),
                Direction = Vector3.Up, Spread = 20, InitialVelocityMin = 0.15f, InitialVelocityMax = 0.5f, Gravity = Vector3.Zero, Position = new Vector3(0, 3, -12),
                Mesh = new SphereMesh { Radius = 0.05f, Height = 0.1f, RadialSegments = 6, Rings = 3 },
                MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, VertexColorUseAsAlbedo = true, AlbedoColor = new Color(0.6f, 1f, 0.9f, 0.7f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha }
            };
            AddChild(_ambient);
            for (int i = 0; i < 14; i++)
            {
                var p = NewBurst(); AddChild(p); _bursts.Add(p);
            }
            for (int i = 0; i < 20; i++)
            {
                var m = Mat("ring"); m.RenderPriority = 9; var q = new MeshInstance3D { Mesh = Quad(2.2f, 2.2f), MaterialOverride = m, Visible = false };
                AddChild(q); _rings.Add(new RingSlot { M = q, Mat = m });
            }
        }

        CpuParticles3D NewBurst()
        {
            var g = new Gradient();
            g.SetColor(0, new Color(1, 1, 1, 1)); g.SetColor(1, new Color(1, 1, 1, 0));
            return new CpuParticles3D
            {
                Emitting = false, OneShot = true, Explosiveness = 1f, Amount = 22, Lifetime = 0.7, Direction = new Vector3(0, 0.6f, 1), Spread = 80,
                InitialVelocityMin = 1.5f, InitialVelocityMax = 5.5f, Gravity = new Vector3(0, -5f, 0), ColorRamp = g,
                Mesh = new SphereMesh { Radius = 0.045f, Height = 0.09f, RadialSegments = 6, Rings = 3 },
                MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, VertexColorUseAsAlbedo = true, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, BlendMode = BaseMaterial3D.BlendModeEnum.Add },
                ScaleAmountMin = 0.6f, ScaleAmountMax = 1.6f
            };
        }

        // ---------------------------------------------------------------- pools
        GemSlot Gem(int i)
        {
            while (_gems.Count <= i)
            {
                var g = new GemSlot { Root = new Node3D() };
                g.BodyMat = Mat("gem"); g.BodyMat.RenderPriority = 6;   // above the strings and fret wires of the hit plane
                g.Body = new MeshInstance3D { Mesh = new QuadMesh { Size = new Vector2(1, 1) }, MaterialOverride = g.BodyMat };
                g.Root.AddChild(g.Body);
                g.SusMat = Mat("fade_glow"); g.SusMat.RenderPriority = 0;
                g.Sustain = new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(1, 1, 1) }, MaterialOverride = g.SusMat };
                g.Root.AddChild(g.Sustain);
                g.Num = new Label3D { Font = _numFont, FontSize = 90, PixelSize = 0.0042f, OutlineSize = 16, Shaded = false, DoubleSided = true, Position = new Vector3(0, 0, 0.02f), RenderPriority = 8, OutlineRenderPriority = 7 };
                g.Root.AddChild(g.Num);
                g.Finger = new Label3D { Font = _numFont, FontSize = 70, PixelSize = 0.0034f, OutlineSize = 10, Shaded = false, DoubleSided = true, Modulate = Colors_White(1), RenderPriority = 8, OutlineRenderPriority = 7 };
                g.Root.AddChild(g.Finger);
                AddChild(g.Root); _gems.Add(g);
            }
            return _gems[i];
        }

        EventSlot Ev(int i)
        {
            while (_evs.Count <= i)
            {
                var e = new EventSlot { Root = new Node3D(), FrameMat = Mat("frame") }; e.FrameMat.RenderPriority = 1;
                e.Frame = new MeshInstance3D { Mesh = Quad(), MaterialOverride = e.FrameMat };
                e.Root.AddChild(e.Frame);
                e.Chord = new Label3D { Font = _textFont, FontSize = 90, PixelSize = 0.0052f, OutlineSize = 12, Shaded = false, DoubleSided = true, Modulate = UiSkin.Cyan };
                e.Stroke = new Label3D { Font = _textFont, FontSize = 70, PixelSize = 0.004f, OutlineSize = 8, Shaded = false, DoubleSided = true, Modulate = UiSkin.Stroke };
                e.Move = new Label3D { Font = _textFont, FontSize = 70, PixelSize = 0.0036f, OutlineSize = 8, Shaded = false, DoubleSided = true, Modulate = UiSkin.Cyan };
                e.Root.AddChild(e.Chord); e.Root.AddChild(e.Stroke); e.Root.AddChild(e.Move);
                AddChild(e.Root); _evs.Add(e);
            }
            return _evs[i];
        }

        BeatSlot Beat(int i)
        {
            while (_beats.Count <= i)
            {
                var b = new BeatSlot { Mat = Mat("fade_glow") };
                b.M = new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(1, 0.012f, 0.05f) }, MaterialOverride = b.Mat };
                b.Num = new Label3D { Font = _textFont, FontSize = 64, PixelSize = 0.006f, OutlineSize = 8, Shaded = false, DoubleSided = true, Modulate = new Color(1, 1, 1, 0.7f), RotationDegrees = new Vector3(-90, 0, 0) };
                b.M.AddChild(b.Num);
                AddChild(b.M); _beats.Add(b);
            }
            return _beats[i];
        }

        // ---------------------------------------------------------------- per frame
        public override void _Process(double dt)
        {
            if (!Visible || _cam == null) return;
            var tr = Player?.Track;
            double now = Time.GetTicksMsec() / 1000.0;
            double lat = Engine != null ? Engine.OutputLatency() : 0.0;
            double pos = tr != null ? Player.VisualPos(lat) : 0.0;
            if (_drag && tr != null) pos = Player.Pos;
            int n = tr?.Tuning.Count ?? 6;
            StringCount = n;
            double zk = Zk;
            UpdateCamera(tr, pos, dt);
            double halfW = HalfW();
            double cx = FretX(CamCenter);
            double streak = Sess != null ? Math.Clamp(Sess.Combo / 40.0, 0.0, 1.0) : 0.0;
            double fl = Math.Clamp((FlashUntil - now) / 0.35, 0.0, 1.0);
            // backdrop energy
            _backMat.SetShaderParameter("energy", (float)(0.25 + 0.75 * streak));
            _backMat.SetShaderParameter("pulse", (float)fl);
            _backdrop.Position = new Vector3((float)cx, 20, -80);
            // static pieces follow the window
            for (int f = 0; f <= MaxFret; f++)
            {
                double x = f * FW;
                bool vis = Math.Abs(x - cx) <= halfW + 0.02;
                _wires[f].Visible = vis; _lanes[f].Visible = vis;
            }
            for (int f = 1; f <= MaxFret; f++)
            {
                var l = _fretLabels[f - 1];
                l.Visible = Math.Abs(FretX(f) - cx) <= halfW;
            }
            _hitFrame.Position = new Vector3((float)cx, 1.0f + (float)((n - 6) * 0.0), 0.02f);
            double fh = 2.9, fwid = halfW * 2;
            _hitFrame.Scale = new Vector3((float)fwid, (float)fh, 1);
            _hitFrameMat.SetShaderParameter("aspect", new Vector2((float)fwid, (float)fh));
            var heat = UiSkin.Accent.Lerp(UiSkin.Orange, (float)streak);
            heat = heat.Lerp(Colors_White(1), (float)(fl * 0.5));
            _hitFrameMat.SetShaderParameter("color", heat);
            _hitFrameMat.SetShaderParameter("intensity", (float)(1.0 + 0.8 * fl + 0.4 * streak));
            // neck
            _floor.Position = new Vector3((float)cx, -0.28f, (float)(-Far / 2.0 + 0.4));
            _floor.Scale = new Vector3((float)(halfW * 2), (float)(Far + 0.8), 1);
            _floorMat.SetShaderParameter("strength", (float)(0.85 + 0.3 * streak + 0.25 * fl));
            _floorMat.SetShaderParameter("color", UiSkin.Accent.Darkened(0.4f).Lerp(UiSkin.Violet.Darkened(0.2f), (float)streak));
            // strings
            for (int s = 1; s <= 6; s++)
            {
                bool active = s <= n;
                _stringBars[s - 1].Visible = active;
                if (!active) { _glowLines[s - 1].Visible = false; continue; }
                double y = RowY(s, n);
                var c = StrCol(s);
                double th = 0.035 + 0.075 * (double)s / 6.0;
                _stringBars[s - 1].Position = new Vector3((float)cx, (float)y, 0.0f);
                _stringBars[s - 1].Scale = new Vector3((float)(halfW * 2), (float)th, 1);
                _stringMats[s - 1].SetShaderParameter("color", new Color(c, 0.95f));
                _stringMats[s - 1].SetShaderParameter("intensity", (float)(1.0 + 0.4 * streak));
                _stringMats[s - 1].SetShaderParameter("fade_near", 100f); _stringMats[s - 1].SetShaderParameter("fade_far", 200f);
                var gl = _glowLines[s - 1];
                if (_glow.TryGetValue(s, out var g))
                {
                    double ga = Math.Clamp(1.0 - (now - g.t) / 0.45, 0.0, 1.0);
                    gl.Visible = ga > 0.0;
                    if (ga > 0.0)
                    {
                        gl.Position = new Vector3((float)cx, (float)y, 0.03f);
                        gl.Scale = new Vector3((float)(halfW * 2), (float)(0.22 + 0.5 * (1.0 - ga)), 1);
                        _glowMats[s - 1].SetShaderParameter("color", new Color(g.c, (float)ga));
                        _glowMats[s - 1].SetShaderParameter("intensity", 2.2f);
                        _glowMats[s - 1].SetShaderParameter("edge_soft", 0.5f);
                        _glowMats[s - 1].SetShaderParameter("fade_near", 100f); _glowMats[s - 1].SetShaderParameter("fade_far", 200f);
                    }
                }
                else gl.Visible = false;
            }
            if (tr == null) { HideFrom(0, 0, 0, 0); return; }
            // ------------------------------------------------ beats and measures
            int bi = 0;
            foreach (var m in tr.Measures)
            {
                double mEnd = m.Start + m.Length;
                if (mEnd < pos - 400) continue;
                if (m.Start > pos + HorizonTicks) break;
                int bs = SongModel.TPQ * 4 / m.Den;
                for (int b = 0; b < m.Num; b++)
                {
                    double t = m.Start + b * bs;
                    double z = -(t - pos) * zk;
                    if (z > 0.8 || z < -Far) continue;
                    var s = Beat(bi++);
                    bool bar = b == 0;
                    s.M.Visible = true;
                    s.M.Position = new Vector3((float)cx, -0.3f, (float)z);
                    s.M.Scale = new Vector3((float)(halfW * 2), 1, bar ? 1.8f : 0.7f);
                    s.Mat.SetShaderParameter("color", bar ? new Color(0.7f, 0.9f, 1f, 0.95f) : new Color(0.35f, 0.6f, 0.9f, 0.55f));
                    s.Mat.SetShaderParameter("intensity", bar ? 1.4f : 0.8f);
                    s.Mat.SetShaderParameter("fade_near", 2f); s.Mat.SetShaderParameter("fade_far", (float)Far);
                    s.Num.Visible = bar;
                    if (bar) { s.Num.Text = m.Number.ToString(); s.Num.Position = new Vector3((float)(-halfW + 0.5), 0.02f, -0.15f); }
                }
            }
            for (int i = bi; i < _beats.Count; i++) _beats[i].M.Visible = false;
            // ------------------------------------------------ notes
            double tLo = pos - 600, tHi = pos + HorizonTicks;
            int i0 = Player.BisectEvents(tLo - 960.0);
            int gi = 0, ei = 0, ti = 0;
            double lastLabelZ = 1e9;
            var evs = tr.Events;
            for (int i = i0; i < evs.Count; i++)
            {
                var ev = evs[i];
                if (ev.Tick > tHi) break;
                double z = -(ev.Tick - pos) * zk;
                Sess.Results.TryGetValue(i, out var res);
                string grade = res?.Grade;
                bool hit = grade != null && grade != "miss" && grade != "wrong";
                bool isWait = Player.Waiting && i == Player.Ei;
                double alpha = 1.0;
                if (z > 0.05 && !isWait) alpha = Math.Clamp(1.0 - (z - 0.05) / 0.5, 0.0, 1.0);   // solid until it crosses the hit plane
                if (z > 0.35 && res == null) alpha = 0;
                if (hit && z > -0.05) continue;       // a hit note explodes into the effects at the hit plane
                if (hit && z > -6) { alpha *= 0.35; }      // already-played upcoming notes (free play) dim
                if (alpha <= 0.01) continue;
                if (grade == "miss") alpha *= 0.5;
                // sustain-aware visibility: trail may still be visible after the head passed
                double dz = ev.Dur * zk;
                if (z > 0.6 && !(res == null && z - dz < 0.6)) continue;
                int pc = 0; int minS = 99, maxS = 0;
                double minF = 99, maxF = 0;
                foreach (var nt in ev.Notes)
                {
                    if (nt.Kind == NoteKind.Normal) { pc++; minS = Math.Min(minS, nt.String); maxS = Math.Max(maxS, nt.String); if (nt.Fret > 0) { minF = Math.Min(minF, nt.Fret); maxF = Math.Max(maxF, nt.Fret); } }
                }
                foreach (var nt in ev.Notes)
                {
                    if (nt.Kind != NoteKind.Normal && nt.Kind != NoteKind.Tie && nt.Kind != NoteKind.Dead) continue;
                    double y = RowY(nt.String, n);
                    var c = StrCol(nt.String);
                    bool open = nt.Fret == 0 && nt.Kind != NoteKind.Dead;
                    double w = open ? (pc >= 2 ? halfW * 1.1 : halfW * 1.7) : FW * 0.92;
                    double x = open ? cx : FretX(nt.Fret);
                    var g = Gem(gi++);
                    g.Root.Visible = true;
                    g.Root.Position = new Vector3((float)x, (float)y, (float)z);
                    double gh = open ? 0.2 : 0.38;
                    double near = Math.Clamp(1.0 + z / 3.5, 0.0, 1.0);      // 0 far … 1 at the hit plane
                    double grow = 1.0 + 0.36 * near;
                    if (isWait) grow *= 1.0 + 0.07 * Math.Sin(now * 10.0);
                    g.Body.Scale = new Vector3((float)(w * grow), (float)(gh * grow), 1);
                    if (!open && z > -3.6 && z < 0.2 && res == null)
                    {
                        // target marker on the hit plane: where and when to play
                        while (_targets.Count <= ti)
                        {
                            var tm = Mat("frame"); tm.RenderPriority = 5;
                            var tq = new MeshInstance3D { Mesh = Quad(), MaterialOverride = tm };
                            AddChild(tq); _targets.Add((tq, tm));
                        }
                        var (tqm, tmat) = _targets[ti++];
                        tqm.Visible = true;
                        double tw = w * 1.15, th = gh * 1.5;
                        tqm.Position = new Vector3((float)x, (float)y, 0.05f); tqm.Scale = new Vector3((float)tw, (float)th, 1);
                        tmat.SetShaderParameter("aspect", new Vector2((float)tw, (float)th));
                        tmat.SetShaderParameter("color", new Color(col_(nt.String), (float)(0.35 + 0.65 * near)));
                        tmat.SetShaderParameter("intensity", (float)(1.0 + 1.2 * near * (0.6 + 0.4 * Math.Sin(now * 14))));
                        tmat.SetShaderParameter("fill", (float)(0.05 + 0.25 * near)); tmat.SetShaderParameter("border", 0.07f); tmat.SetShaderParameter("fade_far", 100f);
                    }
                    var col = c;
                    if (grade == "miss") col = new Color("#6b7080");
                    if (nt.Kind == NoteKind.Dead) col = col.Lerp(new Color("#555a66"), 0.6f);
                    g.BodyMat.SetShaderParameter("color", col);
                    g.BodyMat.SetShaderParameter("alpha", (float)alpha);
                    g.BodyMat.SetShaderParameter("pop", (float)(res == null ? near : 0.0));
                    g.BodyMat.SetShaderParameter("fade_far", (float)Far);
                    g.BodyMat.SetShaderParameter("hollow", nt.Kind == NoteKind.Tie ? 1f : 0f);
                    double pulse = isWait ? 1.15 + 0.25 * Math.Sin(now * 10.0) : 1.0;
                    g.BodyMat.SetShaderParameter("glow", (float)(pulse * (grade == "wrong" ? 1.4 : 1.0)));
                    // sustain trail
                    bool trail = pc == 1 && dz > 1.4 && nt.Kind == NoteKind.Normal;
                    g.Sustain.Visible = trail;
                    if (g.Sustain.Visible)
                    {
                        double len = dz - 0.25;
                        g.Sustain.Scale = new Vector3((float)(open ? 0.12 : 0.26), 0.05f, (float)len);
                        g.Sustain.Position = new Vector3(0, -(float)(gh * 0.35), -(float)(len / 2.0 + 0.18));
                        g.SusMat.SetShaderParameter("color", new Color(c, (float)(0.5 * alpha)));
                        g.SusMat.SetShaderParameter("intensity", 0.9f);
                        g.SusMat.SetShaderParameter("fade_near", 2f); g.SusMat.SetShaderParameter("fade_far", (float)Far);
                    }
                    // fret number
                    bool showNum = !open;
                    g.Num.Visible = showNum && z > -Far * 0.8;
                    if (g.Num.Visible)
                    {
                        g.Num.Text = nt.Kind == NoteKind.Dead ? "x" : nt.Kind == NoteKind.Tie ? $"({nt.Fret})" : nt.Fret.ToString();
                        g.Num.Modulate = new Color(1, 1, 1, (float)alpha);
                        g.Num.OutlineModulate = new Color(0.02f, 0.03f, 0.08f, (float)(alpha * 0.9));
                        g.Num.Position = new Vector3(0, 0.01f, 0.04f);
                        g.Num.PixelSize = 0.0042f * (nt.Fret >= 10 ? 0.85f : 1f) * (float)(1.0 + 0.3 * near);
                    }
                    bool fing = Fingers && nt.Finger > 0 && nt.Kind == NoteKind.Normal && !open && z > -Far * 0.5;
                    g.Finger.Visible = fing;
                    if (fing)
                    {
                        g.Finger.Text = nt.Finger.ToString();
                        g.Finger.Modulate = new Color(1f, 0.95f, 0.6f, (float)alpha);
                        g.Finger.OutlineModulate = new Color(0, 0, 0, (float)alpha);
                        g.Finger.Position = new Vector3((float)(-w * 0.5 - 0.05), (float)(gh * 0.55), 0.05f);
                    }
                    if (open) { g.Num.Visible = false; }
                }
                // chord frame + labels
                if (pc >= 2 || (ShowChords && ev.Chord != "" && pc >= 1 && false))
                {
                    var e = Ev(ei++);
                    e.Root.Visible = true;
                    double fx0 = minF < 99 ? minF : 1, fx1 = maxF > 0 ? maxF : 1;
                    bool anyOpen = ev.Notes.Any(q => q.Kind == NoteKind.Normal && q.Fret == 0);
                    double x0 = FretX(fx0) - FW * 0.55, x1 = FretX(fx1) + FW * 0.55;
                    if (anyOpen && minF >= 99) { x0 = cx - halfW * 0.5; x1 = cx + halfW * 0.5; }
                    double yTop = RowY(minS, n) + 0.33, yBot = RowY(maxS, n) - 0.33;
                    if (!ThickTop) { yTop = RowY(maxS, n) + 0.33; yBot = RowY(minS, n) - 0.33; }
                    double yy = Math.Max(yTop, yBot), y2 = Math.Min(yTop, yBot);
                    double fw = x1 - x0, fh2 = yy - y2;
                    e.Frame.Position = new Vector3((float)((x0 + x1) / 2), (float)((yy + y2) / 2), (float)z - 0.04f);
                    e.Frame.Scale = new Vector3((float)fw, (float)fh2, 1);
                    e.FrameMat.SetShaderParameter("aspect", new Vector2((float)fw, (float)fh2));
                    e.FrameMat.SetShaderParameter("color", new Color(hit ? UiSkin.Green : (isWait ? Colors_White(1) : UiSkin.Cyan), (float)(0.9 * alpha)));
                    e.FrameMat.SetShaderParameter("fill", 0.07f); e.FrameMat.SetShaderParameter("border", 0.05f);
                    e.FrameMat.SetShaderParameter("fade_far", (float)Far);
                    e.Frame.Visible = true;
                    bool lbl = ShowChords && ev.Chord != "" && Math.Abs(z - lastLabelZ) > 0.8;
                    e.Chord.Visible = lbl;
                    if (lbl)
                    {
                        e.Chord.Text = ev.Chord;
                        e.Chord.Position = new Vector3((float)((x0 + x1) / 2), (float)(yy + 0.45), (float)z);
                        e.Chord.Modulate = new Color(UiSkin.Cyan, (float)alpha);
                        lastLabelZ = z;
                    }
                    bool st = Strum && ev.Stroke != "";
                    e.Stroke.Visible = st;
                    if (st)
                    {
                        e.Stroke.Text = ev.Stroke == "down" ? "▼" : "▲";
                        e.Stroke.Position = new Vector3((float)(x0 - 0.35), (float)((yy + y2) / 2), (float)z);
                        e.Stroke.Modulate = new Color(UiSkin.Stroke, (float)(alpha * (ev.StrokeAuto ? 0.55 : 1.0)));
                    }
                    e.Move.Visible = false;
                }
                // hand movement hint
                if (Arrows && i + 1 < tr.Moves.Count && pc >= 1 && z < -0.2)
                {
                    var mv = tr.Moves[i + 1];
                    if (mv.df != 0)
                    {
                        var e2 = Ev(ei++);
                        e2.Root.Visible = true;
                        e2.Frame.Visible = false; e2.Chord.Visible = false; e2.Stroke.Visible = false;
                        e2.Move.Visible = true;
                        double mx = FretX(minF < 99 ? minF : 1);
                        e2.Move.Text = (mv.df > 0 ? "→ " : "← ") + Math.Abs(mv.df);
                        e2.Move.Position = new Vector3((float)(mx + (mv.df > 0 ? FW * 0.95 : -FW * 0.95)), (float)(RowY(minS, n)), (float)z);
                        e2.Move.Modulate = new Color(UiSkin.Cyan, (float)(alpha * 0.9));
                    }
                }
            }
            for (int i = ti; i < _targets.Count; i++) _targets[i].m.Visible = false;
            HideFrom(gi, ei, bi, 0);
            // ------------------------------------------------ effects
            RunFx(tr, pos, n, now, cx, zk);
            // combo milestone is rendered by the HUD
        }

        void HideFrom(int gi, int ei, int bi, int _)
        {
            for (int i = gi; i < _gems.Count; i++) _gems[i].Root.Visible = false;
            for (int i = ei; i < _evs.Count; i++) _evs[i].Root.Visible = false;
            for (int i = bi; i < _beats.Count; i++) _beats[i].M.Visible = false;
        }

        double HalfW() => (CamSpan * 0.5 + 0.7) * FW;

        void UpdateCamera(STrack tr, double pos, double dt)
        {
            double lo = 99, hi = 0;
            if (tr != null)
            {
                int i0 = Player.BisectEvents(pos - 300);
                double lim = pos + 3400 / Math.Max(Zoom, 0.4);
                for (int i = i0; i < tr.Events.Count; i++)
                {
                    var ev = tr.Events[i];
                    if (ev.Tick > lim) break;
                    foreach (var nt in ev.Notes)
                        if (nt.Fret > 0) { lo = Math.Min(lo, nt.Fret); hi = Math.Max(hi, nt.Fret); }
                }
            }
            double targetC = CamCenter, targetS = CamSpan;
            if (hi > 0 && lo < 99)
            {
                targetC = (lo + hi) / 2.0 + 0.0;
                targetS = Math.Max(hi - lo + 4.0, 7.0);
            }
            double a = 1.0 - Math.Exp(-dt * 2.6);
            CamCenter += (targetC - CamCenter) * a;
            CamSpan += (targetS - CamSpan) * (1.0 - Math.Exp(-dt * 1.8));
            double cx = FretX(CamCenter);
            var vr = GetViewport().GetVisibleRect().Size;
            double aspect = vr.Y > 0 ? vr.X / vr.Y : 1.6;
            double tanH = Math.Tan(Mathf.DegToRad(_cam.Fov) * 0.5) * Math.Min(aspect, 2.2);
            double d = HalfW() / (tanH * 0.74);                       // the neck window fills ~74 % of the width
            _cam.Position = new Vector3((float)cx, (float)(1.7 + d * 0.30), (float)d);
            _cam.LookAt(new Vector3((float)cx, 0.9f, (float)(-d * 0.55)), Vector3.Up);
            _cam.VOffset = -0.12f;
            _camReady = true;
        }

        // ---------------------------------------------------------------- hit effects
        void RunFx(STrack tr, double pos, int n, double now, double cx, double zk)
        {
            if (Sess == null) return;
            if (Sess.Fx.Count < _fxSeen) _fxSeen = 0;
            while (_fxSeen < Sess.Fx.Count)
            {
                var f = Sess.Fx[_fxSeen++];
                if (now - f.T > 0.6) continue;
                if (f.Restart) { foreach (var r in _rings) r.T0 = -10; _glow.Clear(); }
                else if (f.Milestone > 0) { _mile = (f.Milestone, now); SpawnRing(new Vector3((float)cx, 1.0f, 0.1f), UiSkin.Gold, 5.5f, 0.8); }
                else if (f.Idx < tr.Events.Count)
                {
                    var ev = tr.Events[f.Idx];
                    double evz = f.Free ? -(ev.Tick - pos) * zk : 0.0;
                    SpawnHit(ev, f.Grade, now, n, evz);
                }
            }
            foreach (var r in _rings)
            {
                double ag = (now - r.T0) / r.Dur;
                r.M.Visible = ag >= 0 && ag < 1.0;
                if (r.M.Visible) r.Mat.SetShaderParameter("progress", (float)ag);
            }
        }

        /// <summary>Screen position (canvas coordinates) of the center of the hit plane.</summary>
        public Vector2 HitScreen()
        {
            if (_cam == null || !_cam.IsInsideTree() || !_camReady) return new Vector2(640, 520);
            var p = _cam.UnprojectPosition(new Vector3((float)FretX(CamCenter), 1.0f, 0f));
            return p;
        }

        public double MilestoneAge(double now) => now - _mile.t;
        public int MilestoneCombo => _mile.combo;

        void SpawnRing(Vector3 p, Color c, float size, double dur)
        {
            var r = _rings[_ringNext]; _ringNext = (_ringNext + 1) % _rings.Count;
            r.M.Position = p; r.M.Scale = new Vector3(size / 2.2f, size / 2.2f, 1);
            r.Mat.SetShaderParameter("color", c); r.Mat.SetShaderParameter("progress", 0f);
            r.T0 = Time.GetTicksMsec() / 1000.0; r.Dur = dur; r.M.Visible = true;
        }

        void SpawnHit(SEvent ev, string grade, double now, int n, double z)
        {
            var gcol = GameSession.Grades[grade].Color;
            bool good = grade is "perfect" or "good" or "ok";
            double cx = FretX(CamCenter);
            foreach (var nt in ev.Playable())
            {
                double y = RowY(nt.String, n);
                double x = nt.Fret == 0 ? cx : FretX(nt.Fret);
                var sc = StrCol(nt.String);
                _glow[nt.String] = (now, good ? gcol : UiSkin.Red);
                var p = new Vector3((float)x, (float)y, (float)z + 0.1f);
                float size = grade switch { "perfect" => 2.0f, "good" => 1.7f, "ok" => 1.3f, "wrong" => 1.2f, _ => 0f };
                if (size > 0) SpawnRing(p, gcol, size, 0.5);
                if (grade == "perfect") SpawnRing(p, Colors_White(1), size * 0.6f, 0.32);
                if (grade == "miss") continue;
                var b = _bursts[_burstNext]; _burstNext = (_burstNext + 1) % _bursts.Count;
                b.Position = p;
                b.Amount = grade switch { "perfect" => 16, "good" => 10, "ok" => 6, _ => 7 };
                b.Color = good ? (GD.Randf() < 0.5f ? gcol : sc) : new Color("#ff4d5e");
                b.Restart(); b.Emitting = true;
            }
        }

        // ---------------------------------------------------------------- scrubbing (called by the HUD input layer)
        bool _drag;
        public void BeginDrag() { _drag = true; }
        public void EndDrag() { _drag = false; }
    }
}
