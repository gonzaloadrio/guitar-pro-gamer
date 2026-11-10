using System;
using Godot;

namespace GuitarProGamer
{
    /// <summary>Colors and dark glass theme of the application.</summary>
    public static class UiSkin
    {
        public static readonly Color Bg = new("#090c18");
        public static readonly Color Bg2 = new("#0d1120");
        public static readonly Color Panel = new(0.075f, 0.095f, 0.17f, 0.88f);
        public static readonly Color PanelSolid = new("#131a2d");
        public static readonly Color Field = new("#1b2440");
        public static readonly Color Border = new("#2c3a63");
        public static readonly Color Accent = new("#35e0ff");
        public static readonly Color Gold = new("#ffd23a");
        public static readonly Color Text = new("#e9efff");
        public static readonly Color Dim = new("#8190b5");
        public static readonly Color Green = new("#46e06a");
        public static readonly Color Red = new("#ff4d5e");
        public static readonly Color Orange = new("#ff9a3c");
        public static readonly Color Violet = new("#b865ff");
        public static readonly Color Cyan = new("#8fe9ff");
        public static readonly Color Stroke = new("#ffb347");

        static readonly System.Collections.Generic.Dictionary<string, Texture2D> Icons = new();
        static Font _font;

        public static Font MainFont
        {
            get
            {
                if (_font != null) return _font;
                var sf = new SystemFont { FontNames = new[] { "Inter", "Segoe UI", "SF Pro Display", "Noto Sans", "Cantarell", "DejaVu Sans", "sans-serif" }, Antialiasing = TextServer.FontAntialiasing.Lcd };
                _font = sf;
                return _font;
            }
        }

        static Font _bold;
        /// <summary>Heavy italic face for titles and menu entries.</summary>
        public static Font TitleFont => _bold ??= new SystemFont { FontNames = new[] { "Inter", "Segoe UI", "SF Pro Display", "Noto Sans", "Cantarell", "DejaVu Sans", "sans-serif" }, FontWeight = 800, FontItalic = true, Antialiasing = TextServer.FontAntialiasing.Gray };

        public static Texture2D Icon(string name)
        {
            if (!Icons.TryGetValue(name, out var t)) Icons[name] = t = GD.Load<Texture2D>($"res://icons/{name}.svg");
            return t;
        }

        public static StyleBoxFlat Box(Color bg, Color? border = null, int radius = 10, int bw = 1, Vector4? pad = null)
        {
            var s = new StyleBoxFlat { BgColor = bg, BorderColor = border ?? new Color(0, 0, 0, 0) };
            int b = border.HasValue && border.Value.A > 0 ? bw : 0;
            s.SetBorderWidthAll(b);
            s.SetCornerRadiusAll(radius);
            var p = pad ?? new Vector4(12, 7, 12, 7);
            s.ContentMarginLeft = p.X; s.ContentMarginTop = p.Y; s.ContentMarginRight = p.Z; s.ContentMarginBottom = p.W;
            s.AntiAliasing = true;
            return s;
        }

