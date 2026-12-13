using System;
using System.Collections.Generic;
using System.Linq;
using Artillery.Core;
using Godot;
using NightArtillery.Server;

namespace NightArtillery.Client;

/// <summary>
/// Match setup. Defaults come from the saved <see cref="Settings"/>; the command line overrides them:
/// -- --seed 42 --bots 5 --name Vlad --map desert|forest|mountains --time day|night
/// --difficulty recruit|easy|normal|hard|veteran --lang en --no-volumetric --trees 0.5
/// --play --screenshots DIR --preview DIR.
/// Any of --seed, --bots, --name, --play, --screenshots, --preview skips the main menu and starts the match at once.
/// </summary>
public sealed class GameArgs
{
    public ulong Seed = 2024;
    /// <summary>Pick a new seed for every match ("play again" included).</summary>
    public bool RandomSeed;
    public int Bots = 5;
    /// <summary>Map type and day or night (offline match, or the match a host starts).</summary>
    public MapStyle Style;
    public BotSkill BotSkill = BotSkill.Normal;
    public string Name = "Vlad";
    public string Locale = "uk";
    public bool VolumetricFog = true;
    public float TreeDensity = 1f;
    public string? ScreenshotDir;
    public string? PreviewDir;
    /// <summary>Dev: render the menus to PNG files and quit.</summary>
    public string? UiShotsDir;
    /// <summary>Dev: write every synthesized sound to a WAV file and quit.</summary>
    public string? ExportSoundsDir;
    public bool StartsMatch;
    // Multiplayer (command line)
    /// <summary>Run a headless dedicated server.</summary>
    public bool Server;
    public int Port = LanDiscovery.DefaultGamePort;
    public int FillTo = 6;
    /// <summary>Join this server at once ("ip:port").</summary>
    public string? Connect;
    /// <summary>Dev: mark ready in the lobby by itself (network tests).</summary>
    public bool AutoReady;
    /// <summary>Dev: team to join in the lobby.</summary>
    public Team Team;
    public PlayerLook Look;
    /// <summary>Host a server at once (with the saved name, port and bot fill).</summary>
    public bool HostFromCli;

    public static GameArgs FromSettings(Settings s) => new()
    {
        Name = s.Name, Bots = s.Bots, Locale = s.Locale, VolumetricFog = s.VolumetricFog, TreeDensity = s.TreeDensity,
        RandomSeed = s.RandomSeed, Seed = s.RandomSeed ? NewSeed() : s.Seed, Style = s.Style, BotSkill = s.BotSkill, Look = s.Look,
    };

    public static ulong NewSeed() => (ulong)Random.Shared.Next(1, 1_000_000);

    public GameArgs Copy() => (GameArgs)MemberwiseClone();

    public static GameArgs Parse(string[] a, Settings defaults)
    {
        var g = FromSettings(defaults);
        g.RandomSeed = false;
        g.Seed = 2024;
        for (int i = 0; i < a.Length; i++)
        {
            string Next() => i + 1 < a.Length ? a[++i] : "";
            switch (a[i])
            {
                case "--seed": g.Seed = ulong.Parse(Next()); g.StartsMatch = true; break;
                case "--bots": g.Bots = Math.Clamp(int.Parse(Next()), 1, 9); g.StartsMatch = true; break;
                case "--name": g.Name = Next(); g.StartsMatch = true; break;
                case "--play": g.StartsMatch = true; break;
                case "--map": if (MapStyle.TryParseBiome(Next(), out var biome)) g.Style = g.Style with { Biome = biome }; break;
                case "--difficulty": if (Enum.TryParse<BotSkill>(Next(), true, out var skill) && Enum.IsDefined(skill)) g.BotSkill = skill; break;
                case "--time": if (MapStyle.TryParseTime(Next(), out var time)) g.Style = g.Style with { Time = time }; break;
                case "--lang": g.Locale = Next(); break;
                case "--no-volumetric": g.VolumetricFog = false; break;
                case "--trees": g.TreeDensity = Math.Clamp(float.Parse(Next(), System.Globalization.CultureInfo.InvariantCulture), 0f, 4f); break;
                case "--screenshots": g.ScreenshotDir = Next(); g.StartsMatch = true; break;
                case "--preview": g.PreviewDir = Next(); g.StartsMatch = true; break;
                case "--ui-shots": g.UiShotsDir = Next(); break;
                case "--export-sounds": g.ExportSoundsDir = Next(); break;
                case "--server": g.Server = true; break;
                case "--port": g.Port = Math.Clamp(int.Parse(Next()), 1024, 65535); break;
                case "--fill": g.FillTo = Math.Clamp(int.Parse(Next()), 2, Balance.MaxPlayers); break;
                case "--connect": g.Connect = Next(); break;
                case "--team": if (Enum.TryParse<Team>(Next(), true, out var team) && Enum.IsDefined(team)) g.Team = team; break;
                case "--ready": g.AutoReady = true; break;
                case "--host": g.HostFromCli = true; break;
            }
        }
        return g;
    }
}

