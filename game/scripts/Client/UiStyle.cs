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
}
