using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace GuitarProGamer
{
    /// <summary>2D layer drawn over the 3D highway: score, combo, grade popups, banners, countdown and the block summary.</summary>
    public partial class HudOverlay : Control
    {
        readonly Main app;
        public HudOverlay(Main a) { app = a; MouseFilter = MouseFilterEnum.Ignore; }

        Font F => UiSkin.MainFont;

        void Text(string t, Vector2 p, int size, Color c, float w = -1, HorizontalAlignment al = HorizontalAlignment.Left, int outline = 0)
        {
            if (outline > 0) DrawStringOutline(F, p, t, al, w, size, outline, new Color(0, 0, 0, Math.Min(0.85f, c.A)));
            DrawString(F, p, t, al, w, size, c);
        }

        public override void _Draw()
        {
            var player = app.Player; var sess = app.Sess; var tr = player.Track;
            double now = Time.GetTicksMsec() / 1000.0;
            if (tr == null)
            {
                Text(I18n.T("Open a song to start"), new Vector2(0, Size.Y * 0.5f), 24, UiSkin.Dim, Size.X, HorizontalAlignment.Center);
                return;
            }
            var hit = app.Highway?.HitScreen() ?? new Vector2(Size.X * 0.5f, Size.Y * 0.7f);
            // current section + chord/text of the moment
            string marker = "";
            foreach (var m in tr.Measures) { if (m.Start <= player.Pos) { if (m.Marker != "") marker = m.Marker; } else break; }
            if (marker != "") Text(I18n.Marker(marker).ToUpperInvariant(), new Vector2(24, 128), 20, new Color(UiSkin.Text, 0.75f), -1, HorizontalAlignment.Left, 3);
            // score & combo
            if (sess.Score > 0 || sess.Combo > 1)
            {
                int mult = GameSession.Multiplier(sess.Combo);
                Text(sess.Score.ToString("N0", System.Globalization.CultureInfo.InvariantCulture), new Vector2(Size.X - 280, 142), 38, UiSkin.Gold, 256, HorizontalAlignment.Right, 5);
                Text(I18n.T("pts").ToUpperInvariant(), new Vector2(Size.X - 280, 160), 12, UiSkin.Dim, 256, HorizontalAlignment.Right);
                if (sess.Combo > 1)
                {
                    var mc = mult >= 4 ? UiSkin.Orange : mult >= 3 ? UiSkin.Gold : UiSkin.Accent;
                    Text($"x{mult}", new Vector2(Size.X - 280, 196), 34, mc, 256, HorizontalAlignment.Right, 5);
                    Text(I18n.F("combo %d", sess.Combo), new Vector2(Size.X - 280, 216), 14, UiSkin.Text, 256, HorizontalAlignment.Right);
                }
            }
            // grade popups
            for (int i = 0; i < sess.Popups.Count; i++)
            {
                var p = sess.Popups[i];
                double age = now - p.T;
                if (age > 1.3) continue;
                float a = (float)(1.0 - age / 1.3);
                float pop = (float)Math.Max(0.0, 1.0 - age / 0.15);
                int fs = (int)(26 + 10 * pop);
                Text(p.Text, new Vector2(hit.X - 300, hit.Y - 120 - (float)age * 46f), fs, new Color(p.Color, a), 600, HorizontalAlignment.Center, 4);
            }
            // combo milestone
            if (app.Highway != null)
            {
                double ma = app.Highway.MilestoneAge(now);
                if (ma < 1.2)
                {
                    double pop = Math.Max(0.0, 1.0 - ma / 0.25);
                    int fs = (int)(54 + 40 * pop);
                    Text(I18n.F("COMBO %d", app.Highway.MilestoneCombo), new Vector2(0, Size.Y * 0.38f), fs, new Color(UiSkin.Gold, (float)(1.0 - ma / 1.2)), Size.X, HorizontalAlignment.Center, 6);
                }
            }
            if (sess.BannerUntil > now)
                Text(sess.BannerText, new Vector2(0, Size.Y * 0.30f), 30, UiSkin.Gold, Size.X, HorizontalAlignment.Center, 5);
            if (sess.Summary != null && sess.SummaryUntil > now) DrawSummary(sess.Summary);
            // countdown
            if (player.Playing && player.Pre.Count > 0 && player.Pos < tr.Measures[0].Start && !player.WaitMode)
            {
                int rem = player.Pre.Count(pr => pr.tick > player.Pos);
                if (rem > 0) Text(rem.ToString(), new Vector2(0, Size.Y * 0.5f), 130, new Color(UiSkin.Gold, 0.9f), Size.X, HorizontalAlignment.Center, 8);
            }
            if (player.Waiting)
            {
                // which note is due, on a pill above the highway (it used to sit across the strings)
                string msg = I18n.T("Play the note to continue");
                if (player.Ei >= 0 && player.Ei < tr.Events.Count)
                {
                    var due = tr.Events[player.Ei].Notes.Where(q => q.Kind == NoteKind.Normal).ToList();
                    if (due.Count == 1) msg = due[0].Fret == 0 ? I18n.F("Play: string %d open", due[0].String) : I18n.F("Play: string %d · fret %d", due[0].String, due[0].Fret);
                    else if (due.Count > 1 && tr.Events[player.Ei].Chord != "") msg = I18n.F("Play the chord: %s", tr.Events[player.Ei].Chord);
                }
                float tw = F.GetStringSize(msg, HorizontalAlignment.Left, -1, 24).X + 44, ty = Size.Y * 0.235f;
                DrawStyleBox(UiSkin.Box(new Color(0.03f, 0.04f, 0.1f, 0.85f), UiSkin.Gold, 22, 2, Vector4.Zero), new Rect2(Size.X * 0.5f - tw * 0.5f, ty - 31, tw, 44));
                Text(msg, new Vector2(0, ty), 24, UiSkin.Gold, Size.X, HorizontalAlignment.Center, 4);
            }
        }

        void DrawSummary(RunSummary s)
        {
            var r = new Rect2(Size.X * 0.5f - 190, Size.Y * 0.5f - 130, 380, 220);
            DrawStyleBox(UiSkin.Box(new Color(0.04f, 0.06f, 0.13f, 0.96f), UiSkin.Gold, 16, 2, Vector4.Zero), r);
            Text(UiSkin.Stars(s.Stars), new Vector2(r.Position.X, r.Position.Y + 52), 40, UiSkin.Gold, r.Size.X, HorizontalAlignment.Center);
            Text(I18n.F("Accuracy %.0f %%", s.Acc), new Vector2(r.Position.X, r.Position.Y + 90), 22, UiSkin.Text, r.Size.X, HorizontalAlignment.Center);
            Text(I18n.F("%d points · max combo %d", s.Score, s.MaxCombo), new Vector2(r.Position.X, r.Position.Y + 118), 15, UiSkin.Text, r.Size.X, HorizontalAlignment.Center);
            var c = s.Counts;
            Text(I18n.F("%d perfect · %d good · %d ok · %d missed", c["perfect"], c["good"], c["ok"], c["wrong"] + c["miss"]), new Vector2(r.Position.X, r.Position.Y + 146), 13, UiSkin.Dim, r.Size.X, HorizontalAlignment.Center);
            if (s.Record) Text(I18n.T("New record!"), new Vector2(r.Position.X, r.Position.Y + 174), 17, UiSkin.Green, r.Size.X, HorizontalAlignment.Center);
            if (s.LevelUp != 0) Text(I18n.F("Level up: %d!", s.LevelUp), new Vector2(r.Position.X, r.Position.Y + 200), 17, UiSkin.Gold, r.Size.X, HorizontalAlignment.Center);
        }
    }

    /// <summary>Transparent area over the 3D view: drag to move through the song, wheel to jump a beat, Ctrl+wheel to zoom.</summary>
    public partial class ScrubArea : Control
    {
        public event Action Began, Ended; public event Action<double> Moved;
        public Func<double> PosGetter; public Action<double> ZoomChanged; public Func<double> ZoomGetter;
        bool _drag; double _dragY, _dragTick;
        public double TicksPerPixel = 14.0;

        public override void _GuiInput(InputEvent e)
        {
            if (e is InputEventMouseButton mb)
            {
                if (mb.ButtonIndex == MouseButton.Left)
                {
                    if (mb.Pressed) { _drag = true; _dragY = mb.Position.Y; _dragTick = PosGetter(); Began?.Invoke(); }
                    else if (_drag) { _drag = false; Ended?.Invoke(); }
                }
                else if (mb.Pressed && (mb.ButtonIndex == MouseButton.WheelUp || mb.ButtonIndex == MouseButton.WheelDown))
                {
                    bool up = mb.ButtonIndex == MouseButton.WheelUp;
                    if (mb.CtrlPressed) ZoomChanged?.Invoke(Math.Clamp(ZoomGetter() * (up ? 1.15 : 1 / 1.15), 0.4, 3.0));
                    else { Began?.Invoke(); Moved?.Invoke(PosGetter() + (up ? -1.0 : 1.0) * SongModel.TPQ); Ended?.Invoke(); }
                }
            }
            else if (e is InputEventMouseMotion mm && _drag)
                Moved?.Invoke(_dragTick + (mm.Position.Y - _dragY) * TicksPerPixel);
        }
    }
}
