using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace GuitarProGamer
{
    /// <summary>Keep feedback at the edge of the stage, clear of the incoming notes.</summary>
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
            float w = Math.Clamp(Size.X * 0.2f, 205, 285), x = Size.X - w - 28;
            float y = app.Game.WarnRow.Visible ? 180 : 147;
            void Right(string s, float dy, int fs, Color color) =>
                Text(s, new Vector2(x, y + dy), fs, color, w, HorizontalAlignment.Right, 2);

            if (app.Mode == 1 && player.Playing && sess.Popups.Count > 0 &&
                now - sess.Popups[^1].T < .85 && sess.Results.TryGetValue(sess.Popups[^1].Idx, out var result) &&
                result.Dt is double ms)
            {
                bool onTime = Math.Abs(ms) <= 40;
                string timing = I18n.T(onTime ? "On time" : ms < 0 ? "Early" : "Late");
                if (!onTime && Math.Abs(ms) < 1000) timing += $" · {Math.Abs(ms):0} ms";
                Text(timing, new(0, app.Game.Immersive ? 86 : 155), 22,
                    onTime ? UiSkin.Cyan : UiSkin.Gold, Size.X, HorizontalAlignment.Center, 3);
            }
            if (app.Game.Immersive)
            {
                double start = tr.Measures[0].Start;
                double displayTick = player.WaitMode ? player.LearnPosition() : player.Pos;
                float fraction = (float)Math.Clamp((displayTick - start) / Math.Max(1, tr.EndTick - start), 0, 1);
                const float margin = 30, lineY = 37;
                string score = app.Mode switch
                {
                    1 => I18n.F("%d completed", sess.Completed),
                    2 => I18n.F("%d pts", sess.Score),
                    _ => ""
                };
                float right = Size.X - margin;
                if (score != "")
                {
                    float width = F.GetStringSize(score, fontSize: 21).X + 4;
                    Text(score, new(right-width, lineY+7), 21, UiSkin.Text, width, HorizontalAlignment.Right);
                    right -= width + 24;
                }
                Text($"{(int)(fraction * 100)} %", new(margin, lineY+6), 17, UiSkin.Cyan);
                float left = margin + 70;
                float cursor = Mathf.Lerp(left, right, fraction);
                DrawLine(new(left, lineY), new(right, lineY), UiSkin.Border, 5);
                if (cursor > left) DrawLine(new(left, lineY), new(cursor, lineY), UiSkin.Accent, 5);
                DrawCircle(new(cursor, lineY), 5, Colors.White);
                if (player.Pi < player.Pre.Count)
                    Text((player.Pre.Count - player.Pi).ToString(), new(0, Size.Y * .49f), 76, UiSkin.Gold, Size.X, HorizontalAlignment.Center, 6);
                return;
            }
            if (app.Mode == 1)
            {
                Right(I18n.T("COMPLETED"), 0, 14, UiSkin.Cyan);
                Right(sess.Completed.ToString(), 52, 46, UiSkin.Text);
                Right(I18n.F("%d on first try", sess.FirstTry), 80, 17, UiSkin.Cyan);
            }
            else if (app.Mode == 2)
            {
                Right(I18n.T(app.Judge.IsRanked ? "SCORE" : "PRACTICE"), 0, 14, UiSkin.Cyan);
                Right(sess.Score.ToString("N0"), 52, 46, UiSkin.Text);
                Right(I18n.F("combo %d", sess.Combo) + $"   ×{GameSession.Multiplier(sess.Combo)}", 80, 18, UiSkin.Gold);
            }
            else
            {
                Right(I18n.T("LISTENING"), 0, 14, UiSkin.Cyan);
                Right(I18n.T("No scoring"), 35, 22, UiSkin.Text);
            }
            // One stable feedback area, outside the path of incoming notes.
            string message = ""; Color ink = UiSkin.Text;
            if (now < sess.BannerUntil) { message = sess.BannerText; ink = UiSkin.Gold; }
            else if (sess.Popups.Count > 0 && now - sess.Popups[^1].T < 1.2)
            {
                var pop = sess.Popups[^1];
                message = pop.Text; ink = pop.Color.Lightened(0.24f);
            }
            else if (player.Waiting && now - player.ArmedTime > 3 && now - app.Eng.LastSignal > 3)
            {
                message = I18n.T("No signal · check input"); ink = UiSkin.Orange;
            }
            if (message != "")
                DrawMultilineString(F, new Vector2(x, y + 122), message, HorizontalAlignment.Right, w, 18, 3, ink);
            if (sess.Summary != null && sess.SummaryUntil > now)
            {
                var s = sess.Summary;
                Right(s.Learning ? I18n.F("Last loop · %d/%d", s.Completed, s.Total) : I18n.F("Last loop · %.0f %%", s.Acc), 204, 17, UiSkin.Cyan);
            }
            if (!player.Playing && !app.Game.Expanded)
                Text(I18n.T("Space / Pause · Play or pause"), new Vector2(0, Size.Y - 104), 19, UiSkin.Cyan, Size.X, HorizontalAlignment.Center, 3);
            if (player.Playing && player.Pi < player.Pre.Count)
                Text((player.Pre.Count - player.Pi).ToString(), new Vector2(0, Size.Y * 0.49f), 76, UiSkin.Gold, Size.X, HorizontalAlignment.Center, 6);
            if (!app.Game.Expanded && player.Playing && player.Waiting && player.CurrentEvent() is SEvent ev)
            {
                var notes = ev.Playable();
                string msg = notes.Count == 1 ? (notes[0].Fret == 0 ? I18n.F("Play: string %d open", notes[0].String) :
                    I18n.F("Play: string %d · fret %d", notes[0].String, notes[0].Fret)) :
                    ev.Chord != "" ? I18n.F("Play the chord: %s", ev.Chord) : I18n.F("%d strings", notes.Count);
                Text(msg, new Vector2(0, Size.Y - 104), 24, UiSkin.Cyan, Size.X, HorizontalAlignment.Center, 4);
            }
        }
    }

    /// <summary>Transparent area over the 3D view: drag to move through the song, wheel to jump a beat, Ctrl+wheel to zoom.</summary>
    public partial class ScrubArea : Control
    {
        public event Action Began, Ended; public event Action<double> Moved;
        public Func<double> PosGetter; public Action<double> ZoomChanged; public Func<double> ZoomGetter;
        bool _drag, _pressed; double _dragY, _dragTick;
        public double TicksPerPixel = 14.0;

        public override void _GuiInput(InputEvent e)
        {
            if (e is InputEventMouseButton mb)
            {
                if (mb.ButtonIndex == MouseButton.Left)
                {
                    _pressed = mb.Pressed;
                    if (_pressed) _dragY = mb.Position.Y;
                    else if (_drag) { _drag = false; Ended?.Invoke(); }
                }
                else if (mb.Pressed && (mb.ButtonIndex == MouseButton.WheelUp || mb.ButtonIndex == MouseButton.WheelDown))
                {
                    bool up = mb.ButtonIndex == MouseButton.WheelUp;
                    if (mb.CtrlPressed) ZoomChanged?.Invoke(Math.Clamp(ZoomGetter() * (up ? 1.15 : 1 / 1.15), 0.4, 3.0));
                    else { Began?.Invoke(); Moved?.Invoke(PosGetter() + (up ? -1.0 : 1.0) * SongModel.TPQ); Ended?.Invoke(); }
                }
            }
            else if (e is InputEventMouseMotion mm && _pressed)
            {
                if (!_drag && Math.Abs(mm.Position.Y - _dragY) < 6) return;
                if (!_drag) { _drag = true; _dragTick = PosGetter(); Began?.Invoke(); }
                Moved?.Invoke(_dragTick + (mm.Position.Y - _dragY) * TicksPerPixel);
            }
        }
    }
}
