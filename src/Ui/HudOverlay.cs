using System;
using Godot;

namespace GuitarProGamer
{
    /// <summary>Keep feedback at the edge of the stage, clear of the incoming notes.</summary>
    public partial class HudOverlay : Control
    {
        readonly Main app;
        readonly StyleBoxFlat _liveBox = UiSkin.Box(new Color("#071022dc"), UiSkin.Accent, 12, 2, Vector4.Zero);
        public HudOverlay(Main a) { app = a; MouseFilter = MouseFilterEnum.Ignore; }

        Font F => UiSkin.MainFont;

        void Text(string t, Vector2 p, int size, Color c, float w = -1, HorizontalAlignment al = HorizontalAlignment.Left, int outline = 0)
        {
            if (outline > 0) DrawStringOutline(F, p, t, al, w, size, outline, new Color(0, 0, 0, Math.Min(0.85f, c.A)));
            DrawString(F, p, t, al, w, size, c);
        }

        static float Fade(double age, double duration) => (float)Math.Clamp(1 - age / duration, 0, 1);

        static string Cheer(int combo) => I18n.T(combo switch
        {
            5 => "ON A ROLL!", 10 => "ON FIRE!", 20 => "UNSTOPPABLE!", 25 => "ENCORE!",
            >= 50 => "LEGENDARY!", _ => "ROCK STAR!"
        });

        // Ten segments charge the next multiplier. The badge shows the multiplier for the next note.
        void DrawCombo(Vector2 center, float scale, double now)
        {
            var sess = app.Sess;
            int combo = sess.Combo, mult = GameSession.Multiplier(combo);
            var pop = sess.LastPopup;
            double age = pop == null ? 10 : now - pop.T;
            float kick = Fade(age, .24);
            float miss = pop?.Points == 0 ? Fade(age, .48) : 0;
            var milestone = sess.Milestone;
            double elapsed = milestone == null ? 10 : now - milestone.T;
            float surge = Fade(elapsed, .85);
            Color accent = Highway3D.ComboColor(combo).Lerp(UiSkin.Red, Mathf.Min(1, miss * 2));
            int lit = mult == 4 || (combo > 0 && combo % 10 == 0 && age < .35) ? 10 : combo % 10;
            center.X += miss * 6 * Mathf.Sin((float)age * 53);
            DrawSetTransform(center, 0, Vector2.One * scale);

            var origin = Vector2.Zero;
            float heat = (mult - 1) / 3f;
            float radius = 77 + kick * 4;
            DrawCircle(origin, radius - 4, new Color("#071022e8"), antialiased: true);
            DrawArc(origin, radius - 14, 0, Mathf.Tau, 80, new Color(accent, .3f), 1.5f, true);
            if (surge > 0)
                DrawArc(origin, 80 + 53 * (1 - surge), 0, Mathf.Tau, 80, new Color(accent, surge * surge), 5, true);
            // A fan of moving rays grows with the streak, confined to the rim of the dial.
            if (heat + surge > 0)
            {
                for (int i = 0; i < 40; i++)
                {
                    var dir = Vector2.Right.Rotated(i * Mathf.Tau / 40);
                    float wave = .5f + .5f * Mathf.Sin((float)now * 6 + i * 2.4f);
                    float len = (heat * 12 + surge * 18) * wave;
                    DrawLine(dir * (radius + 10), dir * (radius + 11 + len), new Color(accent, .35f * heat + .55f * surge), 2, true);
                }
            }
            for (int i = 0; i < 10; i++)
            {
                float start = Mathf.DegToRad(116 + 31 * i), end = start + Mathf.DegToRad(27);
                bool on = i < lit;
                if (on)
                    DrawArc(origin, radius, start, end, 12, new Color(accent, .18f + .17f * kick), 19, true);
                DrawArc(origin, radius, start, end, 12, on ? accent : new Color("#33405a"), 8, true);
            }
            void Title(string text, int y, int size, Color color)
            {
                var pos = new Vector2(-175, y);
                DrawStringOutline(Stage.Display, pos, text, HorizontalAlignment.Center, 350, size, 5, new Color(UiSkin.Bg, color.A));
                DrawString(Stage.Display, pos, text, HorizontalAlignment.Center, 350, size, color);
            }
            Title("COMBO", -27, 21, accent);
            int digits = combo < 100 ? 78 : combo < 1000 ? 64 : 48;
            float punch = 1 + .15f * kick * kick + .08f * surge;
            DrawSetTransform(center + Vector2.Down * 11 * scale, 0, Vector2.One * (scale * punch));
            Title(combo.ToString(), (int)(digits * .35f), digits, combo == 0 ? accent : Colors.White);
            DrawSetTransform(center, 0, Vector2.One * scale);
            if (app.Mode == 2)
            {
                DrawColoredPolygon([new(-32, 54), new(40, 54), new(32, 88), new(-40, 88)], accent);
                DrawString(Stage.Display, new(-50, 81), $"×{mult}", HorizontalAlignment.Center, 100, 30, UiSkin.Bg);
            }
            else DrawArc(origin, radius, Mathf.DegToRad(68), Mathf.DegToRad(112), 16, accent, 3, true);

            double lostAge = now - sess.LostCombo.Time;
            if (sess.LostCombo.Count >= 3 && lostAge < 1.2)
                Title(I18n.F("COMBO LOST · %d", sess.LostCombo.Count), 122, 24, new Color("#ff8292", Fade(lostAge - .9, .3)));
            else if (elapsed < 1.35)
                Title(Cheer(milestone.Combo), 124 - (int)(surge * 8), 29, new Color(accent, Fade(elapsed - 1, .35)));
            DrawSetTransform(Vector2.Zero);
        }

