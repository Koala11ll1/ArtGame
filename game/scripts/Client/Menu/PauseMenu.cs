using System;
using Godot;
using static NightArtillery.Client.Localization;

namespace NightArtillery.Client;

/// <summary>Esc menu during a match. Pauses the whole tree (the match is local, against bots); this node keeps running.</summary>
public partial class PauseMenu : Control
{
    private App _app = null!;
    private VBoxContainer _buttons = null!;
    private SettingsPanel? _settings;
    /// <summary>Raised after a settings change, so the match can pick up e.g. mouse sensitivity.</summary>
    public event Action<bool>? SettingsChanged;

    public static PauseMenu Create(App app)
    {
        var m = new PauseMenu { _app = app, Name = "PauseMenu", Visible = false, ProcessMode = ProcessModeEnum.Always };
        m.SetAnchorsPreset(LayoutPreset.FullRect);
        return m;
    }

    public override void _Ready() => Build();

    private void Build()
    {
        foreach (var c in GetChildren()) { RemoveChild(c); c.QueueFree(); }
        _settings = null;
        AddChild(UiStyle.Veil(0.62f));

        var center = new CenterContainer();
        center.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(center);
        _buttons = new VBoxContainer();
        _buttons.AddThemeConstantOverride("separation", 14);
        center.AddChild(_buttons);
        var title = UiStyle.Label(T("pause.title"), 52, UiStyle.Accent);
        title.HorizontalAlignment = HorizontalAlignment.Center;
        _buttons.AddChild(title);
        _buttons.AddChild(new Control { CustomMinimumSize = new Vector2(0, 20) });
        Add("pause.resume", Close);
        Add("menu.settings", OpenSettings);
        Add("pause.to_menu", _app.ShowMenu);
        Add("pause.quit", _app.Quit);
    }

    private void Add(string key, Action action)
    {
        var b = UiStyle.Button(T(key), action, 360);
        b.AddThemeFontSizeOverride("font_size", 24);
        _buttons.AddChild(b);
    }

    public void Open()
    {
        Visible = true;
        GetTree().Paused = true;
        (_buttons.GetChild(2) as Control)?.GrabFocus();
    }

    public void Close()
    {
        if (_settings != null) { CloseSettings(); return; }
        Visible = false;
        GetTree().Paused = false;
    }

    private void OpenSettings()
    {
        _buttons.Visible = false;
        _settings = SettingsPanel.Create(_app.Settings);
        _settings.Closed += CloseSettings;
        _settings.Changed += lang =>
        {
            SettingsChanged?.Invoke(lang);
        };
        var center = new CenterContainer();
        center.SetAnchorsPreset(LayoutPreset.FullRect);
        center.AddChild(_settings);
        AddChild(center);
    }

    private void CloseSettings()
    {
        if (_settings == null) return;
        _settings.GetParent().QueueFree();
        _settings = null;
        _buttons.Visible = true;
    }

    /// <summary>Rebuild texts after the language changed (keeps the settings form open).</summary>
    public void Relabel()
    {
        bool inSettings = _settings != null;
        Build();
        if (inSettings) OpenSettings();
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (!Visible) return;
        if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape })
        {
            Close();
            GetViewport().SetInputAsHandled();
        }
    }
}
