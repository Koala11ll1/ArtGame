using System.Collections.Generic;
using System.Linq;
using Artillery.Core;
using System;
using Godot;
using NightArtillery.Client.Models;

namespace NightArtillery.Client;

/// <summary>Castle + weapon of one player. Visible to the local player only if it is theirs or revealed.</summary>
public partial class BaseView : Node3D
{
    public AirDefenseRig? Defense;
    public int PlayerId;
    public WeaponRig Weapon = null!;
    public RuinModel Castle = null!;
    public readonly CastleRuins Ruins = new();
    private bool _hit;
    public CrewView Crew = null!;
    public BuilderView Builders = null!;
    public AmmoView Ammo = null!;
    private Color _team;
    private PlayerLook _look;
    private int _fortLevel;
    private RuinModel? _fort;
    private Node3D? _scaffold;
    private int _scaffoldLevel;
    public SentryView Sentries = null!;
    public WallView Walls = null!;
    private List<(Vector3 at, Vector3 inward)> _workSpots = new();
    private int _workVersion = -1;
    private Node3D? _fires;
    private WeaponId _weaponId;

    /// <param name="seed">The match's, so castles differ from match to match and look the same to everyone.</param>
    public static BaseView Create(int playerId, Color team, WeaponId weapon, PlayerLook look = default, string nick = "", ulong seed = 0, bool night = true)
    {
        var v = new BaseView { PlayerId = playerId, Name = $"Base_{playerId}", _team = team, _look = look };
        v.Castle = CastleModel.Build(team, Rng.Hash(seed, (ulong)(playerId * 7919 + 13)), look, night);
        v.AddChild(v.Castle);
        v.AddChild(v.Walls = WallView.Create(v.Ruins, team, look));
        v.AddChild(v.Sentries = SentryView.Create(team, (ulong)(playerId * 31 + 5), v.Ruins, look));
        v.Crew = CrewView.Create(team, look);
        v.AddChild(v.Crew);
        v.Ammo = AmmoView.Create(team, look);
        v.AddChild(v.Ammo);
        v.Builders = BuilderView.Create(team);
        v.AddChild(v.Builders);
        v.SetWeapon(weapon);
        if (nick.Length > 0) v.AddChild(NameTag(nick, team, new Vector3(0, 30, 0)));
        return v;
    }

    public void SetWeapon(WeaponId id)
    {
        if (Weapon != null && _weaponId == id) return;
        float az = 0, pitch = Mathf.DegToRad(65);
        if (Weapon != null)
        {
            az = -Weapon.Yaw.Rotation.Y;
            pitch = Weapon.Pivot.Rotation.X;
            Weapon.QueueFree();
        }
        _weaponId = id;
        Weapon = WeaponRig.Create(id);
        AddChild(Weapon);
        Weapon.SetAim(az, pitch);
    }

    /// <summary>The men at the gun and the ammunition they take.</summary>
    /// <param name="trip">How far the man sent to the depot is, 0..1; null when nobody is out.</param>
    /// <summary>A nick that keeps its size on screen and shows through walls.</summary>
    public static Label3D NameTag(string nick, Color team, Vector3 at) => new()
    {
        Text = nick, Position = at, Modulate = team.Lightened(0.45f), FontSize = 40, OutlineSize = 12, PixelSize = 0.0008f,
        FixedSize = true, NoDepthTest = true, Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, RenderPriority = 2, OutlineRenderPriority = 1,
    };

    public void UpdateCrew(int men, float reload, int rounds, float? trip, float dt)
    {
        Crew.Tick(Weapon, men, reload, dt, rounds > 0 ? Ammo.At : null);
        Ammo.Tick(Weapon, rounds, Crew.Taken, trip, dt);
    }

    /// <summary>Fortifications, scaffolding, breaches and builders from the player's state.</summary>
    public void UpdateWorks(PlayerState p, BuilderActivity activity, float dt) =>
        UpdateWorks(p.Builders, p.FortLevel, p.BuildingLevel, p.Alive ? Missing(p, p.Hp, p.WallHp) : 0, activity, dt);

    private static double Missing(PlayerState p, double hp, double wallHp) => p.MaxHp - hp + p.MaxWallHp - wallHp;

