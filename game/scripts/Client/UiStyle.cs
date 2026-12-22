using Godot;

namespace NightArtillery.Client;

public static class UiStyle
{
    public static readonly Color Panel = new(0.03f, 0.04f, 0.06f, 0.72f);
    public static readonly Color Border = new(0.55f, 0.48f, 0.32f, 0.55f);
    public static readonly Color Accent = new(1.0f, 0.72f, 0.32f);
    public static readonly Color Text = new(0.90f, 0.88f, 0.82f);
    public static readonly Color Dim = new(0.60f, 0.60f, 0.58f);
    public static readonly Color Danger = new(0.95f, 0.25f, 0.18f);
    public static readonly Color Good = new(0.35f, 0.85f, 0.40f);

    public static StyleBoxFlat Box(Color? bg = null, int border = 1, int radius = 4, int pad = 10)
    {
        var s = new StyleBoxFlat
        {
            BgColor = bg ?? Panel,
            BorderColor = Border,
            CornerRadiusTopLeft = radius, CornerRadiusTopRight = radius,
            CornerRadiusBottomLeft = radius, CornerRadiusBottomRight = radius,
            ContentMarginLeft = pad, ContentMarginRight = pad, ContentMarginTop = pad * 0.7f, ContentMarginBottom = pad * 0.7f,
        };
        s.SetBorderWidthAll(border);
        return s;
    }

    public static Label Label(string text, int size = 18, Color? color = null, bool shadow = true)
    {
        var l = new Label { Text = text };
        l.AddThemeFontSizeOverride("font_size", size);
        l.AddThemeColorOverride("font_color", color ?? Text);
        if (shadow)
        {
            l.AddThemeColorOverride("font_shadow_color", new Color(0, 0, 0, 0.8f));
            l.AddThemeConstantOverride("shadow_offset_x", 1);
            l.AddThemeConstantOverride("shadow_offset_y", 2);
        }
        return l;
    }

    public static PanelContainer PanelOf(Control content, Color? bg = null)
    {
        var p = new PanelContainer();
        p.AddThemeStyleboxOverride("panel", Box(bg));
        p.AddChild(content);
        return p;
    }

    public static ProgressBar Bar(Color fill, float height = 14)
    {
        var bar = new ProgressBar { ShowPercentage = false, CustomMinimumSize = new Vector2(0, height), MaxValue = 1 };
        var bg = new StyleBoxFlat { BgColor = new Color(0, 0, 0, 0.55f) };
        bg.SetCornerRadiusAll(3);
        var fg = new StyleBoxFlat { BgColor = fill };
        fg.SetCornerRadiusAll(3);
        bar.AddThemeStyleboxOverride("background", bg);
        bar.AddThemeStyleboxOverride("fill", fg);
        return bar;
    }

    /// <summary>Merges the game's look for buttons and inputs into the default theme, once at startup.</summary>
    private static ImageTexture EmptyBox(Color color)
    {
        const int size = 16, from = 1, to = 14;
        var img = Image.CreateEmpty(size, size, false, Image.Format.Rgba8);
        for (int i = from; i <= to; i++)
            foreach (var (x, y) in new[] { (i, from), (i, to), (from, i), (to, i) }) img.SetPixel(x, y, color);
        return ImageTexture.CreateFromImage(img);
    }

