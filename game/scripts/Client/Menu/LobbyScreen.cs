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
    private Control _root = null!, _page = null!, _chatHome = null!;
    private Label _title = null!, _status = null!, _count = null!, _fill = null!, _map = null!, _about = null!;
    private VBoxContainer _players = null!, _setup = null!;
    private VBoxContainer? _howTo;
    private CheckButton _ready = null!;
    private Button _start = null!, _customize = null!;
    private ProfilePanel? _profile;
    private string _shownPlayers = "";
    private string _shownHowTo = "";
    private bool _leading;
    private HBoxContainer? _sides;
    private readonly System.Collections.Generic.Dictionary<SiegeSide, Label> _botCounts = new();
    private double _refresh;

    public static LobbyScreen Create(App app, string? connectingTo = null) =>
        new() { Name = "Lobby", _app = app, _connectingTo = connectingTo };

    private NetNode Net => _app.Net;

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

        var panel = new PanelContainer();
        panel.AddThemeStyleboxOverride("panel", UiStyle.Box(new Color(0.03f, 0.04f, 0.06f, 0.88f), 1, 6, 32));
        Fill(panel, 0);
        _root.AddChild(panel);
        _page = panel;
        var page = Column(panel, 16);

        // Header: whose lobby, how many are here, own unit
        var header = new HBoxContainer();
        header.AddThemeConstantOverride("separation", 28);
        page.AddChild(header);
        _title = UiStyle.Label(T("lobby.title"), 40, UiStyle.Accent);
        header.AddChild(_title);
        _count = UiStyle.Label("", 22, UiStyle.Dim);
        _count.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _count.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        header.AddChild(_count);
        _customize = UiStyle.Button(T("lobby.customize"), () => ShowProfile(true), 300);
        _customize.AddThemeFontSizeOverride("font_size", 24);
        _customize.Disabled = true;
        header.AddChild(_customize);
        page.AddChild(new HSeparator());

        // Players and chat on the left, the match and how to connect on the right
        var body = new HBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        body.AddThemeConstantOverride("separation", 36);
        page.AddChild(body);
        var left = Column(body, 10);
        left.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _players = new VBoxContainer();
        _players.AddThemeConstantOverride("separation", 4);
        left.AddChild(_players);
        _fill = UiStyle.Label("", 18, UiStyle.Dim);
        left.AddChild(_fill);
        if (!Net.Local)
        {
            left.AddChild(new HSeparator());
            left.AddChild(UiStyle.Label(T("chat.title"), 22, UiStyle.Accent));
        }
        _chatHome = left;

        body.AddChild(new VSeparator());
        var right = Column(body, 14);
        right.CustomMinimumSize = new Vector2(800, 0);
        _map = UiStyle.Label("", 20, UiStyle.Text);
        _map.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        right.AddChild(_map);
        _setup = new VBoxContainer { Visible = false };
        right.AddChild(_setup);
        _about = UiStyle.Label("", 17, UiStyle.Dim);
        _about.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        right.AddChild(_about);
        if (Net.IsHost && !Net.Local)
        {
            right.AddChild(new HSeparator());
            right.AddChild(UiStyle.Label(T("lobby.addresses"), 22, UiStyle.Accent));
            _howTo = new VBoxContainer();
            _howTo.AddThemeConstantOverride("separation", 6);
            right.AddChild(_howTo);
        }

        // Footer: what we are waiting for, and the buttons
        page.AddChild(new HSeparator());
        var footer = new HBoxContainer();
        footer.AddThemeConstantOverride("separation", 20);
        page.AddChild(footer);
        _status = UiStyle.Label("", 20, UiStyle.Dim);
        _status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _status.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _status.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        footer.AddChild(_status);
        footer.AddChild(UiStyle.Button(T("lobby.leave"), () => _app.ShowMenu(), 200));
        _ready = new CheckButton { Text = T("lobby.ready"), Disabled = true };
        _ready.AddThemeFontSizeOverride("font_size", 28);
        _ready.Toggled += on => Net.Client?.SetReady(on);
        footer.AddChild(_ready);
        _start = UiStyle.Button(T("lobby.start"), Start, 320);
        _start.AddThemeFontSizeOverride("font_size", 28);
        _start.Visible = false;
        footer.AddChild(_start);
        Refresh();
    }

    private void Start()
    {
        if (!Net.Local) Net.Client?.Send(new StartRequest());
        else if (Net.Client?.Lobby is { You: >= 0 } l && l.Problem() == StartProblem.None)
            _app.StartSiege(new SiegePlan(l.Players[l.You].Side, l.Players[l.You].Group, l.Map, l.Style, l.BotSkill, l.Bots));
    }

    private static void Fill(Control c, float margin)
    {
        c.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        c.OffsetLeft = c.OffsetTop = margin;
        c.OffsetRight = c.OffsetBottom = -margin;
    }

    private static VBoxContainer Column(Control parent, int separation)
    {
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", separation);
        parent.AddChild(col);
        return col;
    }

    /// <summary>Once the server has let us in: the chat, and the customization screen behind its button.</summary>
    private void BuildProfile(LobbyPlayer me)
    {
        if (!Net.Local)
        {
            var box = ChatBox.Create(Net.Client!, inMatch: false);
            box.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
            _chatHome.AddChild(box);
        }

        _profile = ProfilePanel.Create(me.Name, me.Team, me.Look);
        _profile.Visible = false;
        Fill(_profile, 0);
        _root.AddChild(_profile);
        _profile.PageChanged += page => _backdrop.ProfilePage = page;
        _profile.Closed += () => ShowProfile(false);
        _customize.Disabled = false;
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
    }

    /// <summary>Switches between the lobby and the customization screen; both take the whole window.</summary>
    public void ShowProfile(bool on)
    {
        if (_profile == null) return;
        _backdrop.ProfilePage = on ? _profile.Page : -1;
        _profile.Visible = on;
        _page.Visible = !on;
    }

    /// <summary>The leader picks the map and the bots here; everyone in the lobby sees it at once.</summary>
    private void BuildSetup(LobbyInfo lobby, LobbyPlayer me)
    {
        foreach (var c in _setup.GetChildren()) c.QueueFree();
        var picker = new MapPicker(lobby.Style);
        var skill = lobby.BotSkill;
        var mode = lobby.Mode;
        var castle = lobby.Map;
        var bots = lobby.Bots;
        HBoxContainer castles = null!, defenders = null!, attackers = null!;
        void Send()
        {
            Net.Client?.Send(new SetUpMatch(picker.Style, skill, mode, castle, bots));
            _app.Settings.Style = picker.Style;
            _app.Settings.BotSkill = skill;
            _app.Settings.Mode = mode;
            _app.Settings.SiegeMap = castle;
            _app.Settings.SiegeBots = bots;
            _app.Settings.Save();
        }
        picker.Changed += _ => Send();
        var grid = new GridContainer { Columns = 2 };
        grid.AddThemeConstantOverride("h_separation", 20);
        grid.AddThemeConstantOverride("v_separation", 6);
        if (!Net.Local) SettingsPanel.AddRow(grid, "menu.mode", MapPicker.Choice(mode, MapPicker.ModeName, v => { mode = v; ShowRows(); Send(); }, 160));
        SettingsPanel.AddRow(grid, "menu.landscape", picker.BiomeRow);
        castles = MapPicker.Choice(castle, MapPicker.SiegeMapName, v => { castle = v; Send(); }, 100);
        SettingsPanel.AddRow(grid, "menu.map", castles);
        SettingsPanel.AddRow(grid, "menu.daytime", picker.TimeRow);
        _sides = MapPicker.Choice(me.Side, s => T(s == SiegeSide.Defence ? "siege.defend" : "siege.attack"), TakeSide, 210);
        SettingsPanel.AddRow(grid, "lobby.side", _sides);
        HBoxContainer Count(SiegeSide side, System.Action<int> set)
        {
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 12);
            var slider = new HSlider
            {
                MinValue = 0, MaxValue = Balance.FightersPerSide, Step = 1, Value = bots.Of(side), CustomMinimumSize = new Vector2(220, 28),
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            };
            slider.ValueChanged += v => { set((int)v); Send(); };
            var label = UiStyle.Label("", 20, UiStyle.Accent);
            label.CustomMinimumSize = new Vector2(40, 0);
            _botCounts[side] = label;
            row.AddChild(slider);
            row.AddChild(label);
            return row;
        }
        defenders = Count(SiegeSide.Defence, n => bots = SiegeBotCount.Of(n, bots.Of(SiegeSide.Attack)));
        SettingsPanel.AddRow(grid, "lobby.bots_defence", defenders);
        attackers = Count(SiegeSide.Attack, n => bots = SiegeBotCount.Of(bots.Of(SiegeSide.Defence), n));
        SettingsPanel.AddRow(grid, "lobby.bots_attack", attackers);
        SettingsPanel.AddRow(grid, "menu.difficulty", MapPicker.Choice(skill, MapPicker.SkillName, v => { skill = v; Send(); }, 100));
        // Each map of the siege lies in its own land
        void ShowRows()
        {
            foreach (var (row, on) in new[] { (picker.BiomeRow, mode != GameMode.Siege), (castles, mode == GameMode.Siege), (_sides!, mode == GameMode.Siege), (defenders, mode == GameMode.Siege), (attackers, mode == GameMode.Siege) })
                row.GetParent().GetChild<Control>(row.GetIndex() - 1).Visible = row.Visible = on;
        }
        ShowRows();
        _setup.AddChild(grid);
    }

    /// <summary>To the first group of that side with a free place.</summary>
    private void TakeSide(SiegeSide side)
    {
        if (Net.Client?.Lobby is not { } l) return;
        for (int g = 0; g < Balance.GroupsPerSide; g++)
            if (l.Players.Count(p => p.Side == side && p.Group == g) < Balance.GroupSize) { Net.Client.Send(new JoinGroup(side, g)); return; }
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
            if (_leading) BuildSetup(lobby, me);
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
            StartProblem.NoOpponents => T(lobby.Mode == GameMode.Siege ? "lobby.empty_side" : "lobby.no_opponents"),
            StartProblem.TooManyPeople => T("lobby.too_many_people", lobby.Places),
            StartProblem.TooManyCastles => T("lobby.too_many_castles", Balance.MaxWaveDefenders),
            _ => Net.Local ? "" : T("lobby.can_start"),
        };
        _title.Text = $"{T("lobby.title")}  ·  {lobby.ServerName}";
        _count.Text = Net.Local ? "" : T("lobby.players", lobby.Players.Length, lobby.Places);
        _fill.Text = T("lobby.fill", lobby.FillTo);
        _fill.Visible = lobby.Mode == GameMode.Battle && lobby.FillTo > lobby.Castles.Count();
        _map.Text = MapPicker.ModeName(lobby.Mode) + "  ·  " + T("lobby.map", lobby.Mode == GameMode.Siege ? $"{MapPicker.SiegeMapName(lobby.Map)}, {MapPicker.TimeName(lobby.Style.Time).ToLowerInvariant()}" : MapPicker.Describe(lobby.Style)) + "  ·  " + T("lobby.bot_skill", MapPicker.SkillName(lobby.BotSkill));
        _about.Visible = lobby.Mode == GameMode.Siege;
        if (_about.Visible)
        {
            _about.Text = T("siege.about", (int)Balance.CaptureSeconds, (int)(Balance.SiegeSeconds / 60)) + "\n" + T($"siegemap.{lobby.Map}.about") + "\n" + T("siege.dangers");
            foreach (var (side, label) in _botCounts) label.Text = lobby.BotsOn(side).ToString();
            foreach (var s in System.Enum.GetValues<SiegeSide>()) _sides?.GetChild<Button>((int)s).SetPressedNoSignal(me.Side == s);
            if (_leading && (_app.Settings.SiegeSide, _app.Settings.SiegeGroup) != (me.Side, me.Group)) (_app.Settings.SiegeSide, _app.Settings.SiegeGroup) = (me.Side, me.Group);
        }

        string key = string.Join("|", lobby.Players.Select(p => $"{p.Name}{p.Ready}{p.IsLeader}{p.Team}{p.CrewOf}{p.Look}{p.Side}{p.Group}")) + lobby.You + (lobby.Mode == GameMode.Siege ? lobby.Bots.ToString() : "");
        if (key != _shownPlayers)
        {
            _shownPlayers = key;
            foreach (var c in _players.GetChildren()) c.QueueFree();
            if (lobby.Mode == GameMode.Siege) _players.AddChild(Groups(lobby, me));
            else for (int i = 0; i < lobby.Players.Length; i++) _players.AddChild(PlayerRow(lobby, lobby.Players[i], me, i == lobby.You));
        }
        if (_howTo != null) RefreshHowTo();
    }

    /// <summary>Siege: the two sides next to each other, four groups each, and who is in them.</summary>
    private Control Groups(LobbyInfo lobby, LobbyPlayer me)
    {
        var all = new VBoxContainer();
        all.AddThemeConstantOverride("separation", 8);
        if (!Net.Local) all.AddChild(UiStyle.Label(T("lobby.groups"), 17, UiStyle.Dim));
        var sides = new GridContainer { Columns = 2 };
        sides.AddThemeConstantOverride("h_separation", 14);
        sides.AddThemeConstantOverride("v_separation", 8);
        all.AddChild(sides);
        var order = new[] { SiegeSide.Defence, SiegeSide.Attack };
        foreach (var side in order)
        {
            var title = UiStyle.Label(T(side == SiegeSide.Defence ? "siege.defenders" : "siege.attackers"), 22, Siege.SiegeModels.ColorOf(side).Lightened(0.5f));
            title.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            sides.AddChild(title);
        }
        var bots = order.ToDictionary(s => s, lobby.BotsByGroup);
        for (int g = 0; g < Balance.GroupsPerSide; g++)
            foreach (var side in order)
            {
                var people = lobby.Players.Where(p => p.Side == side && p.Group == g).ToList();
                bool mine = me.Side == side && me.Group == g;
                var card = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 74) };
                card.AddThemeStyleboxOverride("panel", UiStyle.Box(mine ? new Color(0.22f, 0.16f, 0.07f, 0.8f) : new Color(0.05f, 0.06f, 0.09f, 0.8f), mine ? 2 : 1, 4, 8));
                var col = Column(card, 2);
                var head = new HBoxContainer();
                col.AddChild(head);
                var name = UiStyle.Label(T("siege.group", g + 1) + $"  ·  {people.Count}/{Balance.GroupSize}", 18, mine ? UiStyle.Accent : UiStyle.Text);
                name.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                head.AddChild(name);
                if (!mine && people.Count < Balance.GroupSize)
                {
                    int group = g;
                    var go = UiStyle.Button(T("lobby.join_group"), () => Net.Client?.Send(new JoinGroup(side, group)));
                    go.AddThemeFontSizeOverride("font_size", 15);
                    head.AddChild(go);
                }
                var names = new HFlowContainer();
                names.AddThemeConstantOverride("h_separation", 14);
                col.AddChild(names);
                foreach (var p in people)
                {
                    var one = new HBoxContainer();
                    one.AddThemeConstantOverride("separation", 4);
                    one.AddChild(UiStyle.Label("●", 14, p.IsLeader ? UiStyle.Accent : p.Ready ? UiStyle.Good : UiStyle.Danger));
                    one.AddChild(UiStyle.Label(p.Name, 17, p == me ? UiStyle.Accent : UiStyle.Text));
                    if (me.IsLeader && p != me)
                    {
                        var kick = UiStyle.Button("×", () => _app.AskKick(this, p.Name));
                        kick.AddThemeFontSizeOverride("font_size", 13);
                        kick.TooltipText = T("kick.do");
                        one.AddChild(kick);
                    }
                    names.AddChild(one);
                }
                if (bots[side][g] > 0) names.AddChild(UiStyle.Label(T("siege.bots", bots[side][g]), 16, UiStyle.Dim));
                sides.AddChild(card);
            }
        return all;
    }

    /// <summary>Ready lamp, team color, name, team or whose gun they serve, status, crew button.</summary>
    private Control PlayerRow(LobbyInfo lobby, LobbyPlayer p, LobbyPlayer me, bool you)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 12);
        bool ok = p.Ready || p.IsLeader;
        row.AddChild(UiStyle.Label("●", 22, p.IsLeader ? UiStyle.Accent : ok ? UiStyle.Good : UiStyle.Danger));
        row.AddChild(new TextureRect { Texture = Models.FlagArt.Texture(ProfilePanel.ColorFor(p.Team), p.Look),
            CustomMinimumSize = new(46, 23), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize });
        var name = UiStyle.Label(p.Name, 21, you ? UiStyle.Accent : UiStyle.Text);
        name.CustomMinimumSize = new Vector2(165, 0);
        row.AddChild(name);
        var team = UiStyle.Label(p.CrewOf.Length > 0 ? T("lobby.crew_of", p.CrewOf) : T($"team.{p.Team}"), 18, p.Team == Team.None ? UiStyle.Dim : Battlefield.ColorOf(p.Team).Lightened(0.3f));
        team.CustomMinimumSize = new Vector2(130, 0);
        row.AddChild(team);
        string tag = p.IsLeader ? T("lobby.leader") : T(p.Ready ? "lobby.is_ready" : "lobby.not_ready");
        if (you) tag += $" · {T("lobby.you")}";
        row.AddChild(UiStyle.Label(tag, 18, p.IsLeader ? UiStyle.Accent : ok ? UiStyle.Good : UiStyle.Danger));
        // Serve at someone's gun, or take an own castle back
        bool full = lobby.Players.Count(x => x.CrewOf == p.Name) + 1 >= Balance.MaxGunCrew;
        bool leave = you && p.CrewOf.Length > 0, join = !you && p.CrewOf.Length == 0 && me.CrewOf != p.Name && !full;
        if (leave || join)
        {
            row.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
            var b = UiStyle.Button(T(leave ? "lobby.own_castle" : "lobby.join_crew"), () => Net.Client?.Send(new JoinCrew(leave ? "" : p.Name)));
            b.AddThemeFontSizeOverride("font_size", 15);
            row.AddChild(b);
        }
        if (me.IsLeader && !you)
        {
            if (!join) row.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
            var kick = UiStyle.Button(T("kick.do"), () => _app.AskKick(this, p.Name));
            kick.AddThemeFontSizeOverride("font_size", 15);
            row.AddChild(kick);
        }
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
        if (Net.Server?.Password is { Length: > 0 } password) lines.Add((T("lobby.password", password), password, false));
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
            label.CustomMinimumSize = new Vector2(600, 0);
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
            if (_profile is { Visible: true }) ShowProfile(false);
            else _app.ShowMenu();
        }
    }
}