    /// <summary>A shell landed here (world) and left this base with so much integrity.</summary>
    public void Hit(Vector3 at, PlayerState p, double hp, double wallHp)
    {
        double damage = Missing(p, hp, wallHp) - Ruins.Total;
        if (damage <= 0.5) return;
        var d = at - Position;
        var hit = CastleRuins.Place(d.X, d.Z, damage);
        Ruins.Add(hit);
        _hit = true;
        if (!IsVisibleInTree()) return;
        // Stones fly and dust hangs where the stones came down
        float size = Mathf.Clamp((float)damage / 90f, 0.2f, 1.6f);
        var fx = new Node3D { Position = new Vector3((float)hit.X, CastleRuins.IsWall(hit.Part) ? 4 : 7, (float)hit.Z) };
        fx.AddChild(Explosion.Smoke(20, 4f * size + 1, 4f, new Color(0.45f, 0.41f, 0.36f), 4f));
        fx.AddChild(Explosion.Dirt(0.5f * size));
        AddChild(fx);
        GetTree().CreateTimer(6).Timeout += () => { if (IsInstanceValid(fx)) fx.QueueFree(); };
    }

    /// <param name="missing">Integrity lost, keep and walls together.</param>
    public void UpdateWorks(int builders, int fortLevel, int buildingLevel, double missing, BuilderActivity activity, float dt)
    {
        if (fortLevel != _fortLevel || (_fort == null && fortLevel > 0))
        {
            _fortLevel = fortLevel;
            _fort?.QueueFree();
            _fort = FortificationModel.Build(_fortLevel, _team, _look);
            AddChild(_fort);
        }
        if (buildingLevel != _scaffoldLevel)
        {
            _scaffoldLevel = buildingLevel;
            _scaffold?.QueueFree();
            _scaffold = null;
            if (_scaffoldLevel > 0)
            {
                _scaffold = ScaffoldModel.Build(YardLayout.ScaffoldSite(_scaffoldLevel));
                AddChild(_scaffold);
            }
        }
        Ruins.Sync(missing);
        Castle.Tick(Ruins, _hit, dt);
        _fort?.Tick(Ruins, _hit, dt);
        Walls.Tick(fortLevel > 0, _hit, dt);
        _hit = false;
        if (_workVersion != Ruins.Version)
        {
            _workVersion = Ruins.Version;
            _workSpots = Ruins.All.Select(YardLayout.WorkSpot).ToList();
        }
        var site = YardLayout.ScaffoldSite(Mathf.Max(1, buildingLevel));
        Builders.Tick(builders, activity, _workSpots, site, dt);
    }

    /// <summary>Smoke and flames: a fire in the keep, or low HP.</summary>
    public void SetDamage(double hpFraction, bool onFire)
    {
        bool burning = onFire || hpFraction < 0.5;
        if (burning && _fires == null)
        {
            _fires = new Node3D { Name = "Fires" };
            foreach (var top in new[] { new Vector3(-8, 13, -9), new Vector3(10, 8, -9), new Vector3(-CastleModel.Half, 12, CastleModel.Half) })
            {
                // No higher than what still stands there
                var p = top with { Y = Mathf.Min(top.Y, (float)Ruins.TopAt(top.X, top.Z)) };
                var smoke = Explosion.Smoke(18, 5f, 6f, new Color(0.18f, 0.17f, 0.16f), 7f);
                smoke.OneShot = false;
                smoke.Explosiveness = 0;
                smoke.Position = p;
                _fires.AddChild(smoke);
                _fires.AddChild(new FireLight { Position = p + Vector3.Up, OmniRange = 22, LightEnergy = 3f });
            }
            AddChild(_fires);
        }
        else if (!burning && _fires != null)
        {
            _fires.QueueFree();
            _fires = null;
        }
    }
}

/// <summary>Everything that shows the match state in 3D: bases, shells, explosions.</summary>
public partial class Battlefield : Node3D
{
    /// <summary>The first four are the team colors, in the order of <see cref="Team"/>.</summary>
    public static readonly Color[] TeamColors =
    {
        new(0.15f, 0.45f, 0.95f), new(0.85f, 0.15f, 0.12f), new(0.95f, 0.75f, 0.10f), new(0.20f, 0.70f, 0.25f),
        new(0.60f, 0.20f, 0.80f), new(0.95f, 0.45f, 0.10f), new(0.10f, 0.75f, 0.75f), new(0.90f, 0.90f, 0.90f),
        new(0.55f, 0.35f, 0.20f), new(0.95f, 0.35f, 0.65f),
    };

