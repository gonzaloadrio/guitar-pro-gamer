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

        public static Theme MakeTheme(bool menus = false)
        {
            Color accent = menus ? Stage.Mint : Accent, text = menus ? Stage.Paper : Text,
                dim = menus ? Stage.Muted : Dim, field = menus ? Stage.Field : Field,
                border = menus ? Stage.Rule : Border, bg = menus ? Stage.Well : Bg2,
                panel = menus ? Stage.Surface : Panel, solid = menus ? Stage.Surface : PanelSolid;
            int corner = menus ? 3 : 10;
            var t = new Theme { DefaultFont = menus ? Stage.Body : MainFont, DefaultFontSize = 15 };
            t.SetColor("font_color", "Label", text);
            foreach (var cls in new[] { "Button", "OptionButton", "MenuButton" })
            {
                t.SetStylebox("normal", cls, Box(field, border, corner));
                t.SetStylebox("hover", cls, Box(field.Lightened(0.1f), accent, corner));
                t.SetStylebox("pressed", cls, Box(accent, accent, corner));
                t.SetStylebox("disabled", cls, Box(field.Darkened(0.3f), border.Darkened(0.3f), corner));
                t.SetStylebox("focus", cls, Box(new Color(0, 0, 0, 0), accent, corner, 2));
                t.SetColor("font_color", cls, text);
                t.SetColor("font_hover_color", cls, Colors.White);
                t.SetColor("font_pressed_color", cls, new Color("#04121a"));
                t.SetColor("font_disabled_color", cls, dim);
                t.SetColor("icon_normal_color", cls, text);
                t.SetColor("icon_hover_color", cls, Colors.White);
                t.SetColor("icon_pressed_color", cls, new Color("#04121a"));
            }
            t.SetStylebox("hover_pressed", "Button", Box(accent.Lightened(0.15f), accent, corner));
            t.SetColor("font_hover_pressed_color", "Button", new Color("#04121a"));
            foreach (var sb in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled", "focus" })
                t.SetStylebox(sb, "CheckBox", new StyleBoxEmpty());
            foreach (var c in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_hover_pressed_color" })
                t.SetColor(c, "CheckBox", c.Contains("hover") ? Colors.White : text);
            t.SetStylebox("normal", "LineEdit", Box(bg, border, corner));
            t.SetStylebox("focus", "LineEdit", Box(bg, accent, corner));
            t.SetColor("font_color", "LineEdit", text);
            t.SetStylebox("panel", "PanelContainer", Box(panel, border, 14, 1, new Vector4(14, 12, 14, 12)));
            t.SetStylebox("panel", "Panel", Box(panel, border, 14));
            t.SetStylebox("panel", "PopupMenu", Box(solid, accent, 8, 1, new Vector4(6, 4, 6, 4)));
            t.SetStylebox("hover", "PopupMenu", Box(accent.Darkened(0.55f), null, 6));
            t.SetColor("font_color", "PopupMenu", text);
            t.SetColor("font_hover_color", "PopupMenu", Colors.White);
            var track = Box(bg, border, 5, 1, new Vector4(0, 0, 0, 0)); track.ContentMarginTop = 3; track.ContentMarginBottom = 3;
            t.SetStylebox("slider", "HSlider", track);
            t.SetStylebox("grabber_area", "HSlider", Box(accent.Darkened(0.2f), null, 5, 0, new Vector4(0, 0, 0, 0)));
            t.SetStylebox("grabber_area_highlight", "HSlider", Box(accent, null, 5, 0, new Vector4(0, 0, 0, 0)));
            var vtrack = Box(bg, border, 5, 1, new Vector4(0, 0, 0, 0)); vtrack.ContentMarginLeft = 3; vtrack.ContentMarginRight = 3;
            t.SetStylebox("slider", "VSlider", vtrack);
            t.SetStylebox("grabber_area", "VSlider", Box(accent.Darkened(0.2f), null, 5, 0, new Vector4(0, 0, 0, 0)));
            t.SetStylebox("grabber_area_highlight", "VSlider", Box(accent, null, 5, 0, new Vector4(0, 0, 0, 0)));
            t.SetStylebox("background", "ProgressBar", Box(bg, border, 7, 1, new Vector4(0, 0, 0, 0)));
            t.SetStylebox("fill", "ProgressBar", Box(accent, null, 7, 0, new Vector4(0, 0, 0, 0)));
            t.SetColor("font_color", "ProgressBar", text);
            t.SetStylebox("scroll", "VScrollBar", Box(bg, null, 4, 0, new Vector4(0, 0, 0, 0)));
            t.SetStylebox("grabber", "VScrollBar", Box(border, null, 4, 0, new Vector4(0, 0, 0, 0)));
            t.SetStylebox("panel", "ItemList", Box(bg, border, 10, 1, new Vector4(6, 6, 6, 6)));
            t.SetColor("font_color", "ItemList", text);
            t.SetColor("font_selected_color", "ItemList", Colors.White);
            t.SetStylebox("selected", "ItemList", Box(accent.Darkened(0.45f), accent, 8, 1, new Vector4(4, 2, 4, 2)));
            t.SetStylebox("selected_focus", "ItemList", Box(accent.Darkened(0.4f), accent, 8, 1, new Vector4(4, 2, 4, 2)));
            t.SetConstant("v_separation", "ItemList", 6);
            t.SetStylebox("panel", "Tree", Box(bg, border, 10, 1, new Vector4(6, 6, 6, 6)));
            t.SetStylebox("focus", "Tree", new StyleBoxEmpty());
            t.SetStylebox("selected", "Tree", Box(accent.Darkened(0.5f), null, 6, 0, new Vector4(4, 2, 4, 2)));
            t.SetStylebox("selected_focus", "Tree", Box(accent.Darkened(0.4f), null, 6, 0, new Vector4(4, 2, 4, 2)));
            t.SetStylebox("hovered", "Tree", Box(field, null, 6, 0, new Vector4(4, 2, 4, 2)));
            foreach (var sb in new[] { "title_button_normal", "title_button_hover", "title_button_pressed" })
                t.SetStylebox(sb, "Tree", Box(sb.EndsWith("normal") ? solid : field, null, 6, 0, new Vector4(8, 6, 8, 6)));
            t.SetColor("title_button_color", "Tree", dim);
            t.SetColor("font_color", "Tree", text);
            t.SetColor("font_selected_color", "Tree", Colors.White);
            t.SetColor("guide_color", "Tree", new Color(1, 1, 1, 0.04f));
            t.SetConstant("v_separation", "Tree", 7);
            t.SetConstant("draw_guides", "Tree", 1);
            t.SetFontSize("font_size", "Tree", 15);
            t.SetFontSize("title_button_font_size", "Tree", 12);
            if (menus)
            {
                t.SetIcon("checked", "CheckBox", Icon("check"));
                t.SetIcon("unchecked", "CheckBox", Icon("unchecked"));
                t.SetConstant("h_separation", "CheckBox", 8);
                foreach (string state in new[] { "grabber", "grabber_highlight" })
                {
                    t.SetIcon(state, "HSlider", Icon("handle"));
                    t.SetIcon(state, "VSlider", Icon("fader"));
                }
                t.SetStylebox("focus", "CheckBox", Box(Colors.Transparent, Stage.Paper, 3, 1, Vector4.Zero));
                t.SetStylebox("separator", "HSeparator", new StyleBoxLine { Color = border, Thickness = 1 });
                t.SetColor("font_placeholder_color", "LineEdit", dim);
                t.SetColor("caret_color", "LineEdit", accent);
                t.SetStylebox("panel", "PanelContainer", Stage.Panel(new Vector4(14, 12, 14, 12)));
                foreach (var cls in new[] { "Button", "MenuButton", "OptionButton" })
                {
                    t.SetColor("font_focus_color", cls, text);
                    t.SetColor("icon_normal_color", cls, accent);
                    var focus = Box(Colors.Transparent, Stage.Paper, corner, 2);
                    focus.SetExpandMarginAll(2);
                    t.SetStylebox("focus", cls, focus);
                }
            }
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

        public static string Stars(int n) => new string('★', n) + new string('☆', 3 - n);
    }
}
