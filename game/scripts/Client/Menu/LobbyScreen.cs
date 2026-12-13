using System.Linq;
using Artillery.Core;
using Godot;
using NightArtillery.Net;
using static NightArtillery.Client.Localization;

namespace NightArtillery.Client;

/// <summary>
/// Waiting room of a networked game: who is here and ready, how friends connect (host), start / ready / leave.
/// The match itself starts when the server says so (<see cref="ClientSession.MatchStarted"/>, handled by <see cref="App"/>).
/// </summary>
public partial class LobbyScreen : Node
{
    private App _app = null!;
    private string? _connectingTo;
    private Label _title = null!, _status = null!, _count = null!, _fill = null!, _map = null!;
    private VBoxContainer _players = null!;
    private VBoxContainer? _howTo;
    private Button? _ready, _start;
    private string _shownPlayers = "";
    private string _shownHowTo = "";
    private double _refresh;

    public static LobbyScreen Create(App app, string? connectingTo = null) =>
        new() { Name = "Lobby", _app = app, _connectingTo = connectingTo };

    private NetNode Net => _app.Net;

    public override void _Ready()
    {
        AddChild(MenuBackdrop.Create(_app.Settings));
        var layer = new CanvasLayer { Name = "UI" };
        AddChild(layer);
        var root = new Control();
        root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        layer.AddChild(root);

        var panel = new PanelContainer { Position = new Vector2(110, 120), CustomMinimumSize = new Vector2(760, 0) };
        panel.AddThemeStyleboxOverride("panel", UiStyle.Box(new Color(0.03f, 0.04f, 0.06f, 0.92f), 1, 6, 28));
        root.AddChild(panel);
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 12);
        panel.AddChild(col);

        _title = UiStyle.Label(T("lobby.title"), 40, UiStyle.Accent);
        col.AddChild(_title);
        _status = UiStyle.Label("", 18, UiStyle.Dim);
        _status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        col.AddChild(_status);
        col.AddChild(new HSeparator());
        _count = UiStyle.Label("", 20);
        col.AddChild(_count);
        _players = new VBoxContainer();
        _players.AddThemeConstantOverride("separation", 6);
        col.AddChild(_players);
        _fill = UiStyle.Label("", 16, UiStyle.Dim);
        col.AddChild(_fill);
        _map = UiStyle.Label("", 20, UiStyle.Text);
        col.AddChild(_map);
        if (Net.IsHost && Net.Server is { } server)
        {
            // The host can still change the map here; everyone in the lobby sees it at once.
            var picker = new MapPicker(server.Style);
            picker.Changed += style =>
            {
                Net.Server?.SetStyle(style);
                _app.Settings.Style = style;
                _app.Settings.Save();
            };
            var grid = new GridContainer { Columns = 2 };
            grid.AddThemeConstantOverride("h_separation", 24);
            grid.AddThemeConstantOverride("v_separation", 8);
            SettingsPanel.AddRow(grid, "menu.landscape", picker.BiomeRow);
            SettingsPanel.AddRow(grid, "menu.daytime", picker.TimeRow);
            SettingsPanel.AddRow(grid, "menu.difficulty", MapPicker.Choice(server.BotSkill, MapPicker.SkillName, v =>
            {
                Net.Server?.SetBotSkill(v);
                _app.Settings.BotSkill = v;
                _app.Settings.Save();
            }, 104));
            col.AddChild(grid);
        }

        if (Net.IsHost)
        {
            col.AddChild(new HSeparator());
            col.AddChild(UiStyle.Label(T("lobby.addresses"), 22, UiStyle.Accent));
            _howTo = new VBoxContainer();
            _howTo.AddThemeConstantOverride("separation", 6);
            col.AddChild(_howTo);
        }

