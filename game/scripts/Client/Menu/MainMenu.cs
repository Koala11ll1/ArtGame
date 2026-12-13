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
    private enum Side { None, NewGame, Settings }
    private Side _open = Side.None;

    public static MainMenu Create(App app) => new() { Name = "MainMenu", _app = app };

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
        col.AddChild(new Control { CustomMinimumSize = new Vector2(0, 50) });

        Button first = MenuButton(col, "menu.new_game", () => Toggle(Side.NewGame));
        var mp = MenuButton(col, "menu.multiplayer", () => { });
        mp.Disabled = true;
        mp.Text = $"{T("menu.multiplayer")}  ·  {T("menu.soon")}";
        MenuButton(col, "menu.settings", () => Toggle(Side.Settings));
        MenuButton(col, "menu.quit", _app.Quit);

        var foot = UiStyle.Label(T("menu.version"), 15, UiStyle.Dim);
        foot.SetAnchorsPreset(Control.LayoutPreset.BottomLeft);
        foot.Position = new Vector2(110, -60);
        foot.GrowVertical = Control.GrowDirection.Begin;
        _root.AddChild(foot);

        var open = _open;
        _open = Side.None;
        if (open != Side.None) Toggle(open);
        else first.CallDeferred(Control.MethodName.GrabFocus);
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
    public void OpenForm(bool settings)
    {
        var side = settings ? Side.Settings : Side.NewGame;
        if (_open != side) Toggle(side);
    }

    private void Toggle(Side side)
    {
        _side?.QueueFree();
        _side = null;
        if (_open == side) { _open = Side.None; return; }
        _open = side;
        Control panel = side == Side.NewGame ? NewGamePanel() : SettingsForm();
        panel.Position = new Vector2(600, 330);
        _root.AddChild(panel);
        _side = panel;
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

        col.AddChild(UiStyle.Label(T("menu.rules", Balance.KillsToWin, Balance.MatchDuration / 60), 15, UiStyle.Dim));

        void Start()
        {
            s.Name = string.IsNullOrWhiteSpace(name.Text) ? "Vlad" : name.Text.Trim();
            s.Bots = (int)botSlider.Value;
            s.RandomSeed = random.ButtonPressed;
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