    public static Color ColorOf(Team t) => TeamColors[(int)t - 1];

    /// <summary>Team color; players without a team get their own one, never a color some team may have.</summary>
    public static Color ColorOf(MatchState m, PlayerState p)
    {
        if (p.Team != Team.None) return ColorOf(p.Team);
        // shortcut: six colors for lone players next to teams, more of them would repeat colors
        return m.Players.All(x => x.Team == Team.None) ? TeamColors[p.Id % TeamColors.Length] : TeamColors[4 + p.Id % (TeamColors.Length - 4)];
    }

    private MatchState _match = null!;
    private int _localId;
    /// <summary>People at the local gun besides the hired crew: the player unless on foot, and their crewmates.</summary>
    public int LocalMen = 1;
    private readonly Dictionary<int, BaseView> _bases = new();
    private readonly Dictionary<(int shot, int shell), ShellView> _shells = new();
    private readonly Queue<Node3D> _craters = new();
    private Vector3 _lastImpact;
    private SquadView _squads = null!;
    public CameraRig? Camera;
    /// <summary>Show every base regardless of fog (debug, screenshots).</summary>
    public bool RevealAll;
    /// <summary>Opened over the depots of the bases that can be seen; a hole elsewhere would give a base away.</summary>
    public TerrainRenderer? Ground;

    public System.Action<ShellImpact>? Impact;

    public static Battlefield Create(MatchState match, int localId)
    {
        var b = new Battlefield { Name = "Battlefield", _match = match, _localId = localId };
        foreach (var p in match.Players)
        {
            var v = BaseView.Create(p.Id, ColorOf(match, p), p.Weapon, p.Look, p.Name, match.Seed, match.Map.Style.Time == DayTime.Night);
            b._bases[p.Id] = v;
            b.AddChild(v);
        }
        // A work lamp at the own gun, or it drowns in the dark yard.
        b._bases[localId].AddChild(new OmniLight3D
        {
            Position = new Vector3(0, 5.5f, 0), LightColor = new Color(1f, 0.82f, 0.6f), LightEnergy = 7f, OmniRange = 19,
        });
        b.AddChild(b._squads = SquadView.Create(match, localId));
        b.SyncBases();
        return b;
    }

    public BaseView BaseOf(int playerId) => _bases[playerId];

    public bool IsVisibleToLocal(int playerId) => RevealAll || _match.IsRevealed(_localId, playerId);

    public void SyncBases()
    {
        foreach (var p in _match.Players)
        {
            var v = _bases[p.Id];
            var spot = _match.SpotOf(p);
            v.Position = spot.Position.ToGd();
            v.Visible = p.Alive && IsVisibleToLocal(p.Id);
            v.SetWeapon(p.Weapon);
        }
        Ground?.SetHoles(_bases.Values.Where(b => b.Visible).Select(b => b.Position));
    }

    /// <summary>A killed man topples over, lies for a few seconds and is gone. Looks only.</summary>
    private void Fallen(Node3D castle, Color colour, Models.Outfit outfit, Vector3 at)
    {
        var man = Models.Soldier.Create(colour, outfit, Random.Shared.NextSingle() * 10);
        castle.AddChild(man);
        man.Position = at + Vector3.Up * 0.06f;
        man.Rotation = new Vector3(0, Random.Shared.NextSingle() * Mathf.Tau, 0);
        var fall = man.CreateTween();
        fall.TweenProperty(man, "rotation:x", -Mathf.Pi / 2, 0.5f).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
        fall.Parallel().TweenProperty(man, "position:y", at.Y + 0.3f, 0.5f);
        fall.TweenInterval(8);
        fall.TweenCallback(Callable.From(man.QueueFree));
    }