    public static void InstallTheme()
    {
        var t = new Theme();
        StyleBoxFlat Btn(Color bg, Color border, int bw = 1)
        {
            var b = Box(bg, bw, 3, 14);
            b.BorderColor = border;
            b.ContentMarginTop = 9; b.ContentMarginBottom = 9;
            return b;
        }
        var dark = new Color(0.06f, 0.07f, 0.09f, 0.88f);
        var hover = new Color(0.16f, 0.13f, 0.08f, 0.95f);
        foreach (var type in new[] { "Button", "OptionButton", "MenuButton" })
        {
            t.SetStylebox("normal", type, Btn(dark, Border));
            t.SetStylebox("hover", type, Btn(hover, Accent));
            t.SetStylebox("pressed", type, Btn(new Color(0.28f, 0.2f, 0.08f, 0.95f), Accent, 2));
            t.SetStylebox("focus", type, Btn(new Color(0, 0, 0, 0), Accent));
            t.SetStylebox("disabled", type, Btn(new Color(0.04f, 0.04f, 0.05f, 0.6f), new Color(0.3f, 0.3f, 0.3f, 0.4f)));
            t.SetColor("font_color", type, Text);
            t.SetColor("font_hover_color", type, Accent);
            t.SetColor("font_pressed_color", type, Accent);
            t.SetColor("font_focus_color", type, Text);
            t.SetColor("font_disabled_color", type, new Color(0.45f, 0.45f, 0.45f));
            t.SetFontSize("font_size", type, 20);
        }
        foreach (var type in new[] { "CheckBox", "CheckButton" })
        {
            t.SetColor("font_color", type, Text);
            t.SetColor("font_hover_color", type, Accent);
            t.SetColor("font_pressed_color", type, Text);
            t.SetFontSize("font_size", type, 18);
        }
        // The engine's own empty box is as dark as our panels: an option that is off looked like no option at all
        t.SetIcon("unchecked", "CheckBox", EmptyBox(Dim));
        t.SetIcon("unchecked_disabled", "CheckBox", EmptyBox(new Color(0.4f, 0.4f, 0.4f)));
        foreach (var type in new[] { "LineEdit", "SpinBox" })
        {
            t.SetStylebox("normal", type, Btn(new Color(0, 0, 0, 0.55f), Border));
            t.SetStylebox("focus", type, Btn(new Color(0, 0, 0, 0), Accent));
            t.SetColor("font_color", type, Text);
            t.SetColor("caret_color", type, Accent);
            t.SetFontSize("font_size", type, 20);
        }
        t.SetFontSize("font_size", "PopupMenu", 18);
        t.SetStylebox("slider", "HSlider", Box(new Color(0, 0, 0, 0.6f), 1, 3, 3));
        var fill = new StyleBoxFlat { BgColor = Accent, ContentMarginTop = 3, ContentMarginBottom = 3 };
        fill.SetCornerRadiusAll(3);
        t.SetStylebox("grabber_area", "HSlider", fill);
        t.SetStylebox("grabber_area_highlight", "HSlider", fill);
        ThemeDB.GetDefaultTheme().MergeWith(t);
    }

    /// <summary>The medal from assets/achievements; a painted {id}.png beats the drawn {id}.svg.</summary>
    public static TextureRect AchievementIcon(string id, int size, bool earned = true)
    {
        var path = $"res://assets/achievements/{id}.png";
        if (!ResourceLoader.Exists(path)) path = $"res://assets/achievements/{id}.svg";
        return new TextureRect
        {
            Texture = GD.Load<Texture2D>(path), CustomMinimumSize = new Vector2(size, size),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            MouseFilter = Control.MouseFilterEnum.Ignore, Modulate = earned ? Colors.White : new Color(0.55f, 0.55f, 0.6f),
        };
    }

    public static Button Button(string text, System.Action onPressed, int minWidth = 0)
    {
        var b = new Button { Text = text, CustomMinimumSize = new Vector2(minWidth, 0), FocusMode = Control.FocusModeEnum.All };
        b.Pressed += onPressed;
        Audio.Sfx.Hook(b);
        return b;
    }

    /// <summary>A full-screen dark veil behind modal menus.</summary>
    public static ColorRect Veil(float alpha = 0.6f)
    {
        var v = new ColorRect { Color = new Color(0.01f, 0.012f, 0.02f, alpha), MouseFilter = Control.MouseFilterEnum.Stop };
        v.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        return v;
    }
}
