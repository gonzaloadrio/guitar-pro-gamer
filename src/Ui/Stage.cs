using Godot;

namespace GuitarProGamer
{
    /// <summary>Concert poster palette, typography and components for menus only.</summary>
    public static class Stage
    {
        public static readonly Color Ink = new("#0a111c"), Paper = new("#ffefd2"), Flame = new("#ff592e"),
            Mint = new("#56e2d5"), Gold = new("#ffbd4a"), Muted = new("#adbac8"),
            Surface = new("#141e2c"), Well = new("#0c1420"), Field = new("#202f40"), Rule = new("#354657");
        static Font display, body;
        public static Font Body => body ??= GD.Load<Font>("res://art/FiraSans-Regular.ttf");
        public static Font Display => display ??= GD.Load<Font>("res://art/FiraSansCompressed-HeavyItalic.ttf");

        public static Label Heading(string text, int size, Color? color = null)
        {
            var label = UiSkin.Lbl(text, size, color ?? Paper);
            label.Uppercase = true;
            label.AddThemeFontOverride("font", Display);
            return label;
        }

        public static TextureRect Mark(int size)
        {
            return new TextureRect { Texture = GD.Load<Texture2D>("res://icon.svg"),
                CustomMinimumSize = Vector2.One * size, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, MouseFilter = Control.MouseFilterEnum.Ignore };
        }

        public static Control Backdrop(float shade = 0)
        {
            var bg = new ColorRect { Color = Ink, MouseFilter = Control.MouseFilterEnum.Ignore };
            bg.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            var art = new TextureRect { Texture = GD.Load<Texture2D>("res://art/concert.png"),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
                MouseFilter = Control.MouseFilterEnum.Ignore, Modulate = new Color(1, 1, 1, 1 - shade) };
            art.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            bg.AddChild(art);
            if (shade == 0)
            {
                // Leave the bottom edge under the controls, keeping the player's face in frame.
                art.StretchMode = TextureRect.StretchModeEnum.Scale;
                art.Material = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/aurora.gdshader") };
                void FitPoster()
                {
                    float height = Mathf.Min(bg.Size.Y - 90, bg.Size.X * .6f);
                    float width = height * art.Texture.GetWidth() / art.Texture.GetHeight();
                    art.OffsetLeft = Mathf.Max(0, bg.Size.X - width);
                    art.OffsetBottom = height - bg.Size.Y;
                }
                bg.Resized += FitPoster;
                FitPoster();
            }
            return bg;
        }

        public static StyleBoxFlat Panel(Vector4 padding)
        {
            var box = UiSkin.Box(Surface, Rule, 4, 1, padding);
            box.ShadowColor = new Color("#02071099");
            box.ShadowSize = 14;
            box.ShadowOffset = new Vector2(0, 6);
            return box;
        }

        public static void ActionStyle(Button b, int size, bool primary = true)
        {
            b.Text = b.Text.ToUpperInvariant();
            b.AddThemeFontOverride("font", Display);
            b.AddThemeFontSizeOverride("font_size", size);
            b.AddThemeConstantOverride("h_separation", 8);
            var normal = UiSkin.Box(primary ? Flame : Well, primary ? Flame : Paper, 3, 2);
            var hover = UiSkin.Box(primary ? new Color("#ff8050") : Field, primary ? Flame : Paper, 3, 2);
            var focus = UiSkin.Box(Colors.Transparent, primary ? Paper : Mint, 3, 2);
            focus.SetExpandMarginAll(3);
            b.AddThemeStyleboxOverride("normal", normal);
            b.AddThemeStyleboxOverride("hover", hover);
            b.AddThemeStyleboxOverride("focus", focus);
            foreach (string state in new[] { "normal", "hover", "focus" })
            {
                b.AddThemeColorOverride("icon_" + state + "_color", primary ? Ink : Paper);
                b.AddThemeColorOverride(state == "normal" ? "font_color" : "font_" + state + "_color", primary ? Ink : Paper);
            }
        }

        public static PanelContainer Group(Control contents, Vector4? pad = null)
        {
            var panel = new PanelContainer();
            panel.AddThemeStyleboxOverride("panel", UiSkin.Box(Well, null, 3, 0, pad ?? new Vector4(14, 12, 14, 12)));
            panel.AddChild(contents);
            return panel;
        }
    }
}
