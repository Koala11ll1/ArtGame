using System.Linq;
using System;
using Artillery.Core;
using Godot;
using static NightArtillery.Client.Localization;

namespace NightArtillery.Client;

/// <summary>Title screen: night castle backdrop, main buttons on the left, new game / settings forms on the right.</summary>
public partial class MainMenu : Node
{
    private App _app = null!;
    private Control _root = null!;
    private Control? _side;
    private enum Side { None, NewGame, Siege, Multiplayer, Settings, Achievements, Account, Credits }
    private string? _notice;
    private Side _open = Side.None;

    /// <param name="notice">Shown under the title, e.g. why the connection ended.</param>
    public static MainMenu Create(App app, string? notice = null) => new() { Name = "MainMenu", _app = app, _notice = notice };

    public override void _Ready()
    {
        AddChild(MenuBackdrop.Create(_app.Settings));
        var layer = new CanvasLayer { Name = "UI" };
        AddChild(layer);
        _root = new Control();
        _root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        layer.AddChild(_root);
        Rebuild();
    }

    private void Rebuild()
    {
        foreach (var c in _root.GetChildren()) { _root.RemoveChild(c); c.QueueFree(); }
        _side = null;

        // Left shade so the text reads over the scene
        var shade = new TextureRect
        {
            Texture = Gradient(),
            StretchMode = TextureRect.StretchModeEnum.Scale,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        shade.SetAnchorsPreset(Control.LayoutPreset.LeftWide);
        shade.OffsetRight = 900;
        _root.AddChild(shade);

        var col = new VBoxContainer { Position = new Vector2(110, 170) };
        col.AddThemeConstantOverride("separation", 14);
        _root.AddChild(col);
        col.AddChild(UiStyle.Label(T("menu.title"), 68, UiStyle.Accent));
        col.AddChild(UiStyle.Label(T("menu.subtitle"), 22, UiStyle.Dim));
        if (_notice != null)
        {
            var note = UiStyle.Label(_notice, 20, UiStyle.Danger);
            note.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            note.CustomMinimumSize = new Vector2(440, 0);
            col.AddChild(note);
        }
        col.AddChild(new Control { CustomMinimumSize = new Vector2(0, 30) });

        Button first = MenuButton(col, "menu.new_game", () => Toggle(Side.NewGame));
        MenuButton(col, "menu.siege", () => Toggle(Side.Siege));
        MenuButton(col, "menu.tutorial", StartTutorial);
        MenuButton(col, "menu.multiplayer", () => Toggle(Side.Multiplayer));
        MenuButton(col, "menu.achievements", () => Toggle(Side.Achievements));
        MenuButton(col, "menu.settings", () => Toggle(Side.Settings));
        MenuButton(col, "menu.credits", () => Toggle(Side.Credits));
        MenuButton(col, "menu.quit", _app.Quit);

        var foot = UiStyle.Label($"v{Updater.Current} · " + T("menu.version"), 15, UiStyle.Dim);
        foot.SetAnchorsPreset(Control.LayoutPreset.BottomLeft);
        foot.Position = new Vector2(110, -60);
        foot.GrowVertical = Control.GrowDirection.Begin;
        _root.AddChild(foot);

        // The account tab, apart from the game's buttons
        if (_app.Settings.Token != "" || !_app.Scripted)
        {
            var me = UiStyle.Button(_app.Account.SignedIn ? $"● {_app.Settings.Nick}" : T("acc.title.SignIn"), () =>
            {
                if (_app.Account.SignedIn) Toggle(Side.Account);
                else _app.AskToSignIn();
            }, 300);
            me.SetAnchorsPreset(Control.LayoutPreset.TopRight);
            me.GrowHorizontal = Control.GrowDirection.Begin;
            me.Position = new Vector2(-330, 24);
            _root.AddChild(me);
        }

        var open = _open;
        _open = Side.None;
        if (open != Side.None) Toggle(open);
        else first.CallDeferred(Control.MethodName.GrabFocus);
    }

    /// <summary>One weak opponent and the step-by-step hints.</summary>
    private void StartTutorial()
    {
        _app.Settings.TutorialDone = false;
        var args = _app.ArgsFromSettings();
        (args.Bots, args.BotSkill, args.Mode) = (1, BotSkill.Recruit, GameMode.Battle);
        _app.StartMatch(args);
    }

    private static Button MenuButton(VBoxContainer col, string key, Action action)
    {
        var b = UiStyle.Button(T(key), action, 380);
        b.Alignment = HorizontalAlignment.Left;
        b.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
        b.AddThemeFontSizeOverride("font_size", 26);
        col.AddChild(b);
        return b;
    }

    /// <summary>Dev (menu screenshots): open the "new game" or the settings form.</summary>
    public void OpenForm(bool settings, bool multiplayer = false)
    {
        var side = multiplayer ? Side.Multiplayer : settings ? Side.Settings : Side.NewGame;
        if (_open != side) Toggle(side);
    }

    /// <summary>Dev (menu screenshots).</summary>
    public void OpenAccount()
    {
        if (_open != Side.Account) Toggle(Side.Account);
    }

    public void OpenAchievements()
    {
        if (_open != Side.Achievements) Toggle(Side.Achievements);
    }

    private void Toggle(Side side)
    {
        _side?.QueueFree();
        _side = null;
        if (_open == side) { _open = Side.None; return; }
        _open = side;
        Control panel = side switch
        {
            Side.NewGame => NewGamePanel(),
            Side.Siege => SiegePanel(),
            Side.Multiplayer => MultiplayerPanel(),
            Side.Achievements => AchievementsPanel(),
            Side.Account => AccountPanel.Create(_app, () => Toggle(Side.Achievements)),
            Side.Credits => CreditsPanel(),
            _ => SettingsForm(),
        };
        panel.Position = side switch { Side.Multiplayer => new Vector2(780, 110), Side.Achievements or Side.Credits => new Vector2(780, 90), Side.Account => new Vector2(1180, 90), _ => new Vector2(600, 330) };
        _root.AddChild(panel);
        _side = panel;
    }

    /// <summary>Authors and licences of everything the game did not make itself, plus the privacy policy.</summary>
    private Control CreditsPanel()
    {
        var panel = new PanelContainer { CustomMinimumSize = new Vector2(900, 0) };
        panel.AddThemeStyleboxOverride("panel", UiStyle.Box(new Color(0.03f, 0.04f, 0.06f, 0.92f), 1, 6, 26));
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 12);
        panel.AddChild(col);
        col.AddChild(UiStyle.Label(T("menu.credits").ToUpperInvariant(), 28, UiStyle.Accent));
        var text = new RichTextLabel
        {
            BbcodeEnabled = true,
            Text = Legal.CreditsBbCode(),
            CustomMinimumSize = new Vector2(0, 760),
            SelectionEnabled = true,
            FitContent = false,
        };
        text.AddThemeFontSizeOverride("normal_font_size", 16);
        text.AddThemeFontSizeOverride("bold_font_size", 19);
        text.MetaClicked += meta => OS.ShellOpen(meta.AsString());
        col.AddChild(text);
        col.AddChild(UiStyle.Button(T("acc.privacy_open"), () => OS.ShellOpen(Legal.PrivacyUrl), 320));
        return panel;
    }