        void DrawFeedback(double now, bool immersive, float baseline)
        {
            var sess = app.Sess;
            var pop = sess.LastPopup;
            double age = pop == null ? 10 : now - pop.T;
            float width = immersive ? 325 : 255;
            float x = immersive ? 37 : Size.X - width - 28;
            float y = immersive ? 128 : baseline;
            var align = immersive ? HorizontalAlignment.Left : HorizontalAlignment.Right;
            string hint = now < sess.BannerUntil ? sess.BannerText : "";
            if (hint == "" && age < 1.2)
            {
                float alpha = Fade(age - .85, .35), kick = Fade(age, .23);
                var ink = new Color(pop.Color.Lightened(.25f), alpha);
                var pos = new Vector2(x, y - 9 * kick * kick);
                string label = pop.Label;
                if (app.Mode == 2 && pop.Points > 0) label += $"  +{pop.Points}";
                int size = immersive ? 46 : 32;
                if (Stage.Display.GetStringSize(label, fontSize: size).X > width) size -= 8;
                DrawStringOutline(Stage.Display, pos, label, align, width, size, 6, new Color(UiSkin.Bg, alpha));
                DrawString(Stage.Display, pos, label, align, width, size, ink);
                float end = immersive ? x : x + width;
                DrawLine(new(end, y + 9), new(end + (immersive ? 1 : -1) * (65 + 100 * kick), y + 9), ink, 4);
                DrawMultilineString(F, new(x, y + 35), pop.Detail, align, width, 17, 3, new Color(UiSkin.Text, alpha));
                return;
            }
            if (hint == "" && app.Player.Waiting && now - app.Player.ArmedTime > 3 && now - app.Eng.LastSignal > 3)
                hint = I18n.T("No signal · check input");
            if (hint != "")
                DrawMultilineString(F, new(x, y), hint, align, width, immersive ? 22 : 18, 3, UiSkin.Gold);
        }

