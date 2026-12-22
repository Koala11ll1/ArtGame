using System;
using System.Linq;
using Godot;
using static NightArtillery.Client.Localization;

namespace NightArtillery.Client;

/// <summary>
/// Esc menu during a match. Offline it pauses the whole tree (this node keeps running);
/// online the battle goes on, so nothing is paused.
/// </summary>
public partial class PauseMenu : Control
{
    private App _app = null!;
    private bool _online;
    private Action? _toLobby;
    private VBoxContainer _buttons = null!;
    private SettingsPanel? _settings;
    /// <summary>Raised after a settings change, so the match can pick up e.g. mouse sensitivity.</summary>
    public event Action<bool>? SettingsChanged;

    public static PauseMenu Create(App app, bool online = false, Action? toLobby = null)
    {
        var m = new PauseMenu { _app = app, _online = online, _toLobby = toLobby, Name = "PauseMenu", Visible = false, ProcessMode = ProcessModeEnum.Always };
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
        var title = UiStyle.Label(T(_online ? "menu.multiplayer" : "pause.title").ToUpperInvariant(), 52, UiStyle.Accent);
        title.HorizontalAlignment = HorizontalAlignment.Center;
        _buttons.AddChild(title);
        if (_online)
        {
            var note = UiStyle.Label(T("pause.online"), 18, UiStyle.Dim);
            note.HorizontalAlignment = HorizontalAlignment.Center;
            _buttons.AddChild(note);
        }
        _buttons.AddChild(new Control { CustomMinimumSize = new Vector2(0, 20) });
        Add("pause.resume", Close);
        Add("menu.settings", OpenSettings);
        if (_toLobby != null) Add("pause.to_lobby", _toLobby);
        Add(_online ? "pause.leave" : "pause.to_menu", () => _app.ShowMenu());
        Add("pause.quit", _app.Quit);
        if (_online) AddVoices();
        if (_online && _app.Net.Client?.People is { Count: > 0 } people)
        {
            _buttons.AddChild(UiStyle.Label(T("kick.people"), 18, UiStyle.Dim));
            foreach (var name in people)
            {
                var row = new HBoxContainer();
                var who = UiStyle.Label(name, 20, UiStyle.Text);
                who.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                row.AddChild(who);
                var kick = UiStyle.Button(T("kick.do"), () => _app.AskKick(this, name, Close), 110);
                kick.AddThemeFontSizeOverride("font_size", 15);
                row.AddChild(kick);
                _buttons.AddChild(row);
            }
        }
    }

    /// <summary>The others in the own group of a siege: whom to listen to.</summary>
    private void AddVoices()
    {
        if (Audio.VoiceChat.Instance is not { } voice || !voice.Mates.Any()) return;
        _buttons.AddChild(UiStyle.Label(T("voice.listen"), 18, UiStyle.Dim));
        foreach (var name in voice.Mates.Select(f => f.Name).ToList())
        {
            var hear = new CheckButton { Text = name, ButtonPressed = !voice.IsMuted(name) };
            hear.AddThemeFontSizeOverride("font_size", 20);
            hear.Toggled += on => voice.Mute(name, !on);
            _buttons.AddChild(hear);
        }
    }

    private void Add(string key, Action action)
    {
        var b = UiStyle.Button(T(key), action, 360);
        b.AddThemeFontSizeOverride("font_size", 24);
        _buttons.AddChild(b);
    }

    public void Open()
    {
        if (_online) Build(); // who is here changes
        Visible = true;
        if (!_online) GetTree().Paused = true;
        (_buttons.GetChildren().OfType<Button>().FirstOrDefault())?.GrabFocus();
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
