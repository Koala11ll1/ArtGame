using System;
using Artillery.Core;
using Godot;
using NightArtillery.Client.Models;
using static NightArtillery.Client.Localization;

namespace NightArtillery.Client;

/// <summary>
/// Full-screen customization in the lobby: own name, team and look on the left, own soldiers on the right,
/// and between them the castle, shown by the backdrop.
/// </summary>
public partial class ProfilePanel : HBoxContainer
{
    private readonly Button[] _tabs = new Button[3];
    private readonly GridContainer[] _pages = new GridContainer[3];
    private readonly TextureRect _flag = new() { Visible = false, CustomMinimumSize = new(0, 250),
        ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered };
    private PanelContainer _stagePanel = null!;

    public event Action<int>? PageChanged;
    public int Page { get; private set; }

    internal void SelectPage(int index)
    {
        for (int i = 0; i < _pages.Length; i++) _pages[i].Visible = i == index;
        Page = index;
        PageChanged?.Invoke(index);
        _tabs[index].ButtonPressed = true;
        _stagePanel.Visible = index == 0;
        if (index == 0) ShowFigures();
        _flag.Visible = index == 2;
        if (index == 2) _flag.Texture = FlagArt.Texture(ColorFor(Team), Look);
    }

    private LineEdit _name = null!;
    private SubViewport _stage = null!;
    private Node3D? _figures;
    private string _sentName = "";

    public Team Team { get; private set; }
    public PlayerLook Look { get; private set; }
    public string PlayerName => _sentName;
    /// <summary>Something changed and the server has to know.</summary>
    public event Action? Changed;
    public event Action? Closed;

    public static ProfilePanel Create(string name, Team team, PlayerLook look)
    {
        var p = new ProfilePanel { Name = "Profile", Team = team, Look = look, _sentName = name };
        p.Build();
        return p;
    }