        public static Theme MakeTheme()
        {
            var t = new Theme { DefaultFont = MainFont, DefaultFontSize = 15 };
            t.SetColor("font_color", "Label", Text);
            foreach (var cls in new[] { "Button", "OptionButton", "MenuButton" })
            {
                t.SetStylebox("normal", cls, Box(Field, Border));
                t.SetStylebox("hover", cls, Box(Field.Lightened(0.1f), Accent));
                t.SetStylebox("pressed", cls, Box(Accent, Accent));
                t.SetStylebox("disabled", cls, Box(Field.Darkened(0.3f), Border.Darkened(0.3f)));
                t.SetStylebox("focus", cls, Box(new Color(0, 0, 0, 0), Accent, 10, 2));
                t.SetColor("font_color", cls, Text);
                t.SetColor("font_hover_color", cls, Colors.White);
                t.SetColor("font_pressed_color", cls, new Color("#04121a"));
                t.SetColor("font_disabled_color", cls, Dim);
                t.SetColor("icon_normal_color", cls, Text);
                t.SetColor("icon_hover_color", cls, Colors.White);
                t.SetColor("icon_pressed_color", cls, new Color("#04121a"));
            }
            t.SetStylebox("hover_pressed", "Button", Box(Accent.Lightened(0.15f), Accent));
            t.SetColor("font_hover_pressed_color", "Button", new Color("#04121a"));
            foreach (var sb in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled", "focus" })
                t.SetStylebox(sb, "CheckBox", new StyleBoxEmpty());
            foreach (var c in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_hover_pressed_color" })
                t.SetColor(c, "CheckBox", c.Contains("hover") ? Colors.White : Text);
            t.SetStylebox("normal", "LineEdit", Box(Bg2, Border));
            t.SetStylebox("focus", "LineEdit", Box(Bg2, Accent));
            t.SetColor("font_color", "LineEdit", Text);
            t.SetStylebox("panel", "PanelContainer", Box(Panel, Border, 14, 1, new Vector4(14, 12, 14, 12)));
            t.SetStylebox("panel", "Panel", Box(Panel, Border, 14));
            t.SetStylebox("panel", "PopupMenu", Box(PanelSolid, Accent, 8, 1, new Vector4(6, 4, 6, 4)));
            t.SetStylebox("hover", "PopupMenu", Box(Accent.Darkened(0.55f), null, 6));
            t.SetColor("font_color", "PopupMenu", Text);
            t.SetColor("font_hover_color", "PopupMenu", Colors.White);
            var track = Box(Bg2, Border, 5, 1, new Vector4(0, 0, 0, 0)); track.ContentMarginTop = 3; track.ContentMarginBottom = 3;
            t.SetStylebox("slider", "HSlider", track);
            t.SetStylebox("grabber_area", "HSlider", Box(Accent.Darkened(0.2f), null, 5, 0, new Vector4(0, 0, 0, 0)));
            t.SetStylebox("grabber_area_highlight", "HSlider", Box(Accent, null, 5, 0, new Vector4(0, 0, 0, 0)));
            var vtrack = Box(Bg2, Border, 5, 1, new Vector4(0, 0, 0, 0)); vtrack.ContentMarginLeft = 3; vtrack.ContentMarginRight = 3;
            t.SetStylebox("slider", "VSlider", vtrack);
            t.SetStylebox("grabber_area", "VSlider", Box(Accent.Darkened(0.2f), null, 5, 0, new Vector4(0, 0, 0, 0)));
            t.SetStylebox("grabber_area_highlight", "VSlider", Box(Accent, null, 5, 0, new Vector4(0, 0, 0, 0)));
            t.SetStylebox("background", "ProgressBar", Box(Bg2, Border, 7, 1, new Vector4(0, 0, 0, 0)));
            t.SetStylebox("fill", "ProgressBar", Box(Accent, null, 7, 0, new Vector4(0, 0, 0, 0)));
            t.SetColor("font_color", "ProgressBar", Text);
            t.SetStylebox("scroll", "VScrollBar", Box(Bg2, null, 4, 0, new Vector4(0, 0, 0, 0)));
            t.SetStylebox("grabber", "VScrollBar", Box(Border, null, 4, 0, new Vector4(0, 0, 0, 0)));
            t.SetStylebox("panel", "ItemList", Box(Bg2, Border, 10, 1, new Vector4(6, 6, 6, 6)));
            t.SetColor("font_color", "ItemList", Text);
            t.SetColor("font_selected_color", "ItemList", Colors.White);
            t.SetStylebox("selected", "ItemList", Box(Accent.Darkened(0.45f), Accent, 8, 1, new Vector4(4, 2, 4, 2)));
            t.SetStylebox("selected_focus", "ItemList", Box(Accent.Darkened(0.4f), Accent, 8, 1, new Vector4(4, 2, 4, 2)));
            t.SetConstant("v_separation", "ItemList", 6);
            t.SetStylebox("panel", "Tree", Box(Bg2, Border, 10, 1, new Vector4(6, 6, 6, 6)));
            t.SetStylebox("focus", "Tree", new StyleBoxEmpty());
            t.SetStylebox("selected", "Tree", Box(Accent.Darkened(0.5f), null, 6, 0, new Vector4(4, 2, 4, 2)));
            t.SetStylebox("selected_focus", "Tree", Box(Accent.Darkened(0.4f), null, 6, 0, new Vector4(4, 2, 4, 2)));
            t.SetStylebox("hovered", "Tree", Box(Field, null, 6, 0, new Vector4(4, 2, 4, 2)));
            foreach (var sb in new[] { "title_button_normal", "title_button_hover", "title_button_pressed" })
                t.SetStylebox(sb, "Tree", Box(sb.EndsWith("normal") ? PanelSolid : Field, null, 6, 0, new Vector4(8, 6, 8, 6)));
            t.SetColor("title_button_color", "Tree", Dim);
            t.SetColor("font_color", "Tree", Text);
            t.SetColor("font_selected_color", "Tree", Colors.White);
            t.SetColor("guide_color", "Tree", new Color(1, 1, 1, 0.04f));
            t.SetConstant("v_separation", "Tree", 7);
            t.SetConstant("draw_guides", "Tree", 1);
            t.SetFontSize("font_size", "Tree", 15);
            t.SetFontSize("title_button_font_size", "Tree", 12);
            return t;
        }

        // ---------------------------------------------------------------- small builders
        public static Label Lbl(string text, int size = 15, Color? c = null, HorizontalAlignment h = HorizontalAlignment.Left)
        {
            var l = new Label { Text = text, HorizontalAlignment = h };
            l.AddThemeFontSizeOverride("font_size", size);
            if (c.HasValue) l.AddThemeColorOverride("font_color", c.Value);
            return l;
        }

        public static Button Btn(string text, Action onPress = null, string icon = null, bool toggle = false)
        {
            var b = new Button { Text = text, ToggleMode = toggle, FocusMode = Control.FocusModeEnum.None };
            if (icon != null) { b.Icon = Icon(icon); b.ExpandIcon = false; b.AddThemeConstantOverride("icon_max_width", 20); }
            if (onPress != null) b.Pressed += onPress;
            return b;
        }

        public static Button IconBtn(string icon, string tip, Action onPress = null, bool toggle = false, int w = 44, int h = 40)
        {
            var b = Btn("", onPress, icon, toggle);
            b.CustomMinimumSize = new Vector2(w, h);
            b.TooltipText = tip;
            b.IconAlignment = HorizontalAlignment.Center;
            b.AddThemeConstantOverride("icon_max_width", 22);
            return b;
        }

        public static HBoxContainer Row(params Control[] kids)
        {
            var r = new HBoxContainer();
            r.AddThemeConstantOverride("separation", 10);
            foreach (var k in kids) r.AddChild(k);
            return r;
        }

        public static VBoxContainer Col(int sep = 8, params Control[] kids)
        {
            var r = new VBoxContainer();
            r.AddThemeConstantOverride("separation", sep);
            foreach (var k in kids) r.AddChild(k);
            return r;
        }

        public static Control Spacer(bool expand = true, int w = 0)
        {
            var c = new Control { CustomMinimumSize = new Vector2(w, 0) };
            if (expand) c.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            return c;
        }

        public static HSlider Slider(double min, double max, double val, double step = 1, int w = 160)
        {
            return new HSlider { MinValue = min, MaxValue = max, Value = val, Step = step, CustomMinimumSize = new Vector2(w, 22), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        }

        public static ColorRect Gradient(Color a, Color b) => new() { Color = a };

        /// <summary>Full-screen animated aurora background.</summary>
        public static ColorRect Aurora(float energy = 0.5f)
        {
            var r = new ColorRect { Color = Colors.Black, MouseFilter = Control.MouseFilterEnum.Ignore };
            r.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            var m = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/aurora.gdshader") };
            m.SetShaderParameter("energy", energy);
            r.Material = m;
            return r;
        }

        public static string Stars(int n) => new string('★', n) + new string('☆', 3 - n);
    }
}
