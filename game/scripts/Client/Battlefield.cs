using System.Collections.Generic;
using System.Linq;
using Artillery.Core;
using Godot;
using NightArtillery.Client.Models;

namespace NightArtillery.Client;

/// <summary>Castle + weapon of one player. Visible to the local player only if it is theirs or revealed.</summary>
public partial class BaseView : Node3D
{
    public int PlayerId;
    public WeaponRig Weapon = null!;
    public Node3D Castle = null!;
    public CrewView Crew = null!;
    private Node3D? _fires;
    private WeaponId _weaponId;

    public static BaseView Create(int playerId, Color team, WeaponId weapon)
    {
        var v = new BaseView { PlayerId = playerId, Name = $"Base_{playerId}" };
        v.Castle = CastleModel.Build(team, (ulong)(playerId * 7919 + 13));
        v.AddChild(v.Castle);
        v.AddChild(SentryView.Create(team, (ulong)(playerId * 31 + 5)));
        v.Crew = CrewView.Create(team);
        v.AddChild(v.Crew);
        v.SetWeapon(weapon);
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

    /// <summary>Burning damage when HP is low.</summary>
    public void SetDamage(double hpFraction)
    {
        bool burning = hpFraction < 0.5;
        if (burning && _fires == null)
        {
            _fires = new Node3D { Name = "Fires" };
            foreach (var p in new[] { new Vector3(-8, 19, -9), new Vector3(10, 8, -9), new Vector3(-19, 12, 19) })
            {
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
    public static readonly Color[] TeamColors =
    {
        new(0.15f, 0.45f, 0.95f), new(0.85f, 0.15f, 0.12f), new(0.95f, 0.75f, 0.10f), new(0.20f, 0.70f, 0.25f),
        new(0.60f, 0.20f, 0.80f), new(0.95f, 0.45f, 0.10f), new(0.10f, 0.75f, 0.75f), new(0.90f, 0.90f, 0.90f),
        new(0.55f, 0.35f, 0.20f), new(0.95f, 0.35f, 0.65f),
    };

    private MatchState _match = null!;
    private int _localId;
    private readonly Dictionary<int, BaseView> _bases = new();
    private readonly Dictionary<(int shot, int shell), ShellView> _shells = new();
    private readonly Queue<Node3D> _craters = new();
    public CameraRig? Camera;
    /// <summary>Show every base regardless of fog (debug, screenshots).</summary>
    public bool RevealAll;

    public System.Action<ShellImpact>? Impact;

    public static Battlefield Create(MatchState match, int localId)
    {
        var b = new Battlefield { Name = "Battlefield", _match = match, _localId = localId };
        foreach (var p in match.Players)
        {
            var v = BaseView.Create(p.Id, TeamColors[p.Id % TeamColors.Length], p.Weapon);
            b._bases[p.Id] = v;
            b.AddChild(v);
        }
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
            v.SetDamage(p.Hp / Balance.BaseHp);
        }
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
                    Camera?.Shake(shot.ShooterId == _localId ? 0.35f : 0.05f);
                }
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
                break;
            }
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
        SyncBases();
    }

    public override void _Process(double delta)
    {
        foreach (var p in _match.Players)
        {
            var b = _bases[p.Id];
            b.Crew.Tick(p.Weapon, 1 + p.Crew, (float)p.ReloadProgress, b.Weapon.Yaw.Rotation.Y, (float)delta);
        }

        var alive = new HashSet<(int, int)>();
        foreach (var s in _match.Shells)
        {
            if (!s.Launched) continue;
            var key = (s.Shot.ShotId, s.ShellIndex);
            bool own = s.Shot.ShooterId == _localId;
            // Fog of war: enemy shells are only visible after the apex.
            if (!own && s.Sim.Velocity.Y > 0) continue;
            alive.Add(key);
            if (!_shells.TryGetValue(key, out var view))
            {
                view = ShellView.Create(s.Shot.Weapon, own);
                AddChild(view);
                _shells[key] = view;
                BackfillTrail(view, s, own);
            }
            view.UpdateFrom(s.Sim.Position, s.Sim.Velocity);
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
        var sim = ShotSpread.CreateShell(s.Shot, _match.MuzzleOfSpot(s.Shot.SpotIndex), s.ShellIndex);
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