        void DrawLivePill(bool immersive)
        {
            var live = app.Live?.State;
            if (live == null || !live.Active || live.Alpha <= 0.01f) return;
            float a = live.Alpha;
            const float pw = 256f, ph = 60f;
            float px = 28f;
            float py = immersive ? Size.Y - ph - 22f : app.Game.BottomTop - ph - 12f;
            if (!immersive && app.Game.ChordPanelView != null && app.Game.ChordPanelView.Visible)
            {
                float cpBottom = app.Game.ChordPanelView.Position.Y + app.Game.ChordPanelView.Size.Y;
                if (py < cpBottom + 8f)
                    px = app.Game.ChordPanelView.Position.X + app.Game.ChordPanelView.Size.X + 14f;
            }
            var rect = new Rect2(px, py, pw, ph);
            Color StrCol(int s) => Chords.StringColors[app.Highway?.Colors ?? "a"].TryGetValue(s, out var sc) ? sc : UiSkin.Cyan;
            Color accent = live.OnTarget
                ? UiSkin.Green
                : (live.TargetString > 0 || live.IsChord)
                    ? UiSkin.Orange.Lerp(UiSkin.Gold, 0.35f)
                    : (live.Markers.Count > 0 ? StrCol(live.Markers[0].String).Lerp(UiSkin.Cyan, 0.3f) : UiSkin.Accent);

            _liveBox.BgColor = new Color(0.028f, 0.062f, 0.135f, 0.88f * a);
            _liveBox.BorderColor = new Color(accent, 0.85f * a);
            DrawStyleBox(_liveBox, rect);

            string mainTxt = live.IsChord
                ? (live.ChordName != "" ? live.ChordName : I18n.T("Chord"))
                : Chords.MidiName(live.Midi);
            int mainSize = mainTxt.Length <= 3 ? 28 : mainTxt.Length == 4 ? 24 : 20;
            var mainColor = new Color(accent.Lightened(0.25f), a);
            DrawStringOutline(UiSkin.TitleFont, new Vector2(px + 12f, py + 39f), mainTxt, HorizontalAlignment.Center, 84f, mainSize, 4, new Color(0, 0, 0, 0.8f * a));
            DrawString(UiSkin.TitleFont, new Vector2(px + 12f, py + 39f), mainTxt, HorizontalAlignment.Center, 84f, mainSize, mainColor);

            float rx = px + 104f, rw = pw - 116f;
            if (live.IsChord)
            {
                string sub = live.ChordMatched >= live.ChordTotal
                    ? I18n.F("%d/%d strings ✔", live.ChordMatched, live.ChordTotal)
                    : I18n.F("%d/%d strings", live.ChordMatched, live.ChordTotal);
                Text(sub, new Vector2(rx, py + 24f), 15, new Color(UiSkin.Text, a), rw, HorizontalAlignment.Left, 2);
                float frac = live.ChordTotal > 0 ? Math.Clamp((float)live.ChordMatched / live.ChordTotal, 0f, 1f) : 0f;
                var barBg = new Rect2(rx, py + 38f, rw, 7f);
                DrawRect(barBg, new Color(UiSkin.Border, 0.7f * a));
                if (frac > 0f) DrawRect(new Rect2(rx, py + 38f, rw * frac, 7f), new Color(accent, 0.95f * a));
                return;
            }

            if (live.Markers.Count > 0)
            {
                var m = live.Markers[0];
                DrawCircle(new Vector2(rx + 5f, py + 19f), 4.5f, new Color(StrCol(m.String), a), antialiased: true);
                string posTxt = m.Fret == 0 ? I18n.F("S%d · open", m.String) : I18n.F("S%d · F%d", m.String, m.Fret);
                Text(posTxt, new Vector2(rx + 15f, py + 24f), 15, new Color(UiSkin.Text, a), rw - 15f, HorizontalAlignment.Left, 2);

                if (live.TargetString > 0 && !live.OnTarget)
                {
                    if (m.String == live.TargetString && m.Fret != live.TargetFret)
                    {
                        int df = live.TargetFret - m.Fret;
                        string hint = live.TargetFret == 0
                            ? I18n.T("← open")
                            : df > 0 ? I18n.F("→ +%d  (F%d)", df, live.TargetFret) : I18n.F("← %d  (F%d)", df, live.TargetFret);
                        Text(hint, new Vector2(rx, py + 47f), 14, new Color(UiSkin.Gold, a), rw, HorizontalAlignment.Left, 2);
                        return;
                    }
                    if (m.String != live.TargetString)
                    {
                        bool above = (app.Highway?.ThickTop ?? true) ? live.TargetString > m.String : live.TargetString < m.String;
                        string hint = (above ? "↑ " : "↓ ") + (live.TargetFret == 0
                            ? I18n.F("S%d · open", live.TargetString)
                            : I18n.F("S%d · F%d", live.TargetString, live.TargetFret));
                        Text(hint, new Vector2(rx, py + 47f), 14, new Color(UiSkin.Gold, a), rw, HorizontalAlignment.Left, 2);
                        return;
                    }
                    if (live.TargetBend > 0)
                    {
                        double targetCents = live.TargetBend * 100.0;
                        float prog = (float)Math.Clamp(1.0 + live.Cents / Math.Max(targetCents, 50.0), 0.0, 1.0);
                        string bendTxt = Highway3D.BendLabel(live.TargetBend);
                        Text(bendTxt, new Vector2(rx, py + 47f), 14, new Color(UiSkin.Gold, a), 36f, HorizontalAlignment.Left, 2);
                        float bx = rx + 34f, bw = Math.Max(40f, rw - 34f);
                        DrawRect(new Rect2(bx, py + 39f, bw, 6f), new Color(UiSkin.Border, 0.7f * a));
                        if (prog > 0f) DrawRect(new Rect2(bx, py + 39f, bw * prog, 6f), new Color(UiSkin.Gold, 0.95f * a));
                        return;
                    }
                }
            }
            else
            {
                Text($"{live.Hz:0} Hz", new Vector2(rx, py + 24f), 15, new Color(UiSkin.Dim, a), rw, HorizontalAlignment.Left, 2);
            }

            // Miniature cents tuning meter (-50c .. 0 .. +50c)
            float by = py + 41f;
            DrawRect(new Rect2(rx, by, rw, 5f), new Color(UiSkin.Border, 0.7f * a));
            float mid = rx + rw * 0.5f;
            DrawLine(new Vector2(mid, by - 3f), new Vector2(mid, by + 8f), new Color(1f, 1f, 1f, 0.45f * a), 1.5f);
            float norm = (float)Math.Clamp(live.Cents / 50.0, -1.0, 1.0);
            float dotX = mid + norm * (rw * 0.5f - 4f);
            Color dotCol = Math.Abs(live.Cents) <= 20.0 ? UiSkin.Green : Math.Abs(live.Cents) <= 35.0 ? UiSkin.Gold : UiSkin.Orange;
            DrawCircle(new Vector2(dotX, by + 2.5f), 4.5f, new Color(dotCol, a), antialiased: true);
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
            bool immersive = app.Game.Immersive;
            bool scored = app.Mode is 1 or 2;
            bool showCombo = scored && (player.Playing || sess.Results.Count > 0);
            void Right(string s, float dy, int fs, Color color) =>
                Text(s, new Vector2(x - (showCombo ? 168 : 0), y + dy), fs, color, w, HorizontalAlignment.Right, 2);

            if (showCombo)
            {
                float scale = immersive ? 1f : .73f;
                DrawCombo(new(Size.X - (immersive ? 137 : 105), immersive ? 167 : y + 53), scale, now);
            }
            if (scored || !immersive)
                DrawFeedback(now, immersive, y + (showCombo ? 187 : 122));
            DrawLivePill(immersive);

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
            }
            else
            {
                Right(I18n.T("LISTENING"), 0, 14, UiSkin.Cyan);
                Right(I18n.T("No scoring"), 35, 22, UiSkin.Text);
            }
            if (sess.Summary != null && sess.SummaryUntil > now)
            {
                var s = sess.Summary;
                Right(s.Learning ? I18n.F("Last loop · %d/%d", s.Completed, s.Total) : I18n.F("Last loop · %.0f %%", s.Acc), 110, 17, UiSkin.Cyan);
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
