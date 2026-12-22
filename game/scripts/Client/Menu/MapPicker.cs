using System;
using Artillery.Core;
using Godot;
using static NightArtillery.Client.Localization;

namespace NightArtillery.Client;

/// <summary>Two rows of toggle buttons: landscape (forest hills, desert, mountains) and time of day.</summary>
public sealed class MapPicker
{
    public HBoxContainer BiomeRow { get; } = new();
    public HBoxContainer TimeRow { get; } = new();
    public MapStyle Style { get; private set; }
    public event Action<MapStyle>? Changed;

    public MapPicker(MapStyle style)
    {
        Style = style;
        var biomes = new ButtonGroup();
        foreach (var b in Enum.GetValues<Biome>())
            BiomeRow.AddChild(Toggle(BiomeName(b), biomes, b == style.Biome, () => Set(Style with { Biome = b })));
        var times = new ButtonGroup();
        foreach (var t in Enum.GetValues<DayTime>())
            TimeRow.AddChild(Toggle(TimeName(t), times, t == style.Time, () => Set(Style with { Time = t })));
        BiomeRow.AddThemeConstantOverride("separation", 8);
        TimeRow.AddThemeConstantOverride("separation", 8);
    }

    /// <summary>A row of toggle buttons, one per enum value; calls <paramref name="changed"/> on a new pick.</summary>
    public static HBoxContainer Choice<TEnum>(TEnum value, Func<TEnum, string> name, Action<TEnum> changed, int width = 120, params TEnum[] except)
        where TEnum : struct, Enum
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 8);
        var group = new ButtonGroup();
        foreach (var v in Enum.GetValues<TEnum>())
        {
            if (Array.IndexOf(except, v) >= 0) continue;
            var b = Toggle(name(v), group, v.Equals(value), () => changed(v));
            b.CustomMinimumSize = new Vector2(width, 36);
            row.AddChild(b);
        }
        return row;
    }

    public static string SkillName(BotSkill s) => T($"skill.{s}");

    public static string ModeName(GameMode m) => T($"mode.{m}");

    public static string SiegeMapName(SiegeMapId m) => T($"siegemap.{m}");

    public static string BiomeName(Biome b) => T($"biome.{b}");
    public static string TimeName(DayTime t) => T($"daytime.{t}");
    public static string Describe(MapStyle s) => $"{BiomeName(s.Biome)}, {TimeName(s.Time).ToLowerInvariant()}";

    private void Set(MapStyle s)
    {
        if (s == Style) return;
        Style = s;
        Changed?.Invoke(s);
    }

    internal static Button Toggle(string text, ButtonGroup group, bool on, Action pressed)
    {
        var b = new Button
        {
            Text = text, ToggleMode = true, ButtonGroup = group, ButtonPressed = on,
            CustomMinimumSize = new Vector2(120, 36), FocusMode = Control.FocusModeEnum.All,
        };
        b.AddThemeFontSizeOverride("font_size", 18);
        b.AddThemeColorOverride("font_pressed_color", UiStyle.Accent);
        b.AddThemeStyleboxOverride("pressed", UiStyle.Box(new Color(0.22f, 0.16f, 0.07f, 0.95f), 2, 4, 8));
        b.Pressed += pressed;
        return b;
    }
}
