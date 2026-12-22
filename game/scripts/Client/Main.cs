using System;
using System.Collections.Generic;
using System.Linq;
using Artillery.Core;
using Godot;
using NightArtillery.Server;
using static NightArtillery.Client.Localization;

namespace NightArtillery.Client;

/// <summary>Which match of bots, whose eyes, from which tick and for how long.</summary>
public sealed record SiegeFilm(ulong Seed, int Fighter, int From, double Seconds);

/// <summary>
/// Match setup. Defaults come from the saved <see cref="Settings"/>; the command line overrides them:
/// -- --seed 42 --bots 5 --name Vlad --map desert|forest|mountains --time day|night
/// --difficulty recruit|easy|normal|hard|veteran --lang en --no-volumetric --trees 0.5
/// --siege defence|attack (first person) --siege-map palace|monastery|kasbah|stronghold|town --mode battle|waves --play --screenshots DIR --preview DIR.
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
    public GameMode Mode;
    public string Name = "Vlad";
    public string Locale = "uk";
    public GraphicsOptions Graphics = GraphicsOptions.Preset(GraphicsQuality.High);
    /// <summary>Dev and players: run the fixed benchmark, write the result to this file and quit.</summary>
    public string? BenchmarkFile;
    public string? ScreenshotDir;
    /// <summary>Only this part of the screenshot tour ("squads").</summary>
    public string? ShotsOnly;
    public string? PreviewDir;
    /// <summary>Dev: render the menus to PNG files and quit.</summary>
    public string? UiShotsDir;
    /// <summary>Dev: write every synthesized sound to a WAV file and quit.</summary>
    public string? ExportSoundsDir;
    public bool StartsMatch;
    /// <summary>Start the first-person siege on this side at once.</summary>
    public SiegeSide? Siege;
    /// <summary>Which map of the siege; null = as in the settings.</summary>
    public SiegeMapId? SiegeMap;
    /// <summary>Dev: render the siege castle to PNG files and quit.</summary>
    public string? SiegeShotsDir;
    /// <summary>Dev: watch a siege of bots only through the eyes of one of them, then quit. For --write-movie.</summary>
    public SiegeFilm? Film;
    // Multiplayer (command line)
    /// <summary>Run a headless dedicated server.</summary>
    public bool Server;
    public string? PublicAddress;
    public int Port = LanDiscovery.DefaultGamePort;
    public int FillTo = 6;
    /// <summary>Password of the server being run or joined.</summary>
    public string Password = "";
    /// <summary>Join this server at once ("ip:port").</summary>
    public string? Connect;
    /// <summary>Dev: mark ready in the lobby by itself (network tests).</summary>
    public bool AutoReady;
    /// <summary>Dev: side and group to join in the lobby of a siege, D1–D4 or A1–A4.</summary>
    public (SiegeSide Side, int Group)? Group;
    /// <summary>Dev: a tone in place of the microphone.</summary>
    public bool Tone;
    /// <summary>Dev: join this player's gun crew in the lobby.</summary>
    public string? Crew;
    /// <summary>Dev: team to join in the lobby.</summary>
    public Team Team;
    public PlayerLook Look;
    /// <summary>Host a server at once (with the saved name, port and bot fill).</summary>
    public bool HostFromCli;

    public static GameArgs FromSettings(Settings s) => new()
    {
        Name = s.Name, Bots = s.Bots, Locale = s.Locale, Graphics = s.Graphics,
        RandomSeed = s.RandomSeed, Seed = s.RandomSeed ? NewSeed() : s.Seed, Style = s.Style, BotSkill = s.BotSkill, Mode = s.Mode == GameMode.Siege ? GameMode.Battle : s.Mode, Look = s.Look,
    };

    public static ulong NewSeed() => (ulong)Random.Shared.Next(1, 1_000_000);

    public GameArgs Copy() => (GameArgs)MemberwiseClone();

    public static GameArgs Parse(string[] a, Settings defaults)
    {
        var g = FromSettings(defaults);
        g.RandomSeed = false;
        g.Seed = 2024;
        g.Mode = GameMode.Battle;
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
                case "--mode": if (Enum.TryParse<GameMode>(Next(), true, out var mode) && Enum.IsDefined(mode)) g.Mode = mode; break;
                case "--crew": g.Crew = Next(); break;
                case "--time": if (MapStyle.TryParseTime(Next(), out var time)) g.Style = g.Style with { Time = time }; break;
                case "--lang": g.Locale = Next(); break;
                case "--no-volumetric": g.Graphics = g.Graphics with { Fog = false }; break;
                case "--trees": g.Graphics = g.Graphics with { Trees = Math.Clamp(float.Parse(Next(), System.Globalization.CultureInfo.InvariantCulture), 0f, 4f) }; break;
                case "--quality": if (Enum.TryParse<GraphicsQuality>(Next(), true, out var q) && Enum.IsDefined(q)) g.Graphics = GraphicsOptions.Preset(q) with { Fog = g.Graphics.Fog, Trees = g.Graphics.Trees }; break;
                case "--benchmark":
                    g.BenchmarkFile = i + 1 < a.Length && !a[i + 1].StartsWith("--") ? Next() : "user://benchmark.txt";
                    (g.StartsMatch, g.Seed, g.Bots, g.Mode, g.BotSkill) = (true, 2024, 9, GameMode.Battle, BotSkill.Normal);
                    break;
                case "--screenshots": g.ScreenshotDir = Next(); g.StartsMatch = true; break;
                case "--shots": g.ShotsOnly = Next(); break;
                case "--preview": g.PreviewDir = Next(); g.StartsMatch = true; break;
                case "--ui-shots": g.UiShotsDir = Next(); break;
                case "--export-sounds": g.ExportSoundsDir = Next(); break;
                case "--siege": if (Enum.TryParse<SiegeSide>(Next(), true, out var side) && Enum.IsDefined(side)) g.Siege = side; break;
                case "--siege-map": if (Enum.TryParse<SiegeMapId>(Next(), true, out var castle) && Enum.IsDefined(castle)) g.SiegeMap = castle; break;
                case "--siege-film": // SEED:FIGHTER:FIRST TICK:SECONDS
                    var film = Array.ConvertAll(Next().Split(':'), int.Parse);
                    (g.Film, g.Siege) = (new SiegeFilm((ulong)film[0], film[1], film[2], film[3]), SiegeSide.Attack);
                    break;
                case "--siege-shots": g.SiegeShotsDir = Next(); g.Siege ??= SiegeSide.Defence; break;
                case "--server": g.Server = true; break;
                case "--public": g.PublicAddress = Next(); break;
                case "--port": g.Port = Math.Clamp(int.Parse(Next()), 1024, 65535); break;
                case "--fill": g.FillTo = Math.Clamp(int.Parse(Next()), 2, Balance.MaxPlayers); break;
                case "--password": g.Password = Next(); break;
                case "--connect": g.Connect = Next(); break;
                case "--team": if (Enum.TryParse<Team>(Next(), true, out var team) && Enum.IsDefined(team)) g.Team = team; break;
                case "--group": if (Next() is { Length: 2 } place && place[1] is >= '1' and <= '4') g.Group = (place[0] == 'A' ? SiegeSide.Attack : SiegeSide.Defence, place[1] - '1'); break;
                case "--tone": g.Tone = true; break;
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
            if (Args.Mode == GameMode.Waves) slots = Waves.Slots(slots, ServerSession.BotNames);
            else slots.AddRange(ServerSession.BotNames.Take(Args.Bots).Select(n => new PlayerSlot(n, true)));
            Host = MatchHost.Create(Args.Seed, slots, Args.Style, Args.BotSkill, Args.Mode);
        }
        AddChild(Host);
        var match = Host.Match;

        Night = NightEnvironment.Create(Args.Graphics.Fog, match.Map.Style);
        AddChild(Night);
        var t0 = Time.GetTicksMsec();
        Terrain = TerrainRenderer.Create(match.Map);
        AddChild(Terrain);
        AddChild(Vegetation.Create(match.Map, Terrain, Args.Graphics.Trees));
        AddChild(Bunkers.Create(match.Map, Terrain.Ground));
        GD.Print($"World built in {Time.GetTicksMsec() - t0} ms");

        Field = Battlefield.Create(match, LocalId);
        Field.Ground = Terrain;
        CastleWalk.Ruins = Field.BaseOf(LocalId).Ruins;
        Field.SyncBases();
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

        // At a shared gun the castle carries the commander's name and figure; on foot this is me
        var look = _online == null ? match.Player(LocalId).Look : _app.Settings.Look;
        string nick = _online?.Crew is { } c && c.Mates[c.You].Name.Length > 0 ? c.Mates[c.You].Name : match.Player(LocalId).Name;
        _foot = OnFootWalker.Create(Battlefield.ColorOf(match, match.Player(LocalId)), look);
        _foot.BaseOrigin = () => Field.BaseOf(LocalId).GlobalPosition;
        _foot.InputBlocked = () => Shop.Visible || Map.Visible || _end != null || Typing || _pause.Visible || _photo != null;
        _foot.AddNameTag(nick, Battlefield.ColorOf(match, match.Player(LocalId)));
        AddChild(_foot);

        var ui = _ui = new CanvasLayer { Name = "UI" };
        AddChild(ui);
        Hud = Hud.Create(Host, LocalId, Aim, Cam, _online);
        ui.AddChild(Hud);
        Map = TacticalMap.Create(Host, LocalId, Aim);
        Map.CanAim = () => Serves(Station.Gunner);
        ui.AddChild(Map);
        _minimap = TacticalMap.Create(Host, LocalId, Aim, mini: true);
        ui.AddChild(_minimap);
        Shop = ShopPanel.Create(Host, LocalId);
        ui.AddChild(Shop);
        Shop.SquadWanted = kind =>
        {
            Shop.Visible = false;
            Map.Pick = kind;
            Map.Visible = true;
            Map.ShowAll();
        };
        Map.Picked = (kind, spot) =>
        {
            var r = match.HireSquad(LocalId, kind, spot);
            Audio.Sfx.Ui(r == HireResult.Ok ? Audio.SoundBank.UiBuy : Audio.SoundBank.UiDeny, r == HireResult.Ok ? -3 : -6);
            Hud.AddFeed(r == HireResult.Ok ? T("squad.sent", T(Balance.Squad(kind).Key)) : T($"squad.refused.{(int)r}"), r == HireResult.Ok ? UiStyle.Good : UiStyle.Dim);
        };
        if (_online != null)
        {
            _chat = ChatBox.Create(_online, inMatch: true);
            ui.AddChild(_chat);
            Hud.ShowChatHint();
            Map.MarkPlaced = p => _online.Send(new MarkMsg("", p.X, p.Z));
            _online.Marked += OnMark;
            _online.Walked += OnWalker;
        }
        if (Args.ScreenshotDir == null && Args.BenchmarkFile == null && !_app.Cli.AutoReady && !_app.Settings.TutorialDone && _online is not { Crew.Mates.Length: > 1 })
        {
            _tutorial = Tutorial.Create(this, () =>
            {
                _tutorial = null;
                _app.Settings.TutorialDone = true;
                _app.Settings.Save();
            });
            ui.AddChild(_tutorial);
        }
        _pause = PauseMenu.Create(_app, Online);
        _pause.SettingsChanged += _ => Hud.SetOnFoot(OnFoot); // keys in the hints
        _pause.SettingsChanged += lang => { if (lang) Callable.From(_pause.Relabel).CallDeferred(); };
        ui.AddChild(_pause);

        var audio = Audio.MatchAudio.Create(match, Field, LocalId);
        AddChild(audio);

        // Screenshot runs are bots playing: they must not earn the player anything
        _achievements = _app.Scripted || Args.BenchmarkFile != null ? null : new Achievements(_app.Settings.Achievements);

        Host.EventRaised += e =>
        {
            if (_achievements?.Feed(e, Host.Match, LocalId) is { Count: > 0 } unlocked)
            {
                foreach (var a in unlocked) Hud.ShowAchievement(a);
                _app.Settings.Save();
            }
            Field.OnEvent(e);
            audio.OnEvent(e);
            Hud.OnEvent(e);
            Map.OnEvent(e);
            _minimap.OnEvent(e);
            _tutorial?.OnEvent(e);
            if (e is BaseMoved b && b.PlayerId == LocalId) Aim.AimAt(new Vec2(0, 0));
        };

        Client.Graphics.Apply(this, Args.BenchmarkFile != null || Args.ScreenshotDir != null ? Args.Graphics : _app.Settings.Graphics);
        ui.AddChild(FpsCounter.Create(() => Args.BenchmarkFile != null || _app.Settings.ShowFps));
        if (Args.BenchmarkFile != null) AddChild(Benchmark.Create(this, Args.BenchmarkFile, Args.Graphics));
        if (Args.ScreenshotDir != null)
        {
            Host.AutoRun = false;
            AddChild(new ScreenshotDirector(this, Args.ScreenshotDir));
        }
    }

    private Tutorial? _tutorial;
    private Achievements? _achievements;
    private double _moveAskedAt = double.NegativeInfinity, _lastLoad = double.NegativeInfinity, _aimSentAt;
    private AimMsg? _crewAim, _sentAim;

    /// <summary>May this person do the post's work? Offline everything is theirs.</summary>
    private bool Serves(Station s) => _online?.Serves(s) ?? true;

    private void OnMark(MarkMsg k)
    {
        Map.AddMark(k);
        _minimap.AddMark(k);
        Hud.AddFeed(T("crew.mark", k.From), UiStyle.Good);
        Audio.Sfx.Ui(Audio.SoundBank.UiHover, -2);
    }

    public override void _ExitTree()
    {
        if (_online != null)
        {
            _online.Marked -= OnMark;
            _online.Walked -= OnWalker;
        }
        if (_achievements != null) _app.Settings.Save(); // counters short of their goal
        Input.MouseMode = Input.MouseModeEnum.Visible;
    }

    private TacticalMap _minimap = null!;
    private CanvasLayer _ui = null!;
    private PhotoCamera? _photo;
    private readonly Dictionary<string, RemoteWalker> _walkers = new();
    private double _walkSentAt;
    private bool _walkSent;

    private void OnWalker(WalkerMsg w)
    {
        if (!w.Out)
        {
            if (_walkers.Remove(w.Name, out var gone)) gone.QueueFree();
            return;
        }
        if (w.PlayerId < 0 || w.PlayerId >= Host.Match.Players.Count) return;
        if (!_walkers.TryGetValue(w.Name, out var man))
        {
            var owner = Host.Match.Player(w.PlayerId);
            _walkers[w.Name] = man = RemoteWalker.Create(w.Name, w.PlayerId, Battlefield.ColorOf(Host.Match, owner), w.Look);
            AddChild(man);
        }
        man.Hear(Field.BaseOf(w.PlayerId).GlobalPosition + new Vector3((float)w.X, (float)w.Floor + 0.06f, (float)w.Z), (float)w.Yaw, w.Carrying);
    }

    /// <summary>Tells my side where I walk (ten times a second) and once that I am back; forgets those gone quiet.</summary>
    private void ShareWalk()
    {
        foreach (var (name, man) in _walkers.Where(x => x.Value.Silent > 2).ToList())
        {
            _walkers.Remove(name);
            man.QueueFree();
        }
        double now = Time.GetTicksMsec() / 1000.0;
        if (_online == null || (OnFoot ? now - _walkSentAt < 0.1 : !_walkSent)) return;
        _walkSentAt = now;
        _walkSent = OnFoot;
        var s = _foot.Stance;
        _online.Send(new WalkerMsg("", LocalId, default, s.X, s.Z, s.Floor, s.Facing, OnFoot, _foot.Carrying));
    }

    /// <summary>Crewmates see where the gunner points the gun; whoever moved it last is right.</summary>
    private void ShareAim()
    {
        if (_online == null || _online.Crew.Mates.Length < 2) return;
        if (_online.CrewAim is { } got && !ReferenceEquals(got, _crewAim))
        {
            _crewAim = got;
            (Aim.Azimuth, Aim.Distance) = (got.Azimuth, got.Distance);
            _sentAim = got;
            return;
        }
        double now = Time.GetTicksMsec() / 1000.0;
        if (!Serves(Station.Gunner) || now - _aimSentAt < 0.1) return;
        var mine = new AimMsg(Aim.Azimuth, Aim.Distance);
        if (mine == _sentAim) return;
        _aimSentAt = now;
        _sentAim = mine;
        _online.Send(mine);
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
        if (_photo != null && _end != null) _photo.Close();
        CaptureMouse(_photo != null || (OnFoot && !Shop.Visible && !Map.Visible && !Typing && !_pause.Visible && _end == null));
        var me = Host.Match.Player(LocalId);
        int away = _walkers.Values.Count(w => w.PlayerId == LocalId);
        Field.LocalMen = Math.Max(0, (OnFoot ? 0 : 1) + (_online?.Crew.Mates.Length ?? 1) - 1 - away);
        ShareAim();
        ShareWalk();
        _minimap.Side = _app.Settings.MinimapSize;
        _minimap.Visible = _minimap.Side > 0 && !Map.Visible && !Shop.Visible && _end == null;
        Hud.FeedBelow = _minimap.Visible ? _minimap.Side : 0;
        // Own gun turns to the aim when the gunner is at the wheels, and fast once it is ready to fire
        var own = Field.BaseOf(LocalId);
        if (own.Crew.AtWheels) own.Weapon.Follow((float)Aim.Azimuth, Aim.Pitch, me.ReloadProgress >= 1 ? 12 : 6, (float)delta);

        if (Host.Match.IsOver && Args.ScreenshotDir == null)
        {
            _overFor += delta;
            // A short beat to watch the last explosion before the results come up
            if (_end == null && _overFor > EndScreenDelay) ShowEndScreen();
        }

        _foot.Carrying = me.Carrying;
        Hud.Prompt = !OnFoot || !me.Alive ? "" : me.Carrying ? T(_foot.AtGun ? "depot.place" : "depot.carry")
            : _foot.AtDepot ? T("depot.take") : me.Rounds < me.MaxRounds ? T("depot.go") : "";
        if (OnFoot)
        {
            if (!me.Alive || _end != null) SetOnFoot(false);
            else
            {
                var (from, at) = _foot.CameraPose();
                Cam.SetFree(from, at);
            }
        }

        Hud.ScoreboardVisible = Controls.Down(Act.Players);
        // Online the battle goes on behind the pause menu, so the keys must not move the gun there.
        if (Args.ScreenshotDir != null || Shop.Visible || _end != null || OnFoot || Typing || _pause.Visible || _photo != null || !Serves(Station.Gunner)) return;
        float dt = (float)delta;
        float fast = Controls.Down(Act.Fast) ? 4f : 1f;
        if (Controls.Down(Act.Left)) Aim.Azimuth -= dt * 0.35 * fast;
        if (Controls.Down(Act.Right)) Aim.Azimuth += dt * 0.35 * fast;
        if (Controls.Down(Act.Forward)) Aim.Distance += dt * 120 * fast;
        if (Controls.Down(Act.Back)) Aim.Distance -= dt * 120 * fast;
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (Args.ScreenshotDir != null || _end != null) return;
        if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape })
        {
            if (Map.Visible || Shop.Visible) { Map.Visible = false; Map.Pick = null; Shop.Visible = false; }
            else if (_end == null)
            {
                CaptureMouse(false); // the battle stops under the pause menu, so _Process won't do it
                _pause.Open();
            }
        }
        else if (Controls.Pressed(e, ActGroup.Gun) is { } act)
        {
            switch (act)
            {
                case Act.Chat when _chat != null:
                    _chat.Open(teamOnly: e is InputEventWithModifiers { ShiftPressed: false } && (Host.Match.Player(LocalId).Team != Team.None || _online!.Crew.Mates.Length > 1));
                    GetViewport().SetInputAsHandled();
                    break;
                case Act.OnFoot: SetOnFoot(!OnFoot); break;
                case Act.Restock: Host.Match.Restock(LocalId); break;
                case Act.Fire when !OnFoot: Fire(); break;
                case Act.Map:
                    Map.Visible = !Map.Visible;
                    Map.Pick = null;
                    if (Map.Visible) Map.ShowAll();
                    break;
                case Act.Shop:
                    Map.Pick = null;
                    Shop.Toggle();
                    break;
                case Act.Load when OnFoot: UseCrate(); break;
                case Act.Load: LoadStep(); break;
                case Act.Cover: Host.Match.SetCover(LocalId, !Host.Match.Player(LocalId).InCover); break;
                case Act.Douse when Host.Match.Player(LocalId).Fire > 0:
                    Host.Match.Douse(LocalId);
                    Audio.Sfx.Ui(Audio.SoundBank.Splash, -5, 0.9f + 0.2f * Random.Shared.NextSingle());
                    break;
                case Act.Move: MoveBase(); break;
                case Act.Post when _online is { } o && o.Crew.Mates.Length > 1:
                    o.Send(new SetStation((Station)(((int)o.Station + 1) % 3)));
                    break;
                case Act.HighView when !OnFoot: Cam.High = !Cam.High; break;
                case Act.SkipHints when _tutorial != null: _tutorial.Finish(); break;
                case Act.HoldCrew: Host.Match.SetCrewHold(LocalId, !Host.Match.Player(LocalId).CrewHold); break;
                case Act.ShellCam when !OnFoot: Cam.Mode = Cam.Mode == CameraMode.Shell ? CameraMode.Weapon : CameraMode.Shell; break;
                case Act.Gun1: Host.Match.EquipWeapon(LocalId, WeaponId.Mortar82); break;
                case Act.Gun2: Host.Match.EquipWeapon(LocalId, WeaponId.Mortar120); break;
                case Act.Gun3: Host.Match.EquipWeapon(LocalId, WeaponId.Howitzer152); break;
                case Act.Gun4: Host.Match.EquipWeapon(LocalId, WeaponId.RocketLauncher); break;
                case Act.Photo when !_pause.Visible && !Typing:
                    _photo = PhotoCamera.Create(_ui, GetViewport().GetCamera3D(), pauses: _online == null, () => _photo = null);
                    AddChild(_photo); // last child, so it sees input before the match does
                    break;
                case Act.Screenshot: SaveScreenshot($"user://screenshot_{Time.GetUnixTimeFromSystem():0}.png"); break;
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
            else if (!Serves(Station.Gunner)) return;
            else if (mb.ButtonIndex == MouseButton.WheelUp) Aim.Distance += Controls.Down(Act.Fast) ? 100 : 20;
            else if (mb.ButtonIndex == MouseButton.WheelDown) Aim.Distance -= Controls.Down(Act.Fast) ? 100 : 20;
        }
        else if (e is InputEventMouseMotion mm && _rotating)
        {
            float sens = _app.Settings.MouseSensitivity;
            if (OnFoot) return; // _Input turns the camera
            if (Serves(Station.Gunner)) Aim.Azimuth += mm.Relative.X * 0.0025 * sens;
            Cam.LookPitch = Mathf.Clamp(Cam.LookPitch - mm.Relative.Y * 0.003f * sens, -0.6f, 0.9f);
        }
    }

    /// <summary>On foot the cursor is hidden and the mouse turns the camera, no button needed.</summary>
    private void CaptureMouse(bool on)
    {
        var mode = on && Args.ScreenshotDir == null ? Input.MouseModeEnum.Captured : Input.MouseModeEnum.Visible;
        if (Input.MouseMode != mode) Input.MouseMode = mode;
    }

    // Before the HUD, which would swallow motion over the middle of the screen
    public override void _Input(InputEvent e)
    {
        if (e is InputEventMouseMotion mm && OnFoot && Input.MouseMode == Input.MouseModeEnum.Captured)
            _foot.Look(mm.Relative, _app.Settings.MouseSensitivity);
    }

    /// <summary>Leave the gun as a person walking around the castle, or go back to it.</summary>
    public void SetOnFoot(bool on)
    {
        if (on == OnFoot) return;
        if (on && !Host.Match.Player(LocalId).Alive) return;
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
        if (!Serves(Station.Gunner))
        {
            Hud.AddFeed(T("crew.not_gunner"), UiStyle.Dim);
            return;
        }
        if (Aim.Fire() is FireResult.Reloading or FireResult.OutOfRange or FireResult.TooClose or FireResult.Busy or FireResult.NoAmmo)
            Audio.Sfx.Ui(Audio.SoundBank.DryClick, -6);
    }

    /// <summary>On foot: take a crate in the depot, put it down at the gun.</summary>
    private void UseCrate()
    {
        var m = Host.Match;
        bool carrying = m.Player(LocalId).Carrying;
        if (!(carrying ? _foot.AtGun : _foot.AtDepot)) return;
        if ((carrying ? m.PlaceCrate(LocalId) : m.TakeCrate(LocalId)) == ShopResult.Ok) Audio.Sfx.Ui(Audio.SoundBank.DryClick, -4);
    }

    private void LoadStep()
    {
        var m = Host.Match;
        // The answer takes a moment online; a second press before it would count as the next action.
        if (!Serves(Station.Loader) || m.Time - _lastLoad < 0.25) return;
        _lastLoad = m.Time;
        m.LoadStep(LocalId, m.Player(LocalId).ReloadProgress);
    }

    /// <summary>Costs money, so it asks for the key twice.</summary>
    private void MoveBase()
    {
        double now = Time.GetTicksMsec() / 1000.0;
        if (now - _moveAskedAt > 3)
        {
            _moveAskedAt = now;
            Hud.AddFeed(T("move.confirm", Balance.MovePrice), UiStyle.Accent);
            return;
        }
        _moveAskedAt = double.NegativeInfinity;
        if (Host.Match.MoveBase(LocalId) == ShopResult.NotEnoughCoins) Hud.AddFeed(T("move.no_money", Balance.MovePrice), UiStyle.Danger);
    }

    public void SaveScreenshot(string path)
    {
        var img = GetViewport().GetTexture().GetImage();
        img.SavePng(path);
        GD.Print($"Saved {ProjectSettings.GlobalizePath(path)}");
    }
}
