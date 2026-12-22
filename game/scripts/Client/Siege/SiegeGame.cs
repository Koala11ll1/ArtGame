using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Artillery.Core;
using Godot;
using NightArtillery.Client.Models;
using static NightArtillery.Client.Localization;

namespace NightArtillery.Client.Siege;

/// <summary>
/// The siege in first person, against bots here or with people over the network: shows a <see cref="SiegeMatch"/> and passes the player's keys to it.
/// All rules are in Core.
/// </summary>
public partial class SiegeGame : Node3D
{
    private const float HipFov = 74, AimFov = 48;
    /// <summary>Where the origin of the castle lies from the middle of the flat ground, so that the camp is on it too.</summary>
    private static readonly Vector3 Offset = new(0, 0.05f, -31);

    private App _app = null!;
    private SiegeSide _side;
    private ulong _seed;
    private SiegePlan? _plan;
    private SiegeMatch _m = null!;
    public SiegeMatch Match => _m;
    /// <summary>The network game this one is a part of; null = the rules run here.</summary>
    private ClientSession? _online;
    private int _me;
    private Fighter Me => _m.Fighters[_me];
    private ChatBox? _chat;
    private bool Typing => _chat is { Typing: true };
    /// <summary>How far the view still is from where the server has put the player.</summary>
    private Vector3 _slip;
    private Node3D _world = null!;
    private Camera3D _cam = null!;
    private Node3D _gun = null!;
    private OmniLight3D _flash = null!;
    private MeshInstance3D _mend = null!, _landing = null!;
    /// <summary>By fighter; the player has none.</summary>
    private readonly List<FighterView?> _people = new();
    private SiegeMapView _castle = null!;
    private readonly List<(Node3D Turn, Node3D Barrel)> _cannons = new();
    private readonly Dictionary<int, MeshInstance3D> _balls = new();
    private readonly List<(MeshInstance3D Line, float Left)> _tracers = new();
    private GpuParticles3D[] _puffs = [];
    private int _puff, _shots;
    private double _heard;
    private SiegeHud _hud = null!;
    private PauseMenu _pause = null!;
    private float _yaw, _pitch, _recoil, _kick, _bob, _aim, _eyes = 1.65f, _swayX, _swayY, _shake;
    private Vector3 _before, _shown;
    private double _due, _overFor;
    private bool _use, _ended;
    private string? _shotsDir;
    private SiegeFilm? _film;
    private bool Measured => _app.Cli.BenchmarkFile != null;
    private double _filmed;
    /// <summary>Seconds the filmed bot still keeps the rifle at the eye.</summary>
    private float _aiming;
    private Input.MouseModeEnum? _mouse;

    public static SiegeGame Create(App app, SiegePlan plan, ulong seed, string? shotsDir = null) =>
        new() { Name = "Siege", _app = app, _side = plan.Side, _plan = plan, _seed = seed, _shotsDir = shotsDir, _film = app.Cli.Film, ProcessMode = ProcessModeEnum.Pausable };

    public static SiegeGame CreateOnline(App app, ClientSession client) =>
        new() { Name = "Siege", _app = app, _online = client, _m = client.Siege!, _me = client.LocalId, _side = client.Siege!.Fighters[client.LocalId].Side };

