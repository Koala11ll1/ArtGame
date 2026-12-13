using System.Collections.Generic;
using Artillery.Core;
using Godot;

namespace NightArtillery.Client.Models;

/// <summary>
/// Gun crew in the pit: the player's own gunner plus every hired one.
/// Rotates with the weapon; animates from the shot moment and the reload progress.
/// Roles by index: 0 gunner at the sight, 1 loader, 2–3 ammo bearers.
/// </summary>
public partial class CrewView : Node3D
{
    private readonly List<Soldier> _men = new();
    private Color _team;
    private PlayerLook _look;
    private WeaponId _weapon = (WeaponId)(-1);
    private float _sinceShot = 99f;

    private readonly record struct Slot(Vector3 At, Vector3 LookAt);

    public static CrewView Create(Color team, PlayerLook look = default) => new() { Name = "Crew", _team = team, _look = look };

    /// <summary>Called on every shot of this base.</summary>
    public void OnShot() => _sinceShot = 0;

    /// <param name="count">Soldiers to show: 1 + hired crew.</param>
    /// <param name="weaponYaw">The weapon's yaw rotation (Y), so the crew stays at its posts.</param>
    public void Tick(WeaponId weapon, int count, float reload, float weaponYaw, float dt)
    {
        // The rocket trailer stays put while the launcher turns; the other guns turn as a whole.
        Rotation = new Vector3(0, weapon == WeaponId.RocketLauncher ? 0 : weaponYaw, 0);
        if (!IsVisibleInTree()) return;
        _sinceShot += dt;
        count = Mathf.Clamp(count, 0, 4);

        while (_men.Count < count)
        {
            var s = Soldier.Create(_team, Outfit.Gunner, _men.Count * 1.9f, _look);
            AddChild(s);
            _men.Add(s);
            _weapon = (WeaponId)(-1); // re-place everyone
        }
        while (_men.Count > count)
        {
            _men[^1].QueueFree();
            _men.RemoveAt(_men.Count - 1);
        }
        if (weapon != _weapon)
        {
            _weapon = weapon;
            var slots = SlotsFor(weapon);
            for (int i = 0; i < _men.Count; i++)
            {
                _men[i].Position = slots[i].At;
                _men[i].Face(slots[i].LookAt);
            }
        }

        bool mortar = weapon is WeaponId.Mortar82 or WeaponId.Mortar120;
        for (int i = 0; i < _men.Count; i++)
        {
            var s = _men[i];
            // Stagger reactions a little so the crew doesn't move like one body.
            float t = _sinceShot - i * 0.07f;
            switch (i)
            {
                case 0: // gunner: flinches at the shot, then back on the sight
                    s.Target = t < 0.45f ? Pose.Lerp(Pose.Kneel, Pose.Cover, 0.7f) : Pose.Kneel;
                    s.HoldingRound = false;
                    break;
                case 1: // loader: takes cover, fetches the next round, lifts it to the muzzle
                    if (t < 0.8f)
                    {
                        s.Target = Pose.Cover;
                        s.HoldingRound = false;
                    }
                    else if (reload < 0.5f)
                    {
                        s.Target = Pose.PickUp;
                        s.HoldingRound = reload > 0.25f;
                    }
                    else
                    {
                        s.Target = mortar ? Pose.Lerp(Pose.HoldChest, Pose.LoadUp, Mathf.Clamp((reload - 0.5f) * 3f, 0, 1)) : Pose.HoldChest;
                        s.HoldingRound = true;
                    }
                    break;
                default: // ammo bearers
                    s.Target = t < 0.9f ? Pose.Cover : Pose.Kneel;
                    s.HoldingRound = false;
                    break;
            }
            s.Speed = t < 0.3f ? 14f : 5f;
        }
    }