public partial class Main : Node3D
{
    public int LocalId { get; private set; }
    /// <summary>Networked match: the client session whose replica this match shows. Null offline.</summary>
    private ClientSession? _online;
    public bool Online => _online != null;

    public GameArgs Args { get; private set; } = null!;
    public MatchHost Host { get; private set; } = null!;
    public Battlefield Field { get; private set; } = null!;
    public CameraRig Cam { get; private set; } = null!;
    public AimController Aim { get; private set; } = null!;
    public Hud Hud { get; private set; } = null!;
    public TacticalMap Map { get; private set; } = null!;
    public ShopPanel Shop { get; private set; } = null!;
    public TerrainRenderer Terrain { get; private set; } = null!;
    public NightEnvironment Night { get; private set; } = null!;

    private bool _rotating;
    private OnFootWalker _foot = null!;
    /// <summary>The player left the gun and walks around the castle.</summary>
    public bool OnFoot => _foot.Active;
    public OnFootWalker Walker => _foot;
    private int _loggedAt;

    private const double EndScreenDelay = 2.5;
    private double _overFor;
    private App _app = null!;
    private PauseMenu _pause = null!;
    private EndScreen? _end;
    /// <summary>Online only.</summary>
    private ChatBox? _chat;
    private bool Typing => _chat is { Typing: true };

    /// <summary>A match with the local player and bots. The match logic lives in <see cref="MatchHost"/>.</summary>
    /// <remarks>
    /// The match must be Pausable explicitly: <see cref="App"/> runs with ProcessMode Always (network, menus), and
    /// an inherited Always would keep the battle running under the pause menu.
    /// </remarks>
    public static Main Create(GameArgs args, App app) =>
        new() { Name = "Match", Args = args, _app = app, ProcessMode = ProcessModeEnum.Pausable };

    /// <summary>A networked match: shows the client's replica; the server decides everything.</summary>
    public static Main CreateOnline(GameArgs args, App app, ClientSession client) =>
        new() { Name = "Match", Args = args, _app = app, _online = client, LocalId = client.LocalId, ProcessMode = ProcessModeEnum.Pausable };

