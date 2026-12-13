using System.Linq;
using Artillery.Core;
using Godot;
using NightArtillery.Net;
using static NightArtillery.Client.Localization;

namespace NightArtillery.Client;

/// <summary>
/// Waiting room of a networked game: who is here, in which team and ready; own name, team and look; chat.
/// The leader picks the map and starts. The match itself starts when the server says so
/// (<see cref="ClientSession.MatchStarted"/>, handled by <see cref="App"/>).
/// </summary>
public partial class LobbyScreen : Node
{
    private App _app = null!;
    private string? _connectingTo;
    private MenuBackdrop _backdrop = null!;
    private Control _root = null!;
    private Label _title = null!, _status = null!, _count = null!, _fill = null!, _map = null!;
    private VBoxContainer _players = null!, _setup = null!;
    private VBoxContainer? _howTo;
    private CheckButton _ready = null!;
    private Button _start = null!;
    private ProfilePanel? _profile;
    private string _shownPlayers = "";
    private string _shownHowTo = "";
    private bool _leading;
    private double _refresh;

    public static LobbyScreen Create(App app, string? connectingTo = null) =>
        new() { Name = "Lobby", _app = app, _connectingTo = connectingTo };

    private NetNode Net => _app.Net;
    public ProfilePanel? Profile => _profile;

    public override void _Ready()
    {
        _backdrop = MenuBackdrop.Create(_app.Settings);
        AddChild(_backdrop);
        _backdrop.ShowOff();
        var layer = new CanvasLayer { Name = "UI" };
        AddChild(layer);
        _root = new Control();
        _root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        layer.AddChild(_root);

        var panel = new PanelContainer { Position = new Vector2(40, 40), CustomMinimumSize = new Vector2(680, 0) };
        panel.AddThemeStyleboxOverride("panel", UiStyle.Box(new Color(0.03f, 0.04f, 0.06f, 0.92f), 1, 6, 24));
        _root.AddChild(panel);
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 10);
        panel.AddChild(col);

        _title = UiStyle.Label(T("lobby.title"), 34, UiStyle.Accent);
        col.AddChild(_title);
        _count = UiStyle.Label("", 20);
        col.AddChild(_count);
        _players = new VBoxContainer();
        _players.AddThemeConstantOverride("separation", 4);
        col.AddChild(_players);
        _fill = UiStyle.Label("", 16, UiStyle.Dim);
        col.AddChild(_fill);
        col.AddChild(new HSeparator());
        _map = UiStyle.Label("", 18, UiStyle.Text);
        col.AddChild(_map);
        _setup = new VBoxContainer { Visible = false };
        col.AddChild(_setup);

        if (Net.IsHost)
        {
            col.AddChild(new HSeparator());
            col.AddChild(UiStyle.Label(T("lobby.addresses"), 20, UiStyle.Accent));
            _howTo = new VBoxContainer();
            _howTo.AddThemeConstantOverride("separation", 6);
            col.AddChild(_howTo);
        }

