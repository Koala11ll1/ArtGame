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
        foreach (var tab in Enum.GetValues<Tab>())
            tabs.AddChild(MapPicker.Toggle(T($"settings.tab_{tab}"), group, _tab == tab, () => { _tab = tab; Callable.From(Build).CallDeferred(); }));
        _waiting = null;
        if (_tab == Tab.Keys) BuildKeys(col);
        else if (_tab == Tab.Graphics) BuildGraphics(col);
        else BuildGeneral(col);
        var foot = new HBoxContainer();
        col.AddChild(foot);
        foot.AddChild(_tab == Tab.Keys ? UiStyle.Button(T("keys.reset"), () => { Controls.Reset(); Commit(false); Callable.From(Build).CallDeferred(); }, 260) : new Control());
        foot.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        foot.AddChild(UiStyle.Button(T("menu.back"), () => { _s.Save(); Closed?.Invoke(); }, 200));
    }

    public enum Tab { General, Graphics, Keys }
    private Tab _tab;
    private (Act Act, Button Button)? _waiting;
    private Label? _keyNote;
    private readonly System.Collections.Generic.Dictionary<Act, Button> _keyButtons = new();

    /// <summary>Dev: as if its button was clicked.</summary>
    public void Listen(Act a) => Wait(a, _keyButtons[a]);

    /// <summary>Dev (menu screenshots).</summary>
    public void Show(Tab tab)
    {
        _tab = tab;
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

    /// <summary>The window and the pace on the left, the parts of the picture on the right. All of it shows at once, but the forest's density.</summary>
    private void BuildGraphics(VBoxContainer col)
    {
        var halves = new HBoxContainer();
        halves.AddThemeConstantOverride("separation", 44);
        col.AddChild(halves);
        GridContainer grid = null!;
        void Half()
        {
            grid = new GridContainer { Columns = 2 };
            grid.AddThemeConstantOverride("h_separation", 24);
            grid.AddThemeConstantOverride("v_separation", 9);
            halves.AddChild(grid);
        }
        void Row(string key, Control control, bool hint = true)
        {
            AddRow(grid, key, control);
            if (!hint) return;
            var name = grid.GetChild<Label>(control.GetIndex() - 1);
            name.MouseFilter = MouseFilterEnum.Stop; // or it shows no tooltip
            name.TooltipText = control.TooltipText = T(key + "_hint");
        }
        OptionButton List(string[] names, int selected, Action<int> set)
        {
            var list = new OptionButton { CustomMinimumSize = new Vector2(240, 0) };
            foreach (var n in names) list.AddItem(n);
            list.Selected = selected;
            list.ItemSelected += i => { set((int)i); Commit(false); };
            return list;
        }
        OptionButton Values<TKind>(string prefix, TKind value, Action<TKind> set) where TKind : struct, Enum
        {
            var all = Enum.GetValues<TKind>();
            return List(all.Select(v => T($"{prefix}.{v}")).ToArray(), Array.IndexOf(all, value), i => set(all[i]));
        }
        CheckBox Yes(bool value, Action<bool> set)
        {
            var box = new CheckBox { ButtonPressed = value };
            box.Toggled += on => { set(on); Commit(false); };
            return box;
        }

        OptionButton preset = null!;
        void Change(GraphicsOptions o)
        {
            _s.Graphics = o;
            Graphics.Apply(GetTree().Root, o);
            preset.Selected = o.Matches is { } q ? (int)q : 3;
        }

        Half();
        preset = List(Enum.GetValues<GraphicsQuality>().Select(q => T($"quality.{q}")).Append(T("quality.Custom")).ToArray(), _s.Graphics.Matches is { } now ? (int)now : 3, i =>
        {
            if (i > 2) return;
            Change(GraphicsOptions.Preset((GraphicsQuality)i) with { Brightness = _s.Graphics.Brightness });
            Callable.From(Build).CallDeferred();
        });
        preset.SetItemDisabled(3, true); // comes by itself
        Row("settings.quality", preset, hint: false);
        OptionButton size = null!;
        Row("settings.fullscreen", Yes(_s.Fullscreen, on => { _s.Fullscreen = size.Disabled = on; _s.ApplyWindow(); }), hint: false);
        size = List(Settings.Resolutions.Select(r => $"{r.X} × {r.Y}").ToArray(), Math.Max(0, Array.IndexOf(Settings.Resolutions, _s.Resolution)), i => { _s.Resolution = Settings.Resolutions[i]; _s.ApplyWindow(); });
        size.Disabled = _s.Fullscreen;
        Row("settings.resolution", size, hint: false);
        Row("settings.scale", Slider(0.5, 1.5, 0.05, _s.Graphics.Scale, v => Change(_s.Graphics with { Scale = Part(v) }), v => $"{v * 100:0}%"));
        Row("settings.brightness", Slider(0.6, 1.6, 0.05, _s.Graphics.Brightness, v => Change(_s.Graphics with { Brightness = Part(v) }), v => $"{v * 100:0}%"), hint: false);
        Row("settings.vsync", Values("vsync", _s.VSync, v => { _s.VSync = v; Graphics.ApplyPace(v, _s.FpsLimit); }));
        Row("settings.fps_limit", List(Settings.FpsLimits.Select(n => n == 0 ? T("settings.unlimited") : n.ToString()).ToArray(), Array.IndexOf(Settings.FpsLimits, _s.FpsLimit), i => { _s.FpsLimit = Settings.FpsLimits[i]; Graphics.ApplyPace(_s.VSync, _s.FpsLimit); }));
        Row("settings.fps", Yes(_s.ShowFps, on => _s.ShowFps = on), hint: false);

        Half();
        var g = _s.Graphics;
        Row("settings.smoothing", Values("smoothing", g.Smoothing, v => Change(_s.Graphics with { Smoothing = v })));
        Row("settings.shadows", Values("shadows", g.Shadows, v => Change(_s.Graphics with { Shadows = v })));
        Row("settings.effects", Values("effects", g.Effects, v => Change(_s.Graphics with { Effects = v })));
        Row("settings.trees", Slider(0, 2, 0.1, g.Trees, v => Change(_s.Graphics with { Trees = Part(v) }), v => $"{v * 100:0}%"));
        Row("settings.tree_sight", Slider(0.4, 1.5, 0.1, g.TreeSight, v => Change(_s.Graphics with { TreeSight = Part(v) }), v => $"{v * 100:0}%"));
        Row("settings.fog", Yes(g.Fog, on => Change(_s.Graphics with { Fog = on })));
        Row("settings.ssao", Yes(g.Ssao, on => Change(_s.Graphics with { Ssao = on })));
        Row("settings.ssil", Yes(g.Ssil, on => Change(_s.Graphics with { Ssil = on })));
        Row("settings.ssr", Yes(g.Ssr, on => Change(_s.Graphics with { Ssr = on })));
        Row("settings.glow", Yes(g.Glow, on => Change(_s.Graphics with { Glow = on })));
        col.AddChild(UiStyle.Label(T("settings.graphics_note"), 15, UiStyle.Dim));
    }

    /// <summary>The same number the settings file gives back, so that a preset is still known as one.</summary>
    private static float Part(double v) => Mathf.Round((float)v * 100) / 100;

    private void BuildGeneral(VBoxContainer col)
    {
        // The game on the left, the sound on the right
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

        var logs = UiStyle.Button(T("settings.logs"), CrashLog.OpenFolder, 260);
        logs.TooltipText = T("settings.logs_hint");
        logs.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        col.AddChild(logs);
    }

    private ProgressBar _level = null!;

    public override void _Process(double delta)
    {
        if (_tab != Tab.General || Audio.VoiceChat.Instance is not { } v) return;
        _level.Value = v.Testing ? Mathf.Lerp((float)_level.Value, v.Level, 0.3f) : 0;
        _level.TooltipText = v.MicFailed ? T("voice.no_mic") : "";
    }

    public override void _ExitTree() => Audio.VoiceChat.Instance?.StopTest();

    private void Commit(bool languageChanged)
    {
        _s.Save();
        Changed?.Invoke(languageChanged);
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