        col.AddChild(new Control { CustomMinimumSize = new Vector2(0, 10) });
        var buttons = new HBoxContainer();
        buttons.AddThemeConstantOverride("separation", 20);
        col.AddChild(buttons);
        if (Net.IsHost)
        {
            _start = UiStyle.Button(T("lobby.start"), () => Net.Server?.StartMatch(), 280);
            _start.AddThemeFontSizeOverride("font_size", 26);
            buttons.AddChild(_start);
        }
        else
        {
            _ready = new CheckButton { Text = T("lobby.ready") };
            _ready.AddThemeFontSizeOverride("font_size", 24);
            _ready.Toggled += on => Net.Client?.SetReady(on);
            buttons.AddChild(_ready);
        }
        buttons.AddChild(UiStyle.Button(T("lobby.leave"), () => _app.ShowMenu(), 200));
        (_start ?? (Control?)_ready)?.CallDeferred(Control.MethodName.GrabFocus);
        Refresh();
    }

    public override void _Process(double delta)
    {
        _refresh -= delta;
        if (_refresh > 0) return;
        _refresh = 0.25;
        Refresh();
    }

    private void Refresh()
    {
        var lobby = Net.Client?.Lobby;
        if (lobby == null)
        {
            _status.Text = _connectingTo != null ? T("lobby.connecting", _connectingTo) : "";
            if (_ready != null) _ready.Disabled = true;
            return;
        }
        if (_ready != null) _ready.Disabled = false;
        _title.Text = $"{T("lobby.title")}  ·  {lobby.ServerName}";
        _status.Text = Net.IsHost ? "" : T("lobby.waiting");
        _count.Text = T("lobby.players", lobby.Players.Length, Balance.MaxPlayers);
        _fill.Text = T("lobby.fill", lobby.FillTo);
        _map.Text = T("lobby.map", MapPicker.Describe(lobby.Style)) + "  ·  " + T("lobby.bot_skill", MapPicker.SkillName(lobby.BotSkill));

        string key = string.Join("|", lobby.Players.Select(p => $"{p.Name}{p.Ready}{p.IsHost}")) + lobby.You;
        if (key != _shownPlayers)
        {
            _shownPlayers = key;
            foreach (var c in _players.GetChildren()) c.QueueFree();
            for (int i = 0; i < lobby.Players.Length; i++)
            {
                var p = lobby.Players[i];
                var row = new HBoxContainer();
                row.AddThemeConstantOverride("separation", 16);
                var name = UiStyle.Label(p.Name, 22, i == lobby.You ? UiStyle.Accent : UiStyle.Text);
                name.CustomMinimumSize = new Vector2(260, 0);
                row.AddChild(name);
                string tag = p.IsHost ? T("lobby.host") : T(p.Ready ? "lobby.is_ready" : "lobby.not_ready");
                if (i == lobby.You) tag += $" · {T("lobby.you")}";
                row.AddChild(UiStyle.Label(tag, 18, p.IsHost || p.Ready ? UiStyle.Good : UiStyle.Dim));
                _players.AddChild(row);
            }
        }
        if (_howTo != null) RefreshHowTo();
    }

    private void RefreshHowTo()
    {
        var upnp = Net.Upnp;
        int port = Net.Port;
        var lines = new System.Collections.Generic.List<(string text, string? copy, bool warn)>();
        lines.Add(upnp.State switch
        {
            PortMapper.Status.Open when upnp.ExternalAddress != null =>
                (T("lobby.upnp_ok", $"{upnp.ExternalAddress}:{port}"), $"{upnp.ExternalAddress}:{port}", false),
            PortMapper.Status.Working => (T("lobby.upnp_wait"), null, false),
            _ => (T("lobby.upnp_fail", port), null, true),
        });
        foreach (var ip in NetNode.LocalAddresses()) lines.Add((T("lobby.lan_ip", $"{ip}:{port}"), $"{ip}:{port}", false));

        string key = string.Join("|", lines.Select(l => l.text));
        if (key == _shownHowTo) return;
        _shownHowTo = key;
        foreach (var c in _howTo!.GetChildren()) c.QueueFree();
        foreach (var (text, copy, warn) in lines)
        {
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 14);
            var label = UiStyle.Label(text, 18, warn ? UiStyle.Danger : UiStyle.Text);
            label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            label.CustomMinimumSize = new Vector2(560, 0);
            row.AddChild(label);
            if (copy != null)
            {
                Button? b = null;
                b = UiStyle.Button(T("lobby.copy"), () =>
                {
                    DisplayServer.ClipboardSet(copy);
                    b!.Text = T("lobby.copied");
                }, 140);
                row.AddChild(b);
            }
            _howTo.AddChild(row);
        }
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape })
        {
            GetViewport().SetInputAsHandled();
            _app.ShowMenu();
        }
    }
}