    public void OnEvent(GameEvent e)
    {
        switch (e)
        {
            case ShotFired shot:
            {
                var v = _bases[shot.ShooterId];
                v.Weapon.SetAim((float)shot.Azimuth, (float)shot.Pitch);
                v.SetWeapon(shot.Weapon);
                v.Weapon.Kick();
                v.Crew.OnShot();
                if (v.Visible)
                {
                    var flash = MuzzleFlash.Create(shot.Weapon switch
                    {
                        WeaponId.Howitzer152 => 2.2f, WeaponId.Mortar120 => 1.4f, WeaponId.RocketLauncher => 1.6f, _ => 1f,
                    });
                    AddChild(flash);
                    flash.GlobalPosition = v.Weapon.MuzzleGlobal;
                    if (shot.ShooterId != _localId) Camera?.Shake(0.05f);
                    else
                    {
                        Camera?.Kick(shot.Weapon switch
                        {
                            WeaponId.Howitzer152 => 1.7f, WeaponId.Mortar120 => 1f, WeaponId.RocketLauncher => 0.8f, _ => 0.6f,
                        });
                        // Dust the blast throws up around the gun
                        var dust = Explosion.Smoke(26, 1.8f, 7f, new Color(0.42f, 0.38f, 0.32f), 2.6f);
                        AddChild(dust);
                        dust.GlobalPosition = v.GlobalPosition + Vector3.Up * 0.3f;
                        GetTree().CreateTimer(5).Timeout += dust.QueueFree;
                    }
                }
                break;
            }
            case MenKilled men when _bases[men.TargetId].Visible:
            {
                var colour = ColorOf(_match, _match.Player(men.TargetId));
                // Gunners fall by the gun, builders by the walls they were working on
                for (int i = 0; i < men.CrewKilled; i++)
                    Fallen(_bases[men.TargetId], colour, Models.Outfit.Gunner, new Vector3(1.8f - 1.4f * i, 0, 2.2f));
                for (int i = 0; i < men.BuildersKilled; i++)
                    Fallen(_bases[men.TargetId], colour, Models.Outfit.Builder, new Vector3(-18.5f, 0, -5f + 2f * i));
                break;
            }
            case ShellIntercepted burst:
            {
                if (_shells.Remove((burst.ShotId, burst.ShellIndex), out var shell)) shell.QueueFree();
                var point = burst.Position.ToGd();
                if (burst.DefenderId == _localId) _bases[_localId].Defense?.Fire(point);
                var tween = CreateTween();
                tween.TweenInterval(AirDefenseRig.BurstDelay);
                tween.TweenCallback(Callable.From(() =>
                {
                    var fx = Explosion.Create(18, airborne: true);
                    AddChild(fx);
                    fx.GlobalPosition = point;
                }));
                break;
            }
            case ShellImpact hit:
            {
                if (_shells.Remove((hit.ShotId, hit.ShellIndex), out var sv)) sv.QueueFree();
                var ex = Explosion.Create((float)hit.BlastRadius);
                AddChild(ex);
                ex.GlobalPosition = hit.Position.ToGd();
                _craters.Enqueue(ex);
                while (_craters.Count > 150) _craters.Dequeue().QueueFree();
                if (Camera != null)
                {
                    float d = Camera.GlobalPosition.DistanceTo(ex.GlobalPosition);
                    Camera.Shake(Mathf.Clamp(60f / Mathf.Max(d, 1f), 0, 0.8f) * (float)hit.BlastRadius / 30f);
                }
                Impact?.Invoke(hit);
                _lastImpact = ex.GlobalPosition;
                break;
            }
            case BaseDamaged d when IsVisibleToLocal(d.TargetId): // always after the impact that did it
                _bases[d.TargetId].Hit(_lastImpact, _match.Player(d.TargetId), d.HpLeft, d.WallHpLeft);
                break;
            case SquadVolley v when IsVisibleToLocal(v.TargetId):
            {
                // The breach opens where the squad stands
                var castle = _bases[v.TargetId].Position;
                var from = _match.Squads.FirstOrDefault(q => q.Id == v.SquadId) is { } q ? new Vector3((float)q.Position.X, 0, (float)q.Position.Z) : castle + Vector3.Back;
                var side = ((from - castle) with { Y = 0 }).Normalized() * (float)Balance.WallHalf;
                _bases[v.TargetId].Hit(castle + side, _match.Player(v.TargetId), v.HpLeft, v.WallHpLeft);
                break;
            }
            case GuardKilled g when _bases[g.TargetId].Visible:
                Fallen(_bases[g.TargetId], ColorOf(_match, _match.Player(g.TargetId)), Models.Outfit.Sentry, _bases[g.TargetId].Sentries.PlaceOf(g.Guards));
                break;
            case BaseDestroyed d:
            {
                var v = _bases[d.TargetId];
                bool wasVisible = v.Visible || d.AttackerId == _localId || d.TargetId == _localId;
                if (wasVisible)
                {
                    var big = Explosion.Create(60, big: true);
                    AddChild(big);
                    big.GlobalPosition = v.GlobalPosition + Vector3.Up * 2;
                    Camera?.Shake(0.8f);
                }
                break;
            }
        }
        _squads.OnEvent(e);
        SyncBases();
    }