    private Control SiegePanel()
    {
        var panel = new PanelContainer { CustomMinimumSize = new Vector2(620, 0) };
        panel.AddThemeStyleboxOverride("panel", UiStyle.Box(new Color(0.03f, 0.04f, 0.06f, 0.92f), 1, 6, 26));
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 14);
        panel.AddChild(col);
        col.AddChild(UiStyle.Label(T("menu.siege").ToUpperInvariant(), 28, UiStyle.Accent));
        void Text(string text)
        {
            var l = UiStyle.Label(text, 17, UiStyle.Dim);
            l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            col.AddChild(l);
        }
        Text(T("siege.about", Balance.FightersPerSide, (int)Balance.CaptureSeconds, (int)(Balance.SiegeSeconds / 60)));
        Text(T("siege.keys"));
        Text(T("siege.dangers"));
        var about = UiStyle.Label("", 17, UiStyle.Text);
        about.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        void About() => about.Text = T($"siegemap.{_app.Settings.SiegeMap}.about");
        About();
        col.AddChild(MapPicker.Choice(_app.Settings.SiegeMap, MapPicker.SiegeMapName, m => { _app.Settings.SiegeMap = m; _app.Settings.Save(); About(); }, 108));
        var times = new MapPicker(_app.Settings.Style);
        times.Changed += st => { _app.Settings.Style = st; _app.Settings.Save(); };
        col.AddChild(times.TimeRow);
        col.AddChild(about);
        var sides = new HBoxContainer();
        sides.AddThemeConstantOverride("separation", 10);
        col.AddChild(sides);
        foreach (var (key, side) in new[] { ("siege.defend", SiegeSide.Defence), ("siege.attack", SiegeSide.Attack) })
        {
            var b = UiStyle.Button(T(key), () => _app.StartSiege(side), 360);
            b.AddThemeFontSizeOverride("font_size", 24);
            b.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            sides.AddChild(b);
        }
        col.AddChild(new HSeparator());
        Text(T("siege.online", Balance.GroupsPerSide, Balance.GroupSize, (int)Balance.FightersPerSide * 2));
        var together = UiStyle.Button(T("siege.together"), () =>
        {
            // The lobby starts out with this mode; it can be changed there
            _app.Settings.Mode = GameMode.Siege;
            Toggle(Side.Multiplayer);
        }, 360);
        together.AddThemeFontSizeOverride("font_size", 24);
        col.AddChild(together);
        return panel;
    }

    /// <summary>Dev (menu screenshots).</summary>
    public void OpenSiege()
    {
        if (_open != Side.Siege) Toggle(Side.Siege);
    }

    private Control AchievementsPanel()
    {
        var panel = new PanelContainer { CustomMinimumSize = new Vector2(760, 0) };
        panel.AddThemeStyleboxOverride("panel", UiStyle.Box(new Color(0.03f, 0.04f, 0.06f, 0.92f), 1, 6, 26));
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 12);
        panel.AddChild(col);
        var done = new Achievements(_app.Settings.Achievements);
        col.AddChild(UiStyle.Label(T("menu.achievements").ToUpperInvariant(), 28, UiStyle.Accent));
        col.AddChild(UiStyle.Label(T("ach.count", Achievements.All.Count(done.Has), Achievements.All.Count), 18, UiStyle.Dim));
        var scroll = new ScrollContainer { CustomMinimumSize = new Vector2(0, 780), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        col.AddChild(scroll);
        var list = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        list.AddThemeConstantOverride("separation", 10);
        scroll.AddChild(list);
        foreach (var a in Achievements.All)
        {
            bool has = done.Has(a);
            var row = new HBoxContainer();
            list.AddChild(row);
            row.AddThemeConstantOverride("separation", 16);
            row.AddChild(UiStyle.AchievementIcon(a.Id, 64, has));
            var text = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            row.AddChild(text);
            text.AddChild(UiStyle.Label(T($"ach.{a.Id}.name"), 21, has ? UiStyle.Accent : UiStyle.Text));
            text.AddChild(UiStyle.Label(T($"ach.{a.Id}.how"), 16, UiStyle.Dim));
            var mark = UiStyle.Label(has ? T("ach.done") : a.Goal > 1 ? $"{Math.Floor(done.Of(a.Id))} / {a.Goal}" : "—", 18,
                has ? UiStyle.Good : UiStyle.Dim);
            mark.CustomMinimumSize = new Vector2(150, 0);
            mark.HorizontalAlignment = HorizontalAlignment.Right;
            row.AddChild(mark);
            row.AddChild(new Control { CustomMinimumSize = new Vector2(16, 0) }); // clear of the scroll bar
        }
        return panel;
    }

    private Control SettingsForm()
    {
        var p = SettingsPanel.Create(_app.Settings);
        p.Closed += () => Toggle(Side.Settings);
        p.Changed += languageChanged =>
        {
            if (languageChanged) Callable.From(Rebuild).CallDeferred();
        };
        return p;
    }

    private Control NewGamePanel()
    {
        var s = _app.Settings;
        var panel = new PanelContainer { CustomMinimumSize = new Vector2(560, 0) };
        panel.AddThemeStyleboxOverride("panel", UiStyle.Box(new Color(0.03f, 0.04f, 0.06f, 0.9f), 1, 6, 26));
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 14);
        panel.AddChild(col);
        col.AddChild(UiStyle.Label(T("menu.new_game").ToUpperInvariant(), 28, UiStyle.Accent));

        var grid = new GridContainer { Columns = 2 };
        grid.AddThemeConstantOverride("h_separation", 24);
        grid.AddThemeConstantOverride("v_separation", 12);
        col.AddChild(grid);

        var name = new LineEdit { Text = s.Name, MaxLength = 16, CustomMinimumSize = new Vector2(260, 0) };
        Row(grid, "menu.name", name);

        var bots = new HBoxContainer();
        var botSlider = new HSlider
        {
            MinValue = 1, MaxValue = 9, Step = 1, Value = s.Bots, TickCount = 9, TicksOnBorders = true,
            CustomMinimumSize = new Vector2(220, 28), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
        };
        var botLabel = UiStyle.Label(s.Bots.ToString(), 22, UiStyle.Accent);
        botLabel.CustomMinimumSize = new Vector2(40, 0);
        botSlider.ValueChanged += v => botLabel.Text = ((int)v).ToString();
        bots.AddChild(botSlider);
        bots.AddChild(botLabel);
        Row(grid, "menu.bots", bots);

        var mapRow = new HBoxContainer();
        mapRow.AddThemeConstantOverride("separation", 16);
        var random = new CheckBox { Text = T("menu.random_map"), ButtonPressed = s.RandomSeed };
        var seed = new LineEdit
        {
            Text = s.Seed.ToString(), PlaceholderText = T("menu.seed"), Editable = !s.RandomSeed,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        random.Toggled += on => seed.Editable = !on;
        mapRow.AddChild(random);
        mapRow.AddChild(seed);
        Row(grid, "menu.map", mapRow);
        var picker = new MapPicker(s.Style);
        Row(grid, "menu.landscape", picker.BiomeRow);
        Row(grid, "menu.daytime", picker.TimeRow);
        var skill = s.BotSkill;
        Row(grid, "menu.difficulty", MapPicker.Choice(s.BotSkill, MapPicker.SkillName, v => skill = v, 104));

        var rules = UiStyle.Label("", 15, UiStyle.Dim);
        rules.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        var mode = s.Mode == GameMode.Siege ? GameMode.Battle : s.Mode; // the siege has its own panel
        void ShowMode(GameMode v)
        {
            mode = v;
            botSlider.Editable = v == GameMode.Battle;
            rules.Text = v == GameMode.Battle ? T("menu.rules", Balance.KillsToWin, Balance.MatchDuration / 60)
                : T("menu.rules_waves", Balance.WaveCount, Balance.WaveLives(1));
        }
        ShowMode(mode);
        Row(grid, "menu.mode", MapPicker.Choice(mode, MapPicker.ModeName, ShowMode, 160, GameMode.Siege));
        col.AddChild(rules);

        void Start()
        {
            s.Name = string.IsNullOrWhiteSpace(name.Text) ? "Vlad" : name.Text.Trim();
            s.Bots = (int)botSlider.Value;
            s.RandomSeed = random.ButtonPressed;
            s.Style = picker.Style;
            s.BotSkill = skill;
            s.Mode = mode;
            if (!s.RandomSeed)
                s.Seed = ulong.TryParse(seed.Text.Trim(), out var v) ? v : StableHash(seed.Text.Trim());
            s.Save();
            _app.StartMatch(_app.ArgsFromSettings());
        }
        name.TextSubmitted += _ => Start();
        var go = UiStyle.Button(T("menu.start"), Start, 240);
        go.AddThemeFontSizeOverride("font_size", 26);
        go.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
        col.AddChild(go);
        go.CallDeferred(Control.MethodName.GrabFocus);
        return panel;
    }

    private Control MultiplayerPanel()
    {
        var s = _app.Settings;
        var panel = new PanelContainer { CustomMinimumSize = new Vector2(640, 0) };
        panel.AddThemeStyleboxOverride("panel", UiStyle.Box(new Color(0.03f, 0.04f, 0.06f, 0.9f), 1, 6, 26));
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 12);
        panel.AddChild(col);

        var top = new GridContainer { Columns = 2 };
        top.AddThemeConstantOverride("h_separation", 24);
        col.AddChild(top);
        var name = new LineEdit
        {
            Text = s.Name, MaxLength = NetCodec.MaxNameLength, CustomMinimumSize = new Vector2(260, 0),
            Editable = !_app.Account.SignedIn, // the account's nick
        };
        Row(top, "menu.name", name);
        var error = UiStyle.Label("", 17, UiStyle.Danger);
        error.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        error.Visible = false;

        string Name()
        {
            s.Name = NetCodec.Name(string.IsNullOrWhiteSpace(name.Text) ? "Vlad" : name.Text);
            return s.Name;
        }
        void Error(string text)
        {
            error.Text = text;
            error.Visible = true;
        }

        // Join: the first thing seen
        var joining = new VBoxContainer();
        joining.AddThemeConstantOverride("separation", 12);
        joining.AddChild(UiStyle.Label(T("mp.join_title"), 24, UiStyle.Accent));
        joining.AddChild(UiStyle.Label(T("mp.public_list"), 17, UiStyle.Dim));
        var open = new VBoxContainer();
        open.AddThemeConstantOverride("separation", 6);
        joining.AddChild(open);
        open.AddChild(UiStyle.Label(T("mp.public_loading"), 17, UiStyle.Dim));
        async void Refresh()
        {
            var found = await Net.PublicList.Fetch();
            if (!IsInstanceValid(open)) return; // the menu has moved on
            foreach (var c in open.GetChildren()) c.QueueFree();
            if (found is not { Count: > 0 })
                open.AddChild(UiStyle.Label(T(found == null ? "mp.public_off" : "mp.lan_none"), 17, UiStyle.Dim));
            foreach (var f in found ?? new())
            {
                bool old = f.Protocol != NetCodec.Protocol;
                var b = UiStyle.Button((f.Official ? $"★ {T("mp.official")}  ·  " : "") + T("mp.lan_entry", f.Name, f.Players) + (f.InMatch ? $"  ·  {T("mp.lan_busy")}" : "")
                    + (old ? $"  ·  {T("mp.public_old")}" : ""), () => Join(f.Address));
                b.Alignment = HorizontalAlignment.Left;
                b.Disabled = f.InMatch || old;
                open.AddChild(b);
            }
        }
        var refresh = new Timer { WaitTime = 10, Autostart = true };
        panel.AddChild(refresh);
        refresh.Timeout += Refresh;
        Refresh();

        joining.AddChild(UiStyle.Label(T("mp.lan"), 17, UiStyle.Dim));
        var lan = new VBoxContainer();
        lan.AddThemeConstantOverride("separation", 6);
        joining.AddChild(lan);
        var browser = new Net.LanBrowser { Name = "LanBrowser" };
        panel.AddChild(browser);
        string shown = "-";
        var timer = new Timer { WaitTime = 0.5, Autostart = true };
        panel.AddChild(timer);
        timer.Timeout += () =>
        {
            var found = browser.Servers.OrderBy(f => f.Address).ToList();
            string key = string.Join("|", found.Select(f => $"{f.Address}{f.Server.Players}{f.Server.InMatch}"));
            if (key == shown) return;
            shown = key;
            foreach (var c in lan.GetChildren()) c.QueueFree();
            if (found.Count == 0) lan.AddChild(UiStyle.Label(T("mp.lan_none"), 17, UiStyle.Dim));
            foreach (var f in found)
            {
                string text = (f.Server.Locked ? $"[{T("mp.locked")}]  " : "") + T("mp.lan_entry", f.Server.Name, f.Server.Players) + (f.Server.InMatch ? $"  ·  {T("mp.lan_busy")}" : "")
                              + $"  ·  {f.Address}";
                var b = UiStyle.Button(text, () => Join(f.Address));
                b.Alignment = HorizontalAlignment.Left;
                b.Disabled = f.Server.InMatch;
                lan.AddChild(b);
            }
        };
        joining.AddChild(new HSeparator());
        joining.AddChild(UiStyle.Label(T("mp.by_address"), 17, UiStyle.Dim));
        var joinRow = new HBoxContainer();
        joinRow.AddThemeConstantOverride("separation", 16);
        joining.AddChild(joinRow);
        var address = new LineEdit
        {
            Text = s.LastAddress, PlaceholderText = T("mp.address_hint"), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
        };
        joinRow.AddChild(address);
        void Join(string text)
        {
            if (LanDiscovery.ParseAddress(text) is not { } a) { Error(T("mp.bad_address")); return; }
            s.LastAddress = text.Trim();
            string n = Name();
            s.Save();
            _app.JoinGame(a.Host, a.Port, n);
        }
        address.TextSubmitted += Join;
        joinRow.AddChild(UiStyle.Button(T("mp.connect"), () => Join(address.Text), 220));
        // Host: opened by its button, in place of the server list
        var hosting = new VBoxContainer { Visible = false };
        hosting.AddThemeConstantOverride("separation", 12);
        hosting.AddChild(UiStyle.Label(T("mp.host_title"), 24, UiStyle.Accent));
        var hostGrid = new GridContainer { Columns = 2 };
        hostGrid.AddThemeConstantOverride("h_separation", 24);
        hostGrid.AddThemeConstantOverride("v_separation", 10);
        hosting.AddChild(hostGrid);
        var port = new SpinBox { MinValue = 1024, MaxValue = 65535, Value = s.Port, CustomMinimumSize = new Vector2(160, 0) };
        Row(hostGrid, "mp.port", port);
        var fill = new HBoxContainer();
        var fillSlider = new HSlider
        {
            MinValue = 2, MaxValue = Balance.MaxPlayers, Step = 1, Value = s.FillTo, TickCount = Balance.MaxPlayers - 1,
            TicksOnBorders = true, CustomMinimumSize = new Vector2(220, 28), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
        };
        var fillLabel = UiStyle.Label(s.FillTo.ToString(), 22, UiStyle.Accent);
        fillLabel.CustomMinimumSize = new Vector2(40, 0);
        fillSlider.ValueChanged += v => fillLabel.Text = ((int)v).ToString();
        fill.AddChild(fillSlider);
        fill.AddChild(fillLabel);
        Row(hostGrid, "mp.fill", fill);
        var hostPicker = new MapPicker(s.Style);
        Row(hostGrid, "menu.landscape", hostPicker.BiomeRow);
        Row(hostGrid, "menu.daytime", hostPicker.TimeRow);
        var hostSkill = s.BotSkill;
        Row(hostGrid, "menu.difficulty", MapPicker.Choice(s.BotSkill, MapPicker.SkillName, v => hostSkill = v, 104));
        var password = new LineEdit { MaxLength = NetCodec.MaxPasswordLength, PlaceholderText = T("mp.password_hint") };
        Row(hostGrid, "mp.password", password);
        var listed = new CheckBox { Text = T("mp.public_hint") };
        Row(hostGrid, "mp.public", listed);
        var create = UiStyle.Button(T("mp.create"), () =>
        {
            s.Port = (int)port.Value;
            s.FillTo = (int)fillSlider.Value;
            s.Style = hostPicker.Style;
            s.BotSkill = hostSkill;
            string n = Name();
            s.Save();
            bool pub = listed.ButtonPressed;
            if (_app.HostGame(n, s.Port, s.FillTo, s.Style, password.Text) != Godot.Error.Ok) Error(T("mp.port_busy", s.Port));
            else _app.Net.Public = pub;
        }, 240);
        create.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
        hosting.AddChild(create);

        col.AddChild(new HSeparator());
        col.AddChild(joining);
        col.AddChild(hosting);
        col.AddChild(error);
        Button toggle = null!;
        toggle = UiStyle.Button(T("mp.host_open"), () =>
        {
            hosting.Visible = !hosting.Visible;
            joining.Visible = !hosting.Visible;
            error.Visible = false;
            toggle.Text = T(hosting.Visible ? "mp.host_back" : "mp.host_open");
        }, 320);
        col.AddChild(toggle);
        timer.EmitSignal(Timer.SignalName.Timeout);
        return panel;
    }

    private static void Row(GridContainer grid, string key, Control control) => SettingsPanel.AddRow(grid, key, control);

    /// <summary>A text seed ("castle") maps to the same map every time.</summary>
    private static ulong StableHash(string text)
    {
        ulong h = 14695981039346656037;
        foreach (char c in text) h = (h ^ c) * 1099511628211;
        return h % 1_000_000_000;
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape } && _open != Side.None)
        {
            Toggle(_open);
            GetViewport().SetInputAsHandled();
        }
    }

    private static GradientTexture2D Gradient()
    {
        var g = new Gradient();
        g.SetColor(0, new Color(0.01f, 0.015f, 0.03f, 0.85f));
        g.SetColor(1, new Color(0.01f, 0.015f, 0.03f, 0f));
        return new GradientTexture2D { Gradient = g, FillFrom = new Vector2(0, 0), FillTo = new Vector2(1, 0), Width = 256, Height = 4 };
    }
}