        col.AddChild(new HSeparator());
        _status = UiStyle.Label("", 18, UiStyle.Dim);
        _status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        col.AddChild(_status);
        var buttons = new HBoxContainer();
        buttons.AddThemeConstantOverride("separation", 20);
        col.AddChild(buttons);
        _start = UiStyle.Button(T("lobby.start"), () => Net.Client?.Send(new StartRequest()), 280);
        _start.AddThemeFontSizeOverride("font_size", 26);
        _start.Visible = false;
        buttons.AddChild(_start);
        _ready = new CheckButton { Text = T("lobby.ready"), Disabled = true };
        _ready.AddThemeFontSizeOverride("font_size", 24);
        _ready.Toggled += on => Net.Client?.SetReady(on);
        buttons.AddChild(_ready);
        buttons.AddChild(UiStyle.Button(T("lobby.leave"), () => _app.ShowMenu(), 200));
        Refresh();
    }

    /// <summary>Right column, once the server has let us in: own profile above, chat below.</summary>
    private void BuildProfile(LobbyPlayer me)
    {
        var right = new VBoxContainer { CustomMinimumSize = new Vector2(600, 0) };
        right.AddThemeConstantOverride("separation", 16);
        right.SetAnchorsPreset(Control.LayoutPreset.RightWide);
        right.GrowHorizontal = Control.GrowDirection.Begin;
        right.OffsetTop = 40;
        right.OffsetBottom = -40;
        right.OffsetLeft = -640;
        right.OffsetRight = -40;
        _root.AddChild(right);

        PanelContainer Panel(Control content)
        {
            var p = UiStyle.PanelOf(content);
            p.AddThemeStyleboxOverride("panel", UiStyle.Box(new Color(0.03f, 0.04f, 0.06f, 0.92f), 1, 6, 22));
            right.AddChild(p);
            return p;
        }

        _profile = ProfilePanel.Create(me.Name, me.Team, me.Look);
        Panel(_profile);
        var shown = (_profile.Team, _profile.Look);
        _backdrop.Show(ProfilePanel.ColorFor(me.Team), me.Look);
        _profile.Changed += () =>
        {
            var p = _profile;
            Net.Client?.Send(new SetProfile(p.PlayerName, p.Team, p.Look));
            if (shown != (p.Team, p.Look)) _backdrop.Show(ProfilePanel.ColorFor(p.Team), p.Look);
            shown = (p.Team, p.Look);
            _app.Settings.Name = p.PlayerName;
            _app.Settings.Look = p.Look;
            _app.Settings.Save();
        };

        var chat = new VBoxContainer();
        chat.AddChild(UiStyle.Label(T("chat.title"), 22, UiStyle.Accent));
        var box = ChatBox.Create(Net.Client!, inMatch: false);
        box.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        chat.AddChild(box);
        Panel(chat).SizeFlagsVertical = Control.SizeFlags.ExpandFill;
    }

    /// <summary>The leader picks the map and the bots here; everyone in the lobby sees it at once.</summary>
    private void BuildSetup(LobbyInfo lobby)
    {
        foreach (var c in _setup.GetChildren()) c.QueueFree();
        var picker = new MapPicker(lobby.Style);
        var skill = lobby.BotSkill;
        void Send()
        {
            Net.Client?.Send(new SetUpMatch(picker.Style, skill));
            _app.Settings.Style = picker.Style;
            _app.Settings.BotSkill = skill;
            _app.Settings.Save();
        }
        picker.Changed += _ => Send();
        var grid = new GridContainer { Columns = 2 };
        grid.AddThemeConstantOverride("h_separation", 20);
        grid.AddThemeConstantOverride("v_separation", 6);
        SettingsPanel.AddRow(grid, "menu.landscape", picker.BiomeRow);
        SettingsPanel.AddRow(grid, "menu.daytime", picker.TimeRow);
        SettingsPanel.AddRow(grid, "menu.difficulty", MapPicker.Choice(skill, MapPicker.SkillName, v => { skill = v; Send(); }, 84));
        _setup.AddChild(grid);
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
        if (lobby == null || lobby.You < 0)
        {
            _status.Text = _connectingTo != null ? T("lobby.connecting", _connectingTo) : "";
            return;
        }
        var me = lobby.Players[lobby.You];
        if (_profile == null) BuildProfile(me);
        if (_leading != me.IsLeader)
        {
            _leading = me.IsLeader;
            if (_leading) BuildSetup(lobby);
        }
        _setup.Visible = _leading;
        _start.Visible = _leading;
        _ready.Visible = !_leading;
        _ready.Disabled = false;
        _ready.SetPressedNoSignal(me.Ready);

        var problem = lobby.Problem();
        _start.Disabled = problem != StartProblem.None;
        _status.Text = !_leading ? T(me.Ready ? "lobby.waiting_ready" : "lobby.waiting") : problem switch
        {
            StartProblem.NotReady => T("lobby.not_all_ready", string.Join(", ", lobby.Players.Where(p => !p.Ready && !p.IsLeader).Select(p => p.Name))),
            StartProblem.NoOpponents => T("lobby.no_opponents"),
            _ => T("lobby.can_start"),
        };
        _title.Text = $"{T("lobby.title")}  ·  {lobby.ServerName}";
        _count.Text = T("lobby.players", lobby.Players.Length, Balance.MaxPlayers);
        _fill.Text = T("lobby.fill", lobby.FillTo);
        _fill.Visible = lobby.FillTo > lobby.Players.Length;
        _map.Text = T("lobby.map", MapPicker.Describe(lobby.Style)) + "  ·  " + T("lobby.bot_skill", MapPicker.SkillName(lobby.BotSkill));

        string key = string.Join("|", lobby.Players.Select(p => $"{p.Name}{p.Ready}{p.IsLeader}{p.Team}")) + lobby.You;
        if (key != _shownPlayers)
        {
            _shownPlayers = key;
            foreach (var c in _players.GetChildren()) c.QueueFree();
            for (int i = 0; i < lobby.Players.Length; i++) _players.AddChild(PlayerRow(lobby.Players[i], i == lobby.You));
        }
        if (_howTo != null) RefreshHowTo();
    }

    /// <summary>Ready lamp, team color, name, team, status.</summary>
    private static Control PlayerRow(LobbyPlayer p, bool you)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 12);
        bool ok = p.Ready || p.IsLeader;
        row.AddChild(UiStyle.Label("●", 22, p.IsLeader ? UiStyle.Accent : ok ? UiStyle.Good : UiStyle.Danger));
        var name = UiStyle.Label(p.Name, 21, you ? UiStyle.Accent : UiStyle.Text);
        name.CustomMinimumSize = new Vector2(230, 0);
        row.AddChild(name);
        var team = UiStyle.Label(T($"team.{p.Team}"), 18, p.Team == Team.None ? UiStyle.Dim : Battlefield.ColorOf(p.Team).Lightened(0.3f));
        team.CustomMinimumSize = new Vector2(130, 0);
        row.AddChild(team);
        string tag = p.IsLeader ? T("lobby.leader") : T(p.Ready ? "lobby.is_ready" : "lobby.not_ready");
        if (you) tag += $" · {T("lobby.you")}";
        row.AddChild(UiStyle.Label(tag, 18, p.IsLeader ? UiStyle.Accent : ok ? UiStyle.Good : UiStyle.Danger));
        return row;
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
            label.CustomMinimumSize = new Vector2(470, 0);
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