    public override void _Ready()
    {

        if (_online?.Match is { } replica) Host = MatchHost.Wrap(replica);
        else
        {
            var slots = new List<PlayerSlot> { new(Args.Name, false, Look: Args.Look) };
            string[] botNames = { "Ворон", "Сокіл", "Беркут", "Яструб", "Пугач", "Шуліка", "Лунь", "Кречет", "Орлан" };
            for (int i = 0; i < Args.Bots; i++) slots.Add(new PlayerSlot(botNames[i], true));
            Host = MatchHost.Create(Args.Seed, slots, Args.Style, Args.BotSkill);
        }
        AddChild(Host);
        var match = Host.Match;

        Night = NightEnvironment.Create(Args.VolumetricFog, match.Map.Style);
        AddChild(Night);
        var t0 = Time.GetTicksMsec();
        Terrain = TerrainRenderer.Create(match.Map);
        AddChild(Terrain);
        AddChild(Vegetation.Create(match.Map, Terrain, Args.TreeDensity));
        GD.Print($"World built in {Time.GetTicksMsec() - t0} ms");

        Field = Battlefield.Create(match, LocalId);
        AddChild(Field);

        Aim = AimController.Create(Host, LocalId);
        AddChild(Aim);
        // Start facing the middle of the map
        Aim.AimAt(new Vec2(0, 0));
        Aim.Distance = 700;

        Cam = new CameraRig
        {
            Name = "Camera",
            Field = Field,
            WeaponPose = () =>
            {
                var p = match.SpotOf(match.Player(LocalId)).Position.ToGd();
                return (p, (float)Aim.Azimuth);
            },
        };
        AddChild(Cam);
        Cam.MakeCurrent();
        Field.Camera = Cam;

        _foot = OnFootWalker.Create(Battlefield.ColorOf(match, match.Player(LocalId)), match.Player(LocalId).Look);
        _foot.BaseOrigin = () => Field.BaseOf(LocalId).GlobalPosition;
        _foot.InputBlocked = () => Shop.Visible || Map.Visible || _end != null || Typing || _pause.Visible;
        AddChild(_foot);

        var ui = new CanvasLayer { Name = "UI" };
        AddChild(ui);
        Hud = Hud.Create(Host, LocalId, Aim, Cam);
        ui.AddChild(Hud);
        Map = TacticalMap.Create(Host, LocalId, Aim);
        ui.AddChild(Map);
        Shop = ShopPanel.Create(Host, LocalId);
        ui.AddChild(Shop);
        if (_online != null)
        {
            _chat = ChatBox.Create(_online, inMatch: true);
            ui.AddChild(_chat);
            Hud.ShowChatHint();
        }
        _pause = PauseMenu.Create(_app, Online);
        _pause.SettingsChanged += lang => { if (lang) Callable.From(_pause.Relabel).CallDeferred(); };
        ui.AddChild(_pause);

        var audio = Audio.MatchAudio.Create(match, Field, LocalId);
        AddChild(audio);

        Host.EventRaised += e =>
        {
            Field.OnEvent(e);
            audio.OnEvent(e);
            Hud.OnEvent(e);
            Map.OnEvent(e);
        };

        if (Args.ScreenshotDir != null)
        {
            Host.AutoRun = false;
            AddChild(new ScreenshotDirector(this, Args.ScreenshotDir));
        }
    }