    public override void _Ready()
    {
        var s = _app.Settings;
        // The pictures take their quality from the command line
        var (style, graphics) = _shotsDir != null || _film != null || Measured ? (_app.Cli.Style, _app.Cli.Graphics) : (_plan?.Style ?? s.Style, s.Graphics);
        if (_online != null) style = _online.Style;
        else if (_film != null)
        {
            _m = SiegeMatch.WithBots(_film.Seed, [], _plan!.Map);
            (_me, _side) = (_film.Fighter, _m.Fighters[_film.Fighter].Side);
        }
        else _m = SiegeMatch.WithBots(_seed, new[] { new SiegeSeat(s.Name, _side, _plan!.Group, false) }, _plan.Map, _plan.Bots, _plan.Skill);
        style = style with { Biome = SiegeMap.BiomeOf(_m.World.Id) };

        AddChild(NightEnvironment.Create(graphics.Fog, style));
        var map = GameMap.Generate(7, style);
        var terrain = TerrainRenderer.Create(map);
        AddChild(terrain);
        var middle = map.Spots[0].Position.ToGd();
        AddChild(Vegetation.Create(map, terrain, graphics.Trees, p => Mathf.Abs(p.X - middle.X) < 72 && p.Z - middle.Z is > -84 and < 84));
        _world = new Node3D { Position = middle + Offset };
        AddChild(_world);
        _world.AddChild(_castle = SiegeMapView.Create(_m.World));
        _castle.Follow(_m);
        foreach (var c in _m.Cannons) _cannons.Add(SiegeModels.Cannon(_world, c.At));
        _gunFoot = new float?[_cannons.Count];
        foreach (var f in _m.Fighters)
        {
            var v = f.Id == _me ? null : FighterView.Create(f, f.Side == _side, default, f.SameGroup(Me));
            _people.Add(v);
            if (v != null) _world.AddChild(v);
        }

        _cam = new Camera3D { Fov = HipFov, Near = 0.05f, Far = 5000 };
        _world.AddChild(_cam);
        _cam.MakeCurrent();
        _gun = new Node3D();
        _cam.AddChild(_gun);
        foreach (var mesh in new[] { SiegeModels.Rifle(own: true), SiegeModels.Arms() })
            _gun.AddChild(new MeshInstance3D { Mesh = mesh, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        _gun.AddChild(_flash = new OmniLight3D { Position = SiegeModels.Muzzle, LightColor = new Color(1f, 0.7f, 0.35f), OmniRange = 9, LightEnergy = 0 });
        _world.AddChild(_mend = new MeshInstance3D { Mesh = new BoxMesh(), MaterialOverride = Ghost(new Color(0.35f, 0.8f, 1f, 0.22f)), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false });
        _world.AddChild(_landing = new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.7f, Height = 1.4f }, MaterialOverride = Ghost(new Color(1f, 0.75f, 0.25f, 0.6f), through: true), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false });
        _puffs = Enumerable.Range(0, 24).Select(_ =>
        {
            var p = Explosion.Smoke(5, 0.3f, 1.2f, new Color(0.55f, 0.52f, 0.48f), 0.8f);
            p.Emitting = false;
            _world.AddChild(p);
            return p;
        }).ToArray();

        var ui = new CanvasLayer { Name = "UI" };
        AddChild(ui);
        ui.AddChild(_hud = SiegeHud.Create(_m, _me, _online != null));
        if (_online != null)
        {
            ui.AddChild(_chat = ChatBox.Create(_online, inMatch: true));
            _chat.Position = new Vector2(24, -350);
            if (Audio.VoiceChat.Instance is { } voice)
            {
                voice.Join(_online);
                voice.Typing = () => Typing;
            }
        }
        ui.AddChild(FpsCounter.Create(() => _app.Settings.ShowFps));
        ui.AddChild(_pause = PauseMenu.Create(_app, _online != null, _online == null ? _app.OpenSiegeLobby : null));
        _pause.SettingsChanged += lang =>
        {
            Graphics.Apply(this, _app.Settings.Graphics);
            if (lang) _pause.Relabel();
        };
        AddChild(new Audio.Ambience { Strength = 0.3f });

        while (_film != null && _m.Now <= _film.From && _m.Winner == null) _m.Tick();
        _m.Shot += OnShot;
        _m.CannonFired += OnCannon;
        _m.Burst += OnBurst;
        _m.Hurt += OnHurt;
        _m.Died += OnDied;
        _m.Appeared += id => { if (id == _me) FaceMe(); };
        _m.OutpostChanged += side =>
        {
            Audio.Sfx.Ui(Audio.SoundBank.Horn, -6);
            _hud.Outpost(side);
        };
        _castle.Landed = at =>
        {
            float far = at.DistanceTo(_cam.Position);
            Audio.Sfx.At(_world, Audio.SoundBank.BoomNear, _world.ToGlobal(at), 25, -9, delay: far / 340f);
            _shake = Mathf.Max(_shake, Mathf.Clamp(0.9f - far / 18, 0, 1));
            var p = _puffs[_puff++ % _puffs.Length];
            p.Position = at;
            p.Restart();
        };
        _castle.Dust = at =>
        {
            if (at.DistanceTo(_cam.Position) > 120) return;
            var p = _puffs[_puff++ % _puffs.Length];
            p.Position = at;
            p.Restart();
        };
        double throneAt = _m.World.ThroneNow.Y;
        _castle.Crumbled = (at, parts) =>
        {
            if (_m.World.ThroneNow.Y < throneAt - 1) _hud.ThroneFell();
            throneAt = _m.World.ThroneNow.Y;
            if (parts < 4) return;
            float far = at.DistanceTo(_cam.Position), big = Mathf.Min(1, parts / 40f);
            Audio.Sfx.At(_world, Audio.SoundBank.BoomNear, _world.ToGlobal(at), 25 + 20 * big, -13 + 8 * big, delay: far / 340f);
            _shake = Mathf.Max(_shake, Mathf.Clamp((0.4f + 0.6f * big) * (1 - far / 45), 0, 1));
        };
        _m.World.Changed += (block, fell) =>
        {
            var b = _m.World.Blocks[block];
            if (!fell && b.Repairable) Audio.Sfx.At(_world, Audio.SoundBank.Hammer, _world.ToGlobal(b.Middle.ToGd()), 14);
        };
        FaceMe();
        Graphics.Apply(this, graphics);
        if (_shotsDir != null) _ = Pictures(_shotsDir);
        else if (Measured) _ = Measure(_app.Cli.BenchmarkFile!);
    }

    public override void _ExitTree()
    {
        Input.MouseMode = Input.MouseModeEnum.Visible;
        if (_online != null && Audio.VoiceChat.Instance is { } voice)
        {
            voice.Leave();
            voice.Typing = () => false;
        }
    }

    private static StandardMaterial3D Ghost(Color c, bool through = false) => new()
    {
        NoDepthTest = through,
        AlbedoColor = c, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
    };