    /// <summary>Posts around each weapon, in the weapon's yaw space (forward −Z).</summary>
    private static Slot[] SlotsFor(WeaponId w) => w switch
    {
        WeaponId.Mortar82 => new Slot[]
        {
            new(new(-1.15f, 0, -0.35f), new(0, 0, -0.5f)),
            new(new(0.8f, 0, -1.35f), new(0, 0, -1.25f)),
            new(new(1.9f, 0, 0.9f), new(0.6f, 0, 0)),
            new(new(-1.7f, 0, 1.5f), new(-0.4f, 0, 0)),
        },
        WeaponId.Mortar120 => new Slot[]
        {
            new(new(-1.35f, 0, -0.4f), new(0, 0, -0.6f)),
            new(new(0.95f, 0, -1.55f), new(0, 0, -1.45f)),
            new(new(2.1f, 0, 1.0f), new(0.6f, 0, 0)),
            new(new(-1.9f, 0, 1.6f), new(-0.4f, 0, 0)),
        },
        WeaponId.Howitzer152 => new Slot[]
        {
            new(new(-2.4f, 0, 0.4f), new(0, 0, 0.2f)),
            new(new(0, 0, 1.9f), new(0, 0, 0)), // between the trail legs, at the breech
            new(new(3.0f, 0, 2.6f), new(1, 0, 2)),
            new(new(-3.0f, 0, 2.4f), new(-1, 0, 2)),
        },
        _ => new Slot[] // rocket launcher: in trailer space, clear of the wheels
        {
            new(new(-2.3f, 0, -0.6f), new(0, 0, -0.6f)),
            new(new(2.3f, 0, 0.3f), new(0, 0, 0.3f)),
            new(new(2.6f, 0, -2.8f), new(0, 0, -1)),
            new(new(-2.4f, 0, 2.7f), new(0, 0, 1.5f)),
        },
    };
}

/// <summary>Guards walking the wall walks of a castle, plus one at the gate.</summary>
public partial class SentryView : Node3D
{
    private sealed class Patrol
    {
        public required Soldier Man;
        public required Vector3 A, B;
        public float T, Dir = 1, Pause, Phase;
        public required Vector3 Outward;
    }

    private const float WalkSpeed = 1.15f;
    private const float StrideRadians = Mathf.Tau / 1.25f; // one full cycle per 1.25 m
    private readonly List<Patrol> _patrols = new();

    public static SentryView Create(Color team, ulong seed, PlayerLook look = default)
    {
        var v = new SentryView { Name = "Sentries" };
        var rng = new System.Random((int)(seed % int.MaxValue));
        float h = CastleModel.WallH, half = CastleModel.Half, run = 11f;
        var walks = new[]
        {
            (new Vector3(-run, h, -half), new Vector3(run, h, -half), Vector3.Forward),
            (new Vector3(half, h, -run), new Vector3(half, h, run), Vector3.Right),
            (new Vector3(-half, h, run), new Vector3(-half, h, -run), Vector3.Left),
        };
        foreach (var (a, b, outward) in walks)
        {
            var man = Soldier.Create(team, Outfit.Sentry, (float)rng.NextDouble() * 10, look);
            v.AddChild(man);
            v._patrols.Add(new Patrol
            {
                Man = man, A = a, B = b, Outward = outward,
                T = (float)rng.NextDouble(), Dir = rng.Next(2) == 0 ? 1 : -1, Phase = (float)rng.NextDouble() * Mathf.Tau,
            });
        }

        // Gate guard: stands outside the gate next to the torch.
        var guard = Soldier.Create(team, Outfit.Sentry, 3.3f, look);
        guard.Position = new Vector3(3.6f, 0, half + 4.6f);
        guard.Rotation = new Vector3(0, Mathf.Pi, 0); // faces south, away from the castle
        guard.Snap(Pose.Guard);
        v.AddChild(guard);
        return v;
    }

    public override void _Process(double delta)
    {
        if (!IsVisibleInTree()) return;
        float dt = (float)delta;
        foreach (var p in _patrols)
        {
            float length = p.A.DistanceTo(p.B);
            if (p.Pause > 0)
            {
                p.Pause -= dt;
                p.Man.Target = Pose.Guard;
                p.Man.Speed = 4f;
                p.Man.Face(p.Man.Position + p.Outward);
                continue;
            }
            p.T += p.Dir * WalkSpeed * dt / length;
            if (p.T is > 1 or < 0)
            {
                p.T = Mathf.Clamp(p.T, 0, 1);
                p.Dir = -p.Dir;
                p.Pause = 3.5f; // look out over the battlements before turning back
            }
            p.Phase += WalkSpeed * dt * StrideRadians;
            var pos = p.A.Lerp(p.B, p.T);
            p.Man.Position = pos;
            p.Man.Face(pos + (p.B - p.A) * p.Dir);
            p.Man.Snap(Pose.Patrol(p.Phase));
        }
    }
}
