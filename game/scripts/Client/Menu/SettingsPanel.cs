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

        var tabs = new HBoxContainer();
        tabs.AddThemeConstantOverride("separation", 8);
        col.AddChild(tabs);
        var group = new ButtonGroup();
        foreach (var (key, keys) in new[] { ("settings.tab_general", false), ("settings.tab_keys", true) })
            tabs.AddChild(MapPicker.Toggle(T(key), group, _onKeys == keys, () => { _onKeys = keys; Callable.From(Build).CallDeferred(); }));
        _waiting = null;
        if (_onKeys) BuildKeys(col);
        else BuildGeneral(col);
        var foot = new HBoxContainer();
        col.AddChild(foot);
        foot.AddChild(_onKeys ? UiStyle.Button(T("keys.reset"), () => { Controls.Reset(); Commit(false); Callable.From(Build).CallDeferred(); }, 260) : new Control());
        foot.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        foot.AddChild(UiStyle.Button(T("menu.back"), () => { _s.Save(); Closed?.Invoke(); }, 200));
    }

    private bool _onKeys;
    private (Act Act, Button Button)? _waiting;
    private Label? _keyNote;
    private readonly System.Collections.Generic.Dictionary<Act, Button> _keyButtons = new();

    /// <summary>Dev: as if its button was clicked.</summary>
    public void Listen(Act a) => Wait(a, _keyButtons[a]);

    /// <summary>Dev (menu screenshots).</summary>
    public void ShowKeys()
    {
        _onKeys = true;
        Build();
    }

    private void BuildKeys(VBoxContainer col)
    {
        col.AddChild(UiStyle.Label(T("keys.how"), 16, UiStyle.Dim));
        var columns = new HBoxContainer();
        columns.AddThemeConstantOverride("separation", 36);
        col.AddChild(columns);
        var gun = Controls.Of(ActGroup.Gun).ToList();
        int half = (gun.Count + 1) / 2;
        foreach (var (title, acts) in new[] { ("keys.Common", Controls.Of(ActGroup.Common).ToList()), ("keys.Gun", gun.Take(half).ToList()), ("", gun.Skip(half).ToList()), ("keys.Siege", Controls.Of(ActGroup.Siege).ToList()) })
        {
            var part = new VBoxContainer();
            part.AddThemeConstantOverride("separation", 8);
            columns.AddChild(part);
            part.AddChild(UiStyle.Label(title == "" ? " " : T(title), 20, UiStyle.Accent));
            var grid = new GridContainer { Columns = 2 };
            grid.AddThemeConstantOverride("h_separation", 12);
            grid.AddThemeConstantOverride("v_separation", 6);
            part.AddChild(grid);
            foreach (var a in acts)
            {
                var name = UiStyle.Label(T($"act.{a}"), 16);
                name.CustomMinimumSize = new Vector2(176, 0);
                grid.AddChild(name);
                Button b = null!;
                b = _keyButtons[a] = UiStyle.Button(Controls.Name(a), () => Wait(a, b), 108);
                b.AddThemeFontSizeOverride("font_size", 16);
                if (!Controls.IsDefault(a)) b.AddThemeColorOverride("font_color", UiStyle.Accent);
                b.FocusMode = FocusModeEnum.None; // Space and Enter must not press it again
                grid.AddChild(b);
            }
        }
        _keyNote = UiStyle.Label(" ", 17, UiStyle.Accent);
        col.AddChild(_keyNote);
    }

    private void Wait(Act a, Button b)
    {
        if (_waiting is { } old) old.Button.Text = Controls.Name(old.Act);
        _waiting = (a, b);
        b.Text = T("keys.press");
        _keyNote!.Text = " ";
    }

    // Before anything else hears the press: it is an answer here, not a command
    public override void _Input(InputEvent e)
    {
        if (_waiting is not { } w || Controls.Bind(w.Act, e) is not { } done) return;
        GetViewport().SetInputAsHandled();
        _waiting = null;
        string note = done.Result switch
        {
            Controls.Result.Done when done.Other is { } o => T("keys.swapped", T($"act.{o}")),
            Controls.Result.Taken => T("keys.taken", T($"act.{done.Other}")),
            Controls.Result.NotAllowed => T("keys.not_allowed"),
            _ => " ",
        };
        if (done.Result == Controls.Result.Done) Commit(false);
        Callable.From(() => { Build(); if (_keyNote != null) _keyNote.Text = note; }).CallDeferred();
    }

    private void BuildGeneral(VBoxContainer col)
    {
        // The picture on the left, the sound on the right
        var halves = new HBoxContainer();
        halves.AddThemeConstantOverride("separation", 44);
        col.AddChild(halves);
        GridContainer Half()
        {
            var g = new GridContainer { Columns = 2 };
            g.AddThemeConstantOverride("h_separation", 24);
            g.AddThemeConstantOverride("v_separation", 12);
            halves.AddChild(g);
            return g;
        }
        var grid = Half();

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

        grid = Half();
        // Audio: applied live; the interface slider ticks so you hear the level
        string Pct(double v) => $"{v * 100:0}%";
        void Vol(string key, float value, Action<float> set, bool tick = false) =>
            AddRow(grid, key, Slider(0, 1, 0.05, value, v => { set((float)v); Audio.Sfx.ApplyVolumes(_s); if (tick) Audio.Sfx.Ui(Audio.SoundBank.UiClick); }, Pct));
        Vol("settings.vol_master", _s.MasterVolume, v => _s.MasterVolume = v, tick: true);
        Vol("settings.vol_sfx", _s.SfxVolume, v => _s.SfxVolume = v);
        Vol("settings.vol_ui", _s.UiVolume, v => _s.UiVolume = v, tick: true);
        Vol("settings.vol_ambient", _s.AmbientVolume, v => _s.AmbientVolume = v);
        Vol("settings.vol_voice", _s.VoiceVolume, v => _s.VoiceVolume = v);
        AddRow(grid, "settings.voice", MapPicker.Choice(_s.VoiceMode, m => T($"voice.{m}"), m => { _s.VoiceMode = m; Commit(false); }, 100));
        var mic = new OptionButton { ClipText = true };
        mic.AddItem(T("settings.mic_default"));
        foreach (var name in AudioServer.GetInputDeviceList().Where(n => n != "Default")) mic.AddItem(name);
        for (int i = 1; i < mic.ItemCount; i++) if (mic.GetItemText(i) == _s.Microphone) mic.Selected = i;
        mic.ItemSelected += i =>
        {
            _s.Microphone = i == 0 ? "" : mic.GetItemText((int)i);
            _s.ApplyMicrophone();
            Commit(false);
        };
        AddRow(grid, "settings.mic", mic);
        AddRow(grid, "settings.mic_gain", Slider(0.5, 4, 0.1, _s.MicGain, v => _s.MicGain = (float)v, v => $"×{v:0.0}"));
        var test = new HBoxContainer();
        test.AddThemeConstantOverride("separation", 12);
        var hear = new CheckBox { Text = T("settings.mic_hear"), ButtonPressed = Audio.VoiceChat.Instance is { Testing: true } };
        hear.Toggled += on => { if (Audio.VoiceChat.Instance is { } v) { if (on) v.Testing = true; else v.StopTest(); } };
        test.AddChild(hear);
        _level = UiStyle.Bar(UiStyle.Good, 10);
        (_level.CustomMinimumSize, _level.SizeFlagsVertical) = (new Vector2(110, 10), SizeFlags.ShrinkCenter);
        test.AddChild(_level);
        AddRow(grid, "settings.mic_test", test);

        col.AddChild(UiStyle.Label(T("settings.next_match"), 14, UiStyle.Dim));
        var logs = UiStyle.Button(T("settings.logs"), CrashLog.OpenFolder, 260);
        logs.TooltipText = T("settings.logs_hint");
        logs.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        col.AddChild(logs);
    }

    private ProgressBar _level = null!;

    public override void _Process(double delta)
    {
        if (_onKeys || Audio.VoiceChat.Instance is not { } v) return;
        _level.Value = v.Testing ? Mathf.Lerp((float)_level.Value, v.Level, 0.3f) : 0;
        _level.TooltipText = v.MicFailed ? T("voice.no_mic") : "";
    }

    public override void _ExitTree() => Audio.VoiceChat.Instance?.StopTest();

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