    public override void _Process(double delta)
    {
        if (Online && _app.Cli.AutoReady && (int)(Host.Match.Time / 10) != _loggedAt)
        {
            _loggedAt = (int)(Host.Match.Time / 10);
            var m = Host.Match;
            GD.Print($"[net-test] t={m.Time:0} me={m.Player(LocalId).Name} shells={m.Shells.Count} " +
                     string.Join(" ", m.Players.Select(p => $"{p.Name}[{p.Team}]:{p.Hp:0}hp/{p.Kills}k/{p.Coins:0}c")));
        }
        var me = Host.Match.Player(LocalId);
        // Own weapon follows the aim live
        Field.BaseOf(LocalId).Weapon.SetAim((float)Aim.Azimuth, Aim.Pitch);

        if (Host.Match.IsOver && Args.ScreenshotDir == null)
        {
            _overFor += delta;
            // A short beat to watch the last explosion before the results come up
            if (_end == null && _overFor > EndScreenDelay) ShowEndScreen();
        }

        if (OnFoot)
        {
            if (!me.Alive || _end != null) SetOnFoot(false);
            else
            {
                var (from, at) = _foot.CameraPose();
                Cam.SetFree(from, at);
            }
        }

        Hud.ScoreboardVisible = Input.IsKeyPressed(Key.Tab);
        // Online the battle goes on behind the pause menu, so the keys must not move the gun there.
        if (Args.ScreenshotDir != null || Shop.Visible || _end != null || OnFoot || Typing || _pause.Visible) return;
        float dt = (float)delta;
        float fast = Input.IsKeyPressed(Key.Shift) ? 4f : 1f;
        if (Input.IsKeyPressed(Key.A)) Aim.Azimuth -= dt * 0.35 * fast;
        if (Input.IsKeyPressed(Key.D)) Aim.Azimuth += dt * 0.35 * fast;
        if (Input.IsKeyPressed(Key.W)) Aim.Distance += dt * 120 * fast;
        if (Input.IsKeyPressed(Key.S)) Aim.Distance -= dt * 120 * fast;
        _ = me;
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (Args.ScreenshotDir != null || _end != null) return;
        if (e is InputEventKey { Pressed: true, Echo: false } k)
        {
            switch (k.Keycode)
            {
                case Key.Enter or Key.KpEnter when _chat != null:
                    _chat.Open(teamOnly: !k.ShiftPressed && Host.Match.Player(LocalId).Team != Team.None);
                    GetViewport().SetInputAsHandled();
                    break;
                case Key.F: SetOnFoot(!OnFoot); break;
                case Key.Space when !OnFoot: Fire(); break;
                case Key.M:
                    Map.Visible = !Map.Visible;
                    if (Map.Visible) Map.CenterOnMe();
                    break;
                case Key.B: Shop.Toggle(); break;
                case Key.G: Host.Match.SetCrewHold(LocalId, !Host.Match.Player(LocalId).CrewHold); break;
                case Key.C when !OnFoot: Cam.Mode = Cam.Mode == CameraMode.Shell ? CameraMode.Weapon : CameraMode.Shell; break;
                case Key.Key1: Host.Match.EquipWeapon(LocalId, WeaponId.Mortar82); break;
                case Key.Key2: Host.Match.EquipWeapon(LocalId, WeaponId.Mortar120); break;
                case Key.Key3: Host.Match.EquipWeapon(LocalId, WeaponId.Howitzer152); break;
                case Key.Key4: Host.Match.EquipWeapon(LocalId, WeaponId.RocketLauncher); break;
                case Key.Escape:
                    if (Map.Visible || Shop.Visible) { Map.Visible = false; Shop.Visible = false; }
                    else if (_end == null) _pause.Open();
                    break;
                case Key.F12: SaveScreenshot($"user://screenshot_{Time.GetUnixTimeFromSystem():0}.png"); break;
            }
        }
        else if (e is InputEventMouseButton mb)
        {
            if (mb.ButtonIndex == MouseButton.Right) _rotating = mb.Pressed;
            else if (OnFoot)
            {
                if (mb.ButtonIndex == MouseButton.WheelUp) _foot.Distance = Mathf.Max(2.2f, _foot.Distance - 0.5f);
                else if (mb.ButtonIndex == MouseButton.WheelDown) _foot.Distance = Mathf.Min(12f, _foot.Distance + 0.5f);
            }
            else if (mb.ButtonIndex == MouseButton.Left && mb.Pressed && !Map.Visible && !Shop.Visible) Fire();
            else if (mb.ButtonIndex == MouseButton.WheelUp) Aim.Distance += Input.IsKeyPressed(Key.Shift) ? 100 : 20;
            else if (mb.ButtonIndex == MouseButton.WheelDown) Aim.Distance -= Input.IsKeyPressed(Key.Shift) ? 100 : 20;
        }
        else if (e is InputEventMouseMotion mm && _rotating)
        {
            float sens = _app.Settings.MouseSensitivity;
            if (OnFoot)
            {
                _foot.Look(mm.Relative, sens);
                return;
            }
            Aim.Azimuth += mm.Relative.X * 0.0025 * sens;
            Cam.LookPitch = Mathf.Clamp(Cam.LookPitch - mm.Relative.Y * 0.003f * sens, -0.6f, 0.9f);
        }
    }

    /// <summary>Leave the gun as a person walking around the castle, or go back to it.</summary>
    public void SetOnFoot(bool on)
    {
        if (on == OnFoot) return;
        if (on && !Host.Match.Player(LocalId).Alive) return;
        Field.LocalOnFoot = on;
        Hud.SetOnFoot(on);
        if (on)
        {
            _foot.Enter((float)Aim.Azimuth);
        }
        else
        {
            _foot.Leave();
            Cam.Mode = CameraMode.Weapon;
        }
    }

    public void ShowEndScreen()
    {
        if (_end != null) return;
        Map.Visible = false;
        Shop.Visible = false;
        Hud.Visible = false;
        _end = EndScreen.Create(Host.Match, LocalId, _app, Args, Online);
        _pause.GetParent().AddChild(_end);
    }

    /// <summary>Dev (menu screenshots): open the pause menu.</summary>
    public PauseMenu Pause => _pause;

    private void Fire()
    {
        var r = Aim.Fire();
        if (r == FireResult.Ok && Host.Match.Player(LocalId).Weapon == WeaponId.RocketLauncher)
            Cam.Shake(0.3f);
        else if (r is FireResult.Reloading or FireResult.OutOfRange or FireResult.TooClose)
            Audio.Sfx.Ui(Audio.SoundBank.DryClick, -6);
    }

    public void SaveScreenshot(string path)
    {
        var img = GetViewport().GetTexture().GetImage();
        img.SavePng(path);
        GD.Print($"Saved {ProjectSettings.GlobalizePath(path)}");
    }
}
