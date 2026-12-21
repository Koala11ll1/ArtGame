using System;
using System.Linq;
using Godot;
using static NightArtillery.Client.Localization;

namespace NightArtillery.Client;

/// <summary>Settings form shared by the main menu and the pause menu. Every change is saved and applied at once.</summary>
public partial class SettingsPanel : PanelContainer
{
    private Settings _s = null!;
    /// <summary>Raised after any change; the argument says whether the language changed (texts must be rebuilt).</summary>
    public event Action<bool>? Changed;
    public event Action? Closed;

    public static SettingsPanel Create(Settings s)
    {
        var p = new SettingsPanel { _s = s, Name = "Settings", CustomMinimumSize = new Vector2(560, 0) };
        p.AddThemeStyleboxOverride("panel", UiStyle.Box(new Color(0.03f, 0.04f, 0.06f, 0.9f), 1, 6, 26));
        p.Build();
        return p;
    }

    private void Build()
    {
        foreach (var c in GetChildren()) { RemoveChild(c); c.QueueFree(); }
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 14);
        AddChild(col);
        col.AddChild(UiStyle.Label(T("settings.title"), 28, UiStyle.Accent));

        var grid = new GridContainer { Columns = 2 };
        grid.AddThemeConstantOverride("h_separation", 24);
        grid.AddThemeConstantOverride("v_separation", 12);
        col.AddChild(grid);

        // Language
        var lang = new OptionButton { CustomMinimumSize = new Vector2(260, 0) };
        lang.AddItem("Українська");
        lang.AddItem("English");
        lang.Selected = _s.Locale == "en" ? 1 : 0;
        lang.ItemSelected += i =>
        {
            _s.Locale = i == 1 ? "en" : "uk";
            TranslationServer.SetLocale(_s.Locale);
            Commit(true);
            Callable.From(Build).CallDeferred();
        };
        AddRow(grid, "settings.language", lang);

        // Window
        var full = new CheckBox { ButtonPressed = _s.Fullscreen };
        var res = new OptionButton();
        foreach (var r in Settings.Resolutions) res.AddItem($"{r.X} × {r.Y}");
        res.Selected = Math.Max(0, Array.IndexOf(Settings.Resolutions, _s.Resolution));
        res.Disabled = _s.Fullscreen;
        full.Toggled += on =>
        {
            _s.Fullscreen = on;
            res.Disabled = on;
            _s.ApplyWindow();
            Commit(false);
        };
        res.ItemSelected += i =>
        {
            _s.Resolution = Settings.Resolutions[i];
            _s.ApplyWindow();
            Commit(false);
        };
        AddRow(grid, "settings.fullscreen", full);
        AddRow(grid, "settings.resolution", res);

        // Graphics: a preset sets the costly effects at once and suggests fog and trees, which stay adjustable
        var quality = new OptionButton();
        foreach (var q in Enum.GetValues<GraphicsQuality>()) quality.AddItem(T($"settings.quality_{q.ToString().ToLowerInvariant()}"));
        quality.Selected = (int)_s.Quality;
        quality.ItemSelected += i =>
        {
            _s.Quality = (GraphicsQuality)(int)i;
            (_s.VolumetricFog, _s.TreeDensity) = Graphics.Suggested(_s.Quality);
            Graphics.Apply(GetTree().Root, _s.Quality);
            ApplyFogLive(_s.VolumetricFog);
            Commit(false);
            Callable.From(Build).CallDeferred();
        };
        AddRow(grid, "settings.quality", quality);
        var fps = new CheckBox { ButtonPressed = _s.ShowFps };
        fps.Toggled += on => { _s.ShowFps = on; Commit(false); };
        AddRow(grid, "settings.fps", fps);
        var fog = new CheckBox { ButtonPressed = _s.VolumetricFog };
        fog.Toggled += on =>
        {
            _s.VolumetricFog = on;
            ApplyFogLive(on);
            Commit(false);
        };
        AddRow(grid, "settings.fog", fog);
        AddRow(grid, "settings.trees", Slider(0, 2, 0.1, _s.TreeDensity, v => _s.TreeDensity = (float)v, v => $"{v * 100:0}%"));
        AddRow(grid, "settings.mouse", Slider(0.25, 3, 0.05, _s.MouseSensitivity, v => _s.MouseSensitivity = (float)v, v => $"×{v:0.00}"));
        AddRow(grid, "settings.minimap", Slider(0, 420, 20, _s.MinimapSize, v => _s.MinimapSize = (int)v, v => v > 0 ? $"{v:0}" : T("settings.off")));

        // Audio: applied live; the interface slider ticks so you hear the level
        string Pct(double v) => $"{v * 100:0}%";
        void Vol(string key, float value, Action<float> set, bool tick = false) =>
            AddRow(grid, key, Slider(0, 1, 0.05, value, v => { set((float)v); Audio.Sfx.ApplyVolumes(_s); if (tick) Audio.Sfx.Ui(Audio.SoundBank.UiClick); }, Pct));
        Vol("settings.vol_master", _s.MasterVolume, v => _s.MasterVolume = v, tick: true);
        Vol("settings.vol_sfx", _s.SfxVolume, v => _s.SfxVolume = v);
        Vol("settings.vol_ui", _s.UiVolume, v => _s.UiVolume = v, tick: true);
        Vol("settings.vol_ambient", _s.AmbientVolume, v => _s.AmbientVolume = v);

        col.AddChild(UiStyle.Label(T("settings.next_match"), 14, UiStyle.Dim));
        var logs = UiStyle.Button(T("settings.logs"), CrashLog.OpenFolder, 260);
        logs.TooltipText = T("settings.logs_hint");
        logs.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        col.AddChild(logs);
        var back = UiStyle.Button(T("menu.back"), () => { _s.Save(); Closed?.Invoke(); }, 200);
        back.SizeFlagsHorizontal = SizeFlags.ShrinkEnd;
        col.AddChild(back);
    }

    private void Commit(bool languageChanged)
    {
        _s.Save();
        Changed?.Invoke(languageChanged);
    }

    /// <summary>Volumetric fog is the one graphics setting that applies to the running scene.</summary>
    private void ApplyFogLive(bool on)
    {
        foreach (var n in GetTree().Root.FindChildren("*", nameof(WorldEnvironment), true, false).OfType<WorldEnvironment>())
            if (n.Environment != null) n.Environment.VolumetricFogEnabled = on;
    }

    internal static void AddRow(GridContainer grid, string key, Control control)
    {
        var l = UiStyle.Label(T(key), 19);
        l.CustomMinimumSize = new Vector2(220, 0);
        grid.AddChild(l);
        control.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        grid.AddChild(control);
    }

    private Control Slider(double min, double max, double step, double value, Action<double> set, Func<double, string> format)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 12);
        var slider = new HSlider
        {
            MinValue = min, MaxValue = max, Step = step, Value = value,
            CustomMinimumSize = new Vector2(220, 28), SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
        };
        var label = UiStyle.Label(format(value), 18, UiStyle.Accent);
        label.CustomMinimumSize = new Vector2(70, 0);
        slider.ValueChanged += v => { set(v); label.Text = format(v); };
        slider.DragEnded += _ => Commit(false);
        row.AddChild(slider);
        row.AddChild(label);
        return row;
    }
}