    private void FaceMe()
    {
        (_yaw, _pitch) = ((float)Me.Facing, 0);
        _slip = Vector3.Zero;
        _before = _shown = Me.Body.Feet.ToGd();
    }

    // ───────────── Input ─────────────

    private bool Playing => !_pause.Visible && _m.Winner == null && _shotsDir == null && _film == null;

    public override void _Input(InputEvent e)
    {
        if (e is not InputEventMouseMotion m || !Playing || Input.MouseMode != Input.MouseModeEnum.Captured) return;
        float k = 0.0026f * _app.Settings.MouseSensitivity * Mathf.Lerp(1, 0.55f, _aim);
        _yaw += m.Relative.X * k;
        _pitch = Mathf.Clamp(_pitch - m.Relative.Y * k, -1.5f, 1.5f);
        _swayX = Mathf.Clamp(_swayX - m.Relative.X * 0.00012f, -0.03f, 0.03f);
        _swayY = Mathf.Clamp(_swayY + m.Relative.Y * 0.00012f, -0.03f, 0.03f);
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (Typing) return;
        if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape })
        {
            if (_pause.Visible) return;
            _pause.Open();
            GetViewport().SetInputAsHandled();
            return;
        }
        var act = Controls.Pressed(e, ActGroup.Siege);
        if (act == Act.Chat && _chat != null && !_pause.Visible)
        {
            _chat.Open(teamOnly: e is InputEventWithModifiers { ShiftPressed: false });
            GetViewport().SetInputAsHandled();
        }
        else if (act == Act.Use) _use = true;
        else if (act == Act.Screenshot) GetViewport().GetTexture().GetImage().SavePng($"user://screenshot_{Time.GetUnixTimeFromSystem():0}.png");
    }

    private Orders Keys()
    {
        static double Axis(Act plus, Act minus) => (Controls.Down(plus) ? 1 : 0) - (Controls.Down(minus) ? 1 : 0);
        var steps = new Steps(Axis(Act.Forward, Act.Back), Axis(Act.Right, Act.Left), _yaw, Controls.Down(Act.Fast) && _aim < 0.5f, Controls.Down(Act.Jump), Controls.Down(Act.Crouch));
        bool captured = Input.MouseMode == Input.MouseModeEnum.Captured;
        var o = new Orders(steps, _pitch + _kick, captured && Controls.Down(Act.Shoot), Controls.Down(Act.Reload), _use, Controls.Down(Act.Use) && Me.Cannon < 0);
        _use = false;
        return o;
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        var mouse = Playing ? Input.MouseModeEnum.Captured : Input.MouseModeEnum.Visible;
        if (_mouse != mouse) Input.MouseMode = (_mouse = mouse).Value;

        if (_m.IsReplica && _m.TakeSlip().ToGd() is var off && off != Vector3.Zero)
        {
            // The server had the player elsewhere: the eyes follow gently
            _before -= off;
            _slip += off;
        }
        _due = Math.Min(_due + delta, 0.1);
        while (_due >= Balance.Dt)
        {
            _due -= Balance.Dt;
            var orders = Playing && !Typing ? Keys() : new Orders(new Steps(0, 0, _yaw), _pitch);
            _before = Me.Body.Feet.ToGd();
            if (_online != null) _online.StepSiege(orders);
            else
            {
                if (_film == null) Me.Orders = orders;
                _m.Tick();
            }
        }
        _slip *= Mathf.Exp(-dt * 12);
        if (_film != null)
        {
            // The bot turns in small jerks; eyes are smoother
            float turn = 1 - Mathf.Exp(-dt * 11);
            _yaw = Mathf.LerpAngle(_yaw, (float)Me.Orders.Steps.Yaw, turn);
            _pitch = Mathf.Lerp(_pitch, (float)Me.Orders.Pitch, turn);
            _aiming = Me.Orders.Fire ? 0.6f : _aiming - dt;
            if ((_filmed += delta) > _film.Seconds) GetTree().Quit();
        }
        Look(dt);
        Guns(dt);
        Marks();
        NameOne();
        FlagMark();
        if (Me.Body.Velocity.Y > Balance.AwningBounce - 1 && !_flung) Audio.Sfx.At(_world, Audio.SoundBank.Step, _world.ToGlobal(_shown), 8, 2, pitchJitter: 0.1f, maxDistance: 40);
        _flung = Me.Body.Velocity.Y > Balance.AwningBounce - 1;
        _hud.Tick(dt, _aim);
        if (_m.Winner is { } winner && !_ended && (_overFor += delta) > 1.2)
        {
            _ended = true;
            Audio.Sfx.Ui(winner == _side ? Audio.SoundBank.Victory : Audio.SoundBank.Defeat);
            if (_online != null) _hud.ShowEnd(winner == _side, null, null, () => _app.ShowMenu());
            else _hud.ShowEnd(winner == _side, () => _app.StartSiege(_plan!), () => _app.StartSiege(_plan! with { Side = SiegeMatch.Other(_side), Bots = _plan.Bots.Swap() }), () => _app.ShowMenu(), _app.OpenSiegeLobby);
        }
    }

    // ───────────── Own view ─────────────

    private void Look(float dt)
    {
        if (_shotsDir != null || Measured) return;
        bool serving = Me.Cannon >= 0;
        _kick = Mathf.Max(0, _kick - dt * (_kick * 7 + 0.02f));
        _shake = Mathf.Max(0, _shake - dt * 1.6f);
        _aim = Mathf.MoveToward(_aim, (_film != null ? _aiming > 0 : Playing && Controls.Down(Act.Aim)) && !serving && Me.Alive && Me.Reloading <= 0 ? 1 : 0, dt * 7);
        _cam.Fov = Mathf.Lerp(HipFov, AimFov, Mathf.SmoothStep(0, 1, _aim));
        _eyes = Mathf.Lerp(_eyes, (float)Me.Body.Eyes, 1 - Mathf.Exp(-dt * 14));

        // Between two ticks, and smoothly over the single steps
        var feet = _before.Lerp(Me.Body.Feet.ToGd(), (float)(_due / Balance.Dt)) + _slip;
        _shown = new Vector3(feet.X, Mathf.Abs(feet.Y - _shown.Y) > 1.2f ? feet.Y : Mathf.Lerp(_shown.Y, feet.Y, 1 - Mathf.Exp(-dt * 24)), feet.Z);
        float speed = Me.Body.Grounded ? (float)Me.Body.Velocity.HorizontalLength : 0, was = _bob;
        _bob += dt * speed * 1.45f;
        if (speed > 1 && !Me.Body.Crouched && Mathf.Floor(_bob / Mathf.Pi) != Mathf.Floor(was / Mathf.Pi))
            Audio.Sfx.At(_world, Audio.SoundBank.Step, _world.ToGlobal(_shown), 3, speed > 5.5f ? -9 : -14, pitchJitter: 0.15f, maxDistance: 30);
        var shake = new Vector3(GD.Randf() - 0.5f, GD.Randf() - 0.5f, 0) * _shake * 0.12f;
        if (serving)
        {
            var c = _m.Cannons[Me.Cannon];
            var dir = SiegeMatch.Direction(c.Yaw, 0).ToGd();
            _cam.Position = c.Pivot.ToGd() - dir * 2.1f + Vector3.Up * 0.75f + shake;
            _cam.Rotation = new Vector3((float)c.Pitch, -(float)c.Yaw, 0);
            // What the mouse asks beyond the carriage's turn is forgotten, so that the way back answers at once
            _yaw = (float)c.At.Yaw + Mathf.Clamp((float)Math.IEEERemainder(_yaw - c.At.Yaw, Math.Tau), -(float)Balance.CannonTurn, (float)Balance.CannonTurn);
            _pitch = Mathf.Clamp(_pitch, (float)Balance.CannonLow, (float)Balance.CannonHigh);
        }
        else if (Me.Alive)
        {
            _cam.Position = _shown + new Vector3(0, _eyes + Mathf.Sin(_bob * 2) * 0.018f * Mathf.Min(1, speed / 4), 0) + shake;
            _cam.Rotation = new Vector3(_pitch + _kick, -_yaw, 0);
        }
        else
        {
            _cam.Position = _cam.Position.Lerp(_shown + new Vector3(0, 0.35f, 0), 1 - Mathf.Exp(-dt * 6));
            _cam.Rotation = _cam.Rotation.Lerp(new Vector3(0.1f, _cam.Rotation.Y, 1.1f), 1 - Mathf.Exp(-dt * 5));
        }

        // The rifle: from the hip or at the eye, away while running, reloading and building
        _recoil = Mathf.Max(0, _recoil - dt * 9);
        (_swayX, _swayY) = (_swayX * Mathf.Exp(-dt * 9), _swayY * Mathf.Exp(-dt * 9));
        _gun.Visible = Me.Alive && !serving;
        float reload = Me.Reloading > 0 ? Mathf.Sin(Mathf.Pi * Mathf.Clamp((float)(1 - Me.Reloading / Balance.RifleReload), 0, 1)) : 0;
        float away = Mathf.Max(speed > 5.8f ? 0.7f : 0, Me.Mending >= 0 ? 1 : 0);
        _away = Mathf.Lerp(_away, away, 1 - Mathf.Exp(-dt * 10));
        var hip = Hip + new Vector3(Mathf.Sin(_bob) * 0.008f, -Mathf.Abs(Mathf.Cos(_bob)) * 0.008f, 0);
        var at = hip.Lerp(new Vector3(0, -0.147f, -0.4f), Mathf.SmoothStep(0, 1, _aim)) + new Vector3(_swayX, _swayY, _recoil * 0.035f);
        // Pulled in before a wall instead of sticking into it
        var ahead = _m.World.Ray(Me.Eye, SiegeMatch.Direction(_yaw, _pitch), 1.05);
        _near = Mathf.Lerp(_near, ahead is { } hit ? 1.05f - (float)hit.Distance : 0, 1 - Mathf.Exp(-dt * 16));
        _gun.Position = at + new Vector3(0, -0.12f * _away - 0.1f * reload - 0.1f * _near, _near * 0.45f);
        _gun.Rotation = new Vector3(_recoil * 0.03f - 0.5f * _away - 0.35f * reload + 0.3f * _near, 0.6f * _away, 0.45f * reload);
        _flash.LightEnergy *= Mathf.Exp(-dt * 40);
    }

    /// <summary>The rifle held at the hip, from the eye.</summary>
    private static readonly Vector3 Hip = new(0.17f, -0.19f, -0.48f);
    private float _away, _near;

    private float?[] _gunFoot = [];

    private void Guns(float dt)
    {
        for (int i = 0; i < _cannons.Count; i++)
        {
            var c = _m.Cannons[i];
            var (turn, barrel) = _cannons[i];
            turn.Rotation = new Vector3(0, -(float)c.Yaw, 0);
            // Rolls back and is pushed forward again
            float back = Mathf.Clamp((float)(c.Reload - Balance.CannonReload + 1), 0, 1);
            // Comes down with its floor
            _gunFoot[i] = _gunFoot[i] is { } was ? Mathf.MoveToward(was, (float)c.At.Foot.Y, dt * 11) : (float)c.At.Foot.Y;
            turn.Position = c.At.Foot.ToGd() with { Y = _gunFoot[i]!.Value } - SiegeMatch.Direction(c.Yaw, 0).ToGd() * (c.Reload <= Balance.CannonReload ? back * back * 0.5f : 0);
            barrel.Rotation = new Vector3((float)c.Pitch, 0, 0);
        }
        foreach (var b in _m.Balls)
        {
            if (!_balls.TryGetValue(b.Id, out var mesh))
                _world.AddChild(_balls[b.Id] = mesh = new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.14f, Height = 0.28f, RadialSegments = 12, Rings = 6 }, MaterialOverride = Materials.Get("metal_dark") });
            mesh.Position = b.At.ToGd();
        }
        foreach (int id in _balls.Keys.Where(id => _m.Balls.All(b => b.Id != id)).ToList())
        {
            _balls[id].QueueFree();
            _balls.Remove(id);
        }
        for (int i = _tracers.Count - 1; i >= 0; i--)
        {
            var (line, left) = _tracers[i];
            _tracers[i] = (line, left - dt);
            if (left > 0) continue;
            line.QueueFree();
            _tracers.RemoveAt(i);
        }
    }

    /// <summary>The wall being looked at with a builder's eye, and where the cannon would hit.</summary>
    private void Marks()
    {
        int wall = Playing && Me.Alive && Me.Cannon < 0 && _side == SiegeSide.Defence ? _m.MendTarget(Me, _pitch) : -1;
        _hud.Mendable = wall;
        _mend.Visible = wall >= 0;
        if (wall >= 0)
        {
            var b = _m.World.Blocks[wall];
            _mend.Position = b.Middle.ToGd();
            _mend.Scale = b.Size.ToGd() + Vector3.One * 0.06f;
        }
        _landing.Visible = Me.Cannon >= 0;
        if (Me.Cannon < 0) return;
        var c = _m.Cannons[Me.Cannon];
        Vec3 at = c.Pivot, v = SiegeMatch.Direction(c.Yaw, c.Pitch) * Balance.CannonSpeed;
        for (double t = 0, step = 0.05; t < 6; t += step)
        {
            var move = v * step;
            double length = move.Length;
            if ((at - c.Pivot).Length > 3.5 && _m.World.Ray(at, move * (1 / length), length) is { } hit)
            {
                at += move * (hit.Distance / length);
                break;
            }
            at += move;
            v -= new Vec3(0, Balance.CannonGravity * step, 0);
        }
        _landing.Position = at.ToGd();
    }

    private FighterView? _pointed;

    /// <summary>The nearest comrade in the middle of the view is named.</summary>
    private void NameOne()
    {
        Vector3 eye = _cam.Position, ahead = -_cam.Basis.Z;
        FighterView? best = null;
        float near = 60;
        foreach (var f in _m.Fighters)
        {
            if (f.Id == _me || !f.Alive || f.Side != _side || _people[f.Id] is not { } view) continue;
            var to = f.Chest.ToGd() - eye;
            float along = to.Dot(ahead);
            if (along < 1 || along > near || (to - ahead * along).Length() > 0.5f + along * 0.02f || !_m.World.Sees(Me.Eye, f.Chest)) continue;
            (best, near) = (view, along);
        }
        if (best == _pointed) return;
        if (_pointed != null) _pointed.Pointed = false;
        if ((_pointed = best) != null) best!.Pointed = true;
    }

    private bool _flung;

    /// <summary>Where the flag of the outpost is on the screen, or at its edge.</summary>
    private void FlagMark()
    {
        var at = _m.World.OutpostNow.ToGd() + Vector3.Up * 4.4f;
        var local = _cam.Transform.AffineInverse() * at;
        _hud.OutpostAt = local.Z < -0.1f ? _cam.UnprojectPosition(_world.ToGlobal(at)) : null;
        _hud.OutpostFar = local.Length();
    }

    // ───────────── What happens ─────────────

    private void OnShot(int who, Vec3 from, Vec3 to, int hit, bool stopped)
    {
        bool mine = who == _me;
        var muzzle = mine ? _cam.Transform * _gun.Transform * SiegeModels.Muzzle : _world.ToLocal(_people[who]!.MuzzleAt);
        // Forty rifles at once: the near ones are heard one by one, of the far ones only so many as the ear can tell apart
        float away = muzzle.DistanceTo(_cam.Position);
        double now = Time.GetTicksMsec() / 1000.0;
        if (mine || now - _heard > (away < 15 ? 0.03 : 0.09))
        {
            if (!mine) _heard = now;
            Audio.Sfx.At(_world, Audio.SoundBank.Rifle, _world.ToGlobal(muzzle), mine ? 10 : 14, mine ? -10 : -7, pitchJitter: 0.1f, maxDistance: 700);
        }
        if (mine)
        {
            _recoil = 1;
            _kick += 0.0065f;
            _yaw += (GD.Randf() - 0.5f) * 0.006f;
            _flash.LightEnergy = 3.5f;
        }
        var end = to.ToGd();
        if (++_shots % 2 == 0 && muzzle.DistanceTo(end) > 4) Tracer(muzzle, end);
        if (!stopped || hit >= 0 || _cam.Position.DistanceTo(end) > 60) return;
        var p = _puffs[_puff++ % _puffs.Length];
        p.Position = end;
        p.Restart();
    }

    private static StandardMaterial3D? _tracer;

    private void Tracer(Vector3 from, Vector3 to)
    {
        _tracer ??= new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(1f, 0.75f, 0.4f, 0.5f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, BlendMode = BaseMaterial3D.BlendModeEnum.Add };
        float length = from.DistanceTo(to);
        var line = new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.018f, 0.018f, length), Material = _tracer }, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        _world.AddChild(line);
        var up = Mathf.Abs((to - from).Normalized().Y) > 0.99f ? Vector3.Right : Vector3.Up;
        line.Transform = new Transform3D(Basis.LookingAt(to - from, up), (from + to) / 2);
        _tracers.Add((line, 0.045f));
    }

    private void OnCannon(int i)
    {
        var c = _m.Cannons[i];
        var dir = SiegeMatch.Direction(c.Yaw, c.Pitch).ToGd();
        var flash = MuzzleFlash.Create(WeaponId.Mortar82, dir, 0.37f);
        flash.Position = c.Pivot.ToGd() + dir * 1.7f;
        _world.AddChild(flash);
        Audio.Sfx.At(_world, Audio.SoundBank.FireHeavy, _world.ToGlobal(flash.Position), 45, -3);
        if (c.Gunner == _me) _shake = Mathf.Max(_shake, 0.7f);
    }

    private void OnBurst(Vec3 at)
    {
        var p = at.ToGd();
        var burst = BallBurst.Create();
        burst.Position = p;
        _world.AddChild(burst);
        float far = p.DistanceTo(_cam.Position);
        Audio.Sfx.At(_world, Audio.SoundBank.BoomNear, _world.ToGlobal(p), 40, -4, delay: far / 340f);
        _shake = Mathf.Max(_shake, Mathf.Clamp(1.3f - far / 28, 0, 1));
    }

    private void OnHurt(int who, int by, double damage)
    {
        if (by == _me && who != _me) _hud.Marked(killed: false);
        if (who != _me) return;
        var from = _m.Fighters[by].Body.Feet - Me.Body.Feet;
        _hud.Hurt((float)Math.IEEERemainder(Math.Atan2(from.X, -from.Z) - _yaw, Math.Tau), (float)damage);
        _shake = Mathf.Max(_shake, 0.25f);
    }

    private void OnDied(int who, int by, bool head)
    {
        _hud.Fell(_m.Fighters[by], _m.Fighters[who], head);
        if (by != _me || who == _me) return;
        _hud.Marked(killed: true);
        Audio.Sfx.Ui(Audio.SoundBank.HitConfirm, -4);
    }

    // ───────────── Dev: pictures ─────────────

    /// <summary>--siege-shots DIR: a walk round the castle and one battle, saved as PNG files.</summary>
    private async Task Pictures(string dir)
    {
        try
        {
            DirAccess.MakeDirRecursiveAbsolute(dir);
            async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
            async Task Seconds(double s) => await ToSignal(GetTree().CreateTimer(s), SceneTreeTimer.SignalName.Timeout);
            async Task Shot(string name, Vector3 from, Vector3 to, float fov = 74, bool gun = false, bool aimed = false)
            {
                if (_app.Cli.ShotsOnly is { } only && !only.Split(',').Any(name.StartsWith)) return;
                _cam.Fov = fov;
                _gun.Visible = gun;
                _gun.Position = aimed ? new Vector3(0, -0.147f, -0.4f) : Hip;
                _cam.LookAtFromPosition(_world.ToGlobal(from), _world.ToGlobal(to));
                RenderingServer.RenderLoopEnabled = true;
                await Frames(2);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                GetViewport().GetTexture().GetImage().SavePng($"{dir}/{name}.png");
                // Nothing is drawn between the pictures: without a graphics card one frame may take many seconds
                RenderingServer.RenderLoopEnabled = false;
                GD.Print($"Saved {name}: {Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame)} draw calls, {Performance.GetMonitor(Performance.Monitor.RenderTotalPrimitivesInFrame)} triangles");
            }
            void Step(double seconds) { for (int i = 0; i < seconds * 60 && _m.Winner == null; i++) _m.Tick(); }
            float M = (float)Palace.Main + 1.65f, U = (float)Palace.Upper + 1.65f;
            _hud.Visible = false;
            RenderingServer.RenderLoopEnabled = false;
            await Frames(4);
            await Shot("01_front", new(38, 26, 98), new(0, 9, 10), 60);
            if (_m.World is Palace)
            {
                await Shot("02_camp", new(-8, 1.7f, 97), new(0, 6, 40), gun: true);
                await Shot("03_hall", new(0, M, 8), new(0, M + 1.2f, -20), gun: true);
                await Shot("04_gallery", new(-13, U, 8), new(6, U - 2.5f, -16));
                await Shot("05_entrance", new(8, M, 24), new(-8, M + 2, 12));
                await Shot("06_library", new(-18.5f, M, -8), new(-33, M, -22));
                await Shot("07_ballroom", new(17.5f, U, 2), new(32, U - 0.5f, -22));
                await Shot("08_crypt", new(0, 1.7f, 8), new(-4, 1.4f, -20));
                await Shot("09_kitchen", new(18, M, 10), new(30, M - 0.6f, 24));
                await Shot("10_chapel", new(-26, M, 11.5f), new(-26, M, 24));
                await Shot("11_roof", new(-33, (float)Palace.Roof + 1.7f, 23), new(10, (float)Palace.Roof + 1, 10));
                await Shot("12_tower", new(-37.4f, U - 5.5f + 0.2f, 20), new(-41.5f, U - 5.5f + 0.4f, 23.5f), 85);
                await Shot("17_aim", new(0, M, 8), new(0, M, -20), AimFov, gun: true, aimed: true);
            }
            else
            {
                // Down on it, from the camp, up to the throne, and a look into every room
                var world = _m.World;
                await Shot("02_above", new(46, 62, 74), new(0, 0, 4), 60);
                await Shot("03_camp", new(-8, 1.7f, 97), new(0, 6, 40), gun: true);
                var throne = world.Throne.ToGd();
                await Shot("04_throne", throne + new Vector3(3, 1.65f, 14), throne + new Vector3(0, 1.6f, -6), gun: true);
                int n = 0;
                foreach (var r in world.Rooms.Where(r => r.Key is not ("camp" or "tower")))
                {
                    var place = world.Defence.Select(d => d.Feet).Concat(world.Posts).Where(r.Holds).Select(p => (Vector3?)p.ToGd()).FirstOrDefault();
                    var middle = ((r.Min + r.Max) * 0.5).ToGd() with { Y = (float)r.Min.Y };
                    if (place is not { } eye) continue;
                    var look = middle - eye;
                    if (look.Length() < 2) look = Vector3.Forward * 8;
                    await Shot($"r{n++:00}_{r.Key}", eye + Vector3.Up * 1.65f, eye + look + Vector3.Up * 1.3f);
                }
            }
            // Each kind of danger, the ladders and the outpost
            var flag = _m.World.Outpost.At.ToGd();
            await Shot("30_outpost", flag + new Vector3(9, 3, 11), flag + new Vector3(0, 2, 0));
            foreach (var kind in new[] { Stuff.Chandelier, Stuff.Bell, Stuff.Load, Stuff.Awning, Stuff.Powder })
                foreach (var (k, i) in _m.World.Blocks.Where(k => k.Stuff == kind && k.Middle.X >= -0.1).Take(2).Select((k, i) => (k, i)))
                {
                    var p = k.Middle.ToGd() with { Y = (float)(k.Hangs ? _m.Under(k) : k.Min.Y) };
                    foreach (var way in new[] { new Vector3(2, 0, 8), new Vector3(-2, 0, -8), new Vector3(7, 0, 2), new Vector3(-7, 0, 2), new Vector3(1, 0, 4), new Vector3(-1, 0, -4), new Vector3(4, 0, 1), new Vector3(-4, 0, 1) })
                    {
                        var eye = p + way + Vector3.Up * 1.7f;
                        Vec3 from = new(eye.X, eye.Y, eye.Z), to = k.Middle - from;
                        if (_m.World.Ray(from, to * (1 / to.Length), to.Length) is not { } seen || seen.Block < 0 || _m.World.Blocks[seen.Block] != k) continue;
                        await Shot($"3_{kind}{i}", eye, k.Middle.ToGd().Lerp(p + Vector3.Up, 0.3f));
                        break;
                    }
                }
            int rung = 0;
            foreach (var l in _m.World.Flights.Where(l => l.Ladder && l.X1 > 0))
            {
                var foot = new Vector3((float)(l.X0 + l.X1) / 2, (float)l.Y0, (float)(l.Z0 + l.Z1) / 2);
                var away = l.Up switch { Climb.North => new Vector3(3, 0, 8), Climb.South => new Vector3(3, 0, -8), Climb.West => new Vector3(6, 0, 3), _ => new Vector3(-6, 0, 3) };
                await Shot($"3_ladder{rung++}", foot + away + Vector3.Up * 2, foot + Vector3.Up * 3);
            }
            // The battle itself takes a while; not when only other pictures are wanted
            bool battle = _app.Cli.ShotsOnly is not { } wanted || wanted.Split(',').Any(w => w.StartsWith('1'));
            if (battle)
            {
                Step(6);
                await Frames(10);
                await Shot("19_storm", new(4, 3.4f, 80), new(8, 1, 64), gun: true);
                Step(34);
                _hud.Visible = true;
                await Frames(8);
                var fight = _m.Fighters.Where(f => f.Alive && f.Side == SiegeSide.Attack && f.Cannon < 0).OrderBy(f => f.Body.Feet.Z).FirstOrDefault() ?? Me;
                var at = fight.Body.Feet.ToGd();
                await Shot("13_battle", at + new Vector3(4, 2.6f, 6), at + new Vector3(0, 1.2f, -2));
                Step(50);
                _hud.Visible = false;
                await Frames(14);
                await Shot("14_broken", new(12, 9, 62), new(0, 7, 26), 60);
                var hole = Enumerable.Range(0, _m.World.Blocks.Count).FirstOrDefault(i => !_m.World.Stands(i) && _m.World.Blocks[i] is { Stuff: Stuff.Stone } b && Math.Abs(b.Middle.Z - _m.World.FrontZ) < 1 && b.Middle.Y - _m.World.FrontFrom is > -0.1 and < 9);
                var inside = _m.World.Blocks[hole].Middle.ToGd();
                await Shot("15_breach", inside + new Vector3(2, 0.4f, -7), inside);
                var man = _m.Fighters.Skip(1).First(f => f.Alive && f.Cannon < 0);
                var stands = man.Body.Feet.ToGd();
                await Shot("18_man", stands + SiegeMatch.Direction(man.Orders.Steps.Yaw + 0.6, 0).ToGd() * 2.2f + Vector3.Up * 1.6f, stands + Vector3.Up * 1.1f, 60);
                var gunner = _m.Fighters.FirstOrDefault(f => f.Cannon >= 4);
                var c = _m.Cannons[gunner?.Cannon ?? 5].At.Foot.ToGd();
                await Shot("16_cannon", c + new Vector3(3, 2, 4), c + new Vector3(0, 1, -2));
            }
            var ruin = _m.World;
            // One hole in a tower and one in the stairs
            foreach (var (kind, name) in new[] { (ShapeKind.Round, "24_tower"), (ShapeKind.Flight, "25_stairs") })
            {
                var parts = Enumerable.Range(0, ruin.Blocks.Count).Where(i => ruin.ShapeOf(i) is { } p && p.Kind == kind && ruin.Blocks[i] is { Strength: > 200, Min.Y: < 3 } b && b.Middle.X > 0 && b.Middle.Z > 0 && (kind == ShapeKind.Flight || ruin.Rounds[p.Shape].DoorSills.Length > 0)).ToList();
                if (parts.Count == 0) continue;
                var k = ruin.Blocks[parts.OrderByDescending(i => kind == ShapeKind.Round ? ruin.Blocks[i].Middle.Z : ruin.ShapeOf(i)!.Value.Sub == 1 ? 1 : 0).First()];
                ruin.Blast(k.Middle, 900, 1.2);
                await Seconds(1.5);
                await Shot(name, k.Middle.ToGd() + new Vector3(3.5f, 2, 8), k.Middle.ToGd());
            }
            // Everything to the ground
            foreach (var (from, to) in new[] { (60.0, 20.0), (20, -8), (-8, -60) })
            {
                for (int i = 0; i < ruin.Blocks.Count; i++)
                    if (ruin.Blocks[i] is { Strength: > 0 } b && b.Min.Y < 0.05 && b.Middle.Z < from && b.Middle.Z >= to && ruin.Stands(i)) ruin.Damage(i, 1e6);
                await Seconds(0.7);
                await Shot($"21_falls_{-to:00}", new(38, 26, 70), new(0, 5, 0), 60);
            }
            await Seconds(3);
            await Shot("22_ruin", new(38, 26, 70), new(0, 2, 0), 60);
            await Shot("23_ruin_inside", new(4, 1.7f, 22), new(-4, 1, -20));
            _hud.Visible = true;
            if (!_ended) _hud.ShowEnd(true, () => { }, () => { }, () => { });
            await Shot("20_end", new(38, 26, 98), new(0, 9, 10), 60);
            GetTree().Quit();
        }
        catch (Exception e)
        {
            GD.PushError($"Pictures failed: {e}");
            GetTree().Quit(1);
        }
    }
}