    private void Build()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        static StyleBoxFlat Back() => UiStyle.Box(new Color(0.03f, 0.04f, 0.06f, 0.88f), 1, 6, 30);
        var panel = new PanelContainer { CustomMinimumSize = new Vector2(660, 0) };
        panel.AddThemeStyleboxOverride("panel", Back());
        AddChild(panel);
        var col = new VBoxContainer();
        col.AddThemeConstantOverride("separation", 14);
        panel.AddChild(col);
        col.AddChild(UiStyle.Label(T("lobby.profile"), 40, UiStyle.Accent));
        _name = new LineEdit { Text = _sentName, MaxLength = NetCodec.MaxNameLength, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _name.TextSubmitted += _ => Rename();
        _name.FocusExited += Rename;
        var top = new GridContainer { Columns = 2 };
        top.AddThemeConstantOverride("h_separation", 20);
        top.AddThemeConstantOverride("v_separation", 10);
        col.AddChild(top);
        SettingsPanel.AddRow(top, "menu.name", _name);

        var teams = new HFlowContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        var group = new ButtonGroup();
        foreach (var t in Enum.GetValues<Team>())
        {
            var b = new Button { Text = T($"team.{t}"), ToggleMode = true, ButtonGroup = group, ButtonPressed = t == Team };
            b.AddThemeFontSizeOverride("font_size", 18);
            if (t != Team.None)
            {
                var c = Battlefield.ColorOf(t);
                foreach (var state in new[] { "font_color", "font_hover_color", "font_focus_color", "font_pressed_color", "font_hover_pressed_color" })
                    b.AddThemeColorOverride(state, c.Lightened(0.35f));
                var on = UiStyle.Box(new Color(c, 0.35f), 2, 3, 14);
                on.BorderColor = c;
                b.AddThemeStyleboxOverride("pressed", on);
            }
            b.Pressed += () =>
            {
                if (Team == t) return;
                Team = t;
                Update();
            };
            Audio.Sfx.Hook(b);
            teams.AddChild(b);
        }
        SettingsPanel.AddRow(top, "lobby.team", teams);

        col.AddChild(new HSeparator());
        var tabs = new HBoxContainer();
        col.AddChild(tabs);
        var pages = new ButtonGroup();
        foreach (string key in new[] { "Soldier", "Castle", "Flag" })
        {
            int index = tabs.GetChildCount();
            var tab = new Button { Text = T("look." + key), ButtonGroup = pages, ToggleMode = true,
                ButtonPressed = index == 0, SizeFlagsHorizontal = SizeFlags.ExpandFill };
            tab.AddThemeFontSizeOverride("font_size", 23);
            tab.Pressed += () => SelectPage(index);
            Audio.Sfx.Hook(tab);
            tabs.AddChild(tab);
            _tabs[index] = tab;
            var grid = new GridContainer { Columns = 2, Visible = index == 0 };
            grid.AddThemeConstantOverride("h_separation", 20);
            grid.AddThemeConstantOverride("v_separation", 10);
            col.AddChild(grid);
            _pages[index] = grid;
        }
        Pick(_pages[0], "look.character", Look.Character, v => Look with { Character = v });
        Pick(_pages[0], "look.Hat", Look.Hat, v => Look with { Hat = v });
        Pick(_pages[0], "look.Kit", Look.Kit, v => Look with { Kit = v });
        Pick(_pages[0], "look.Camo", Look.Camo, v => Look with { Camo = v });
        Pick(_pages[0], "look.Weave", Look.Weave, v => Look with { Weave = v });
        Pick(_pages[0], "look.Armour", Look.Armour, v => Look with { Armour = v });
        Pick(_pages[0], "look.Pack", Look.Pack, v => Look with { Pack = v });
        Pick(_pages[0], "look.Trim", Look.Trim, v => Look with { Trim = v });
        Pick(_pages[0], "look.Patch", Look.Patch, v => Look with { Patch = v });

        Pick(_pages[1], "look.stone", Look.Stone, v => Look with { Stone = v });
        Pick(_pages[1], "look.roof", Look.Roof, v => Look with { Roof = v });
        Pick(_pages[1], "look.towers", Look.Towers, v => Look with { Towers = v });
        Pick(_pages[1], "look.Hall", Look.Hall, v => Look with { Hall = v });
        Pick(_pages[1], "look.Gate", Look.Gate, v => Look with { Gate = v });
        Pick(_pages[1], "look.Drape", Look.Drape, v => Look with { Drape = v });
        Pick(_pages[1], "look.Yard", Look.Yard, v => Look with { Yard = v });
        Pick(_pages[1], "look.Lamp", Look.Lamp, v => Look with { Lamp = v });

        Pick(_pages[2], "look.Pattern", Look.Banner, v => Look with { Banner = v });
        Pick(_pages[2], "look.Field", Look.Field, v => Look with { Field = v });
        Pick(_pages[2], "look.Accent", Look.Accent, v => Look with { Accent = v });
        Pick(_pages[2], "look.Crest", Look.Crest, v => Look with { Crest = v });
        Pick(_pages[2], "look.Symbol", Look.Symbol, v => Look with { Symbol = v });
        col.AddChild(_flag);
        col.AddChild(new Control { SizeFlagsVertical = SizeFlags.ExpandFill });
        var done = UiStyle.Button(T("lobby.customize_done"), () => Closed?.Invoke());
        done.AddThemeFontSizeOverride("font_size", 28);
        col.AddChild(done);
        AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore }); // the castle shows here

        // Own small world, so the night outside does not light the figures
        var view = new SubViewportContainer { Stretch = true, CustomMinimumSize = new Vector2(660, 0), MouseFilter = MouseFilterEnum.Ignore };
        _stage = new SubViewport { OwnWorld3D = true, Msaa3D = Viewport.Msaa.Msaa4X };
        view.AddChild(_stage);
        var stage = _stagePanel = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
        stage.AddThemeStyleboxOverride("panel", Back());
        stage.AddChild(view);
        AddChild(stage);
        _stage.AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color(0.07f, 0.08f, 0.1f),
                AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = new Color(0.75f, 0.8f, 0.9f), AmbientLightEnergy = 0.6f,
                TonemapMode = Godot.Environment.ToneMapper.Agx,
            },
        });
        _stage.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-35, 155, 0), LightEnergy = 1.6f });
        var cam = new Camera3D { Fov = 30 };
        _stage.AddChild(cam);
        cam.Position = new Vector3(0, 1.15f, -6.1f);
        cam.RotationDegrees = new Vector3(-3, 180, 0);
        ShowFigures();
    }

    /// <summary>A dropdown with every value of the enum.</summary>
    private void Pick<TEnum>(GridContainer grid, string key, TEnum value, Func<TEnum, PlayerLook> with) where TEnum : struct, Enum
    {
        var values = Enum.GetValues<TEnum>();
        var o = new OptionButton { CustomMinimumSize = new Vector2(190, 0), SizeFlagsHorizontal = SizeFlags.ExpandFill };
        o.AddThemeFontSizeOverride("font_size", 20);
        foreach (var v in values) o.AddItem(T($"look.{typeof(TEnum).Name}.{v}"));
        o.Selected = Array.IndexOf(values, value);
        o.ItemSelected += i =>
        {
            Look = with(values[i]);
            Update();
        };
        grid.AddChild(UiStyle.Label(T(key), 20, UiStyle.Dim));
        grid.AddChild(o);
    }

    private void Rename()
    {
        string name = NetCodec.Name(string.IsNullOrWhiteSpace(_name.Text) ? _sentName : _name.Text);
        _name.Text = name;
        if (name == _sentName) return;
        _sentName = name;
        Changed?.Invoke();
    }

    private void Update()
    {
        if (_flag.Visible) _flag.Texture = FlagArt.Texture(ColorFor(Team), Look);
        if (Page == 0) ShowFigures();
        Changed?.Invoke();
    }

    /// <summary>Castle and armband color: the team's, or the default blue without one.</summary>
    public static Color ColorFor(Team t) => Battlefield.ColorOf(t == Team.None ? Team.Blue : t);

    private void ShowFigures()
    {
        _figures?.QueueFree();
        _figures = new Node3D();
        _stage.AddChild(_figures);
        var gunner = Soldier.Create(ColorFor(Team), Outfit.Gunner, 0.37f, Look); // the man the player walks as
        gunner.Position = new Vector3(-0.42f, 0, 0);
        var sentry = Soldier.Create(ColorFor(Team), Outfit.Sentry, 3.3f, Look);
        sentry.Position = new Vector3(0.42f, 0, 0.25f);
        sentry.Snap(Pose.Guard);
        foreach (var s in new[] { gunner, sentry }) _figures.AddChild(s);
    }

    public override void _Process(double delta)
    {
        if (_figures == null || !_stagePanel.IsVisibleInTree()) return;
        float yaw = Mathf.Sin(Time.GetTicksMsec() / 1800f) * 0.7f;
        foreach (var c in _figures.GetChildren()) ((Node3D)c).Rotation = new Vector3(0, yaw + (c.GetIndex() == 1 ? Mathf.Pi : 0), 0);
    }
}