    public override void _Process(double delta)
    {
        foreach (var p in _match.Players)
        {
            var b = _bases[p.Id];
            if (p.Id == _localId && (b.Defense?.Level ?? 0) != p.AirDefense)
            {
                b.Defense?.QueueFree();
                b.Defense = p.AirDefense > 0 ? AirDefenseRig.Create(p.AirDefense) : null;
                if (b.Defense != null) b.AddChild(b.Defense);
            }
            b.Sentries.Count = p.InCover ? 0 : p.Guards;
            int men = p.InCover ? 0 : (p.Id == _localId ? LocalMen : 1) + p.Crew;
            b.SetDamage(p.Hp / p.MaxHp, p.Fire > 0);
            float? trip = p.RestockTimer > 0 && !p.InCover ? 1 - (float)(p.RestockTimer / Balance.RestockTime) : null;
            if (b.Visible) b.UpdateCrew(trip == null ? men : Mathf.Max(0, men - 1), (float)p.ReloadProgress, p.Rounds, trip, (float)delta);
            b.UpdateWorks(p, _match.ActivityOf(p.Id), (float)delta);
        }

        var alive = new HashSet<(int, int)>();
        foreach (var s in _match.Shells)
        {
            if (!s.Launched) continue;
            var key = (s.Shot.ShotId, s.ShellIndex);
            bool own = s.Shot.ShooterId == _localId;
            // Fog of war: enemy shells are only visible after the apex.
            if (!_match.AreAllies(s.Shot.ShooterId, _localId) && s.Sim.Velocity.Y > 0) continue;
            alive.Add(key);
            if (!_shells.TryGetValue(key, out var view))
            {
                view = ShellView.Create(s.Shot.Weapon, own);
                AddChild(view);
                _shells[key] = view;
                BackfillTrail(view, s, _match.AreAllies(s.Shot.ShooterId, _localId));
            }
            view.UpdateFrom(s.Sim.Position, s.Sim.Velocity);
            var sp = s.Sim.Position;
            view.UpdateSound((float)(sp.Y - _match.Map.Terrain.HeightAt(sp.X, sp.Z)), (float)s.Sim.Velocity.Y, s.Sim.Time);
        }
        foreach (var k in _shells.Keys.Where(k => !alive.Contains(k)).ToList())
        {
            _shells[k].QueueFree();
            _shells.Remove(k);
        }
    }

    /// <summary>
    /// A shell can appear mid-flight (late join, enemy shell after apex, fast-forward): rebuild the recent
    /// part of its path with the same deterministic simulation.
    /// </summary>
    private void BackfillTrail(ShellView view, ActiveShell s, bool own)
    {
        if (s.Shot.Hidden) return; // where it came from is not known: the trail starts here
        var sim = ShotSpread.CreateShell(s.Shot, s.Shot.Origin, s.ShellIndex);
        var points = new List<Vector3>();
        while (sim.Time < s.Sim.Time - 1e-9 && !sim.Landed)
        {
            sim.Step(_match.Map.Terrain);
            if (own || sim.Velocity.Y <= 0) points.Add(sim.Position.ToGd());
        }
        int start = System.Math.Max(0, points.Count - view.Trail.MaxPoints * 3);
        for (int i = start; i < points.Count; i += 3) view.Trail.Push(points[i]);
    }

    /// <summary>Latest own shell still in the air (for the shell camera).</summary>
    public ActiveShell? LatestOwnShell() =>
        _match.Shells.Where(s => s.Shot.ShooterId == _localId && s.Launched).OrderByDescending(s => s.Shot.ShotId).ThenBy(s => s.ShellIndex).FirstOrDefault();
}
