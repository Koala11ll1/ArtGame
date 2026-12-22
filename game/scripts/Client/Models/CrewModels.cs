using System.Collections.Generic;
using Artillery.Core;
using Godot;

namespace NightArtillery.Client.Models;

/// <summary>
/// Gun crew in the pit: the player's own gunner plus every hired one. Rotates with the weapon.
/// Roles by index: 0 gunner at the hand wheels, 1 loader, 2–3 ammo bearers. Alone, the gunner loads too:
/// fetches a round, puts it in, goes back to the wheels and lays the gun.
/// </summary>
public partial class CrewView : Node3D
{
    private sealed class Man
    {
        public required Soldier Body;
        public required MeshInstance3D Round;
        public Vector3 Home;
        public float Step;
    }

    /// <summary>Loading takes this part of the reload; the rest is for laying the gun.</summary>
    private const float LoadPart = 0.8f;
    private const float StrideRadians = Mathf.Tau / 1.5f;

    private readonly List<Man> _men = new();
    private Color _team;
    private PlayerLook _look;
    private WeaponId _weapon = (WeaponId)(-1);
    private float _sinceShot = 99f;
    private float _work = 1;

    private readonly record struct Slot(Vector3 At, Vector3 LookAt);

    /// <summary>The gunner stands at the hand wheels, so the gun can turn.</summary>
    public bool AtWheels { get; private set; }

    public static CrewView Create(Color team, PlayerLook look = default) => new() { Name = "Crew", _team = team, _look = look };

    /// <summary>Called on every shot of this base.</summary>
    public void OnShot() => _sinceShot = 0;

    /// <param name="count">Soldiers to show: 1 + hired crew.</param>
    /// <param name="crate">The ammunition crate (castle space); null when there is nothing to load.</param>
    public void Tick(WeaponRig rig, int count, float reload, float dt, Vector3? crate)
    {
        // The rocket trailer stays put while the launcher turns; the other guns turn as a whole.
        Rotation = new Vector3(0, rig.Weapon == WeaponId.RocketLauncher ? 0 : rig.Yaw.Rotation.Y, 0);
        AtWheels = false;
        if (!IsVisibleInTree()) return;
        _sinceShot += dt;
        // A good loading step jumps the reload ahead: the men hurry instead of teleporting
        _work = reload < _work || reload - _work > 0.3f ? reload : Mathf.Lerp(_work, reload, 1 - Mathf.Exp(-8 * dt));
        count = Mathf.Clamp(count, 0, 4);

        bool place = rig.Weapon != _weapon;
        _weapon = rig.Weapon;
        while (_men.Count < count)
        {
            var body = Soldier.Create(_team, Outfit.Gunner, _men.Count * 1.9f, _look);
            AddChild(body);
            var round = new MeshInstance3D { Visible = false };
            AddChild(round);
            _men.Add(new Man { Body = body, Round = round });
            place = true;
        }
        while (_men.Count > count)
        {
            _men[^1].Body.QueueFree();
            _men[^1].Round.QueueFree();
            _men.RemoveAt(_men.Count - 1);
        }
        if (_men.Count == 0) return;

        var wheels = (ToLocal(rig.TraverseWheel.GlobalPosition) + ToLocal(rig.ElevationWheel.GlobalPosition)) / 2;
        var slots = SlotsFor(_weapon);
        _men[0].Home = new Vector3(wheels.X - 0.5f, 0, wheels.Z);
        for (int i = 1; i < _men.Count; i++) _men[i].Home = slots[i - 1].At;
        if (place)
        {
            for (int i = 0; i < _men.Count; i++)
            {
                _men[i].Body.Position = _men[i].Home;
                _men[i].Body.Face(i == 0 ? Flat(wheels) : slots[i - 1].LookAt);
                _men[i].Round.Mesh = RoundMesh(_weapon);
            }
        }

        int loader = _men.Count > 1 ? 1 : 0;
        for (int i = 0; i < _men.Count; i++)
        {
            var m = _men[i];
            // Stagger reactions a little so the crew doesn't move like one body.
            float t = _sinceShot - i * 0.07f;
            m.Round.Visible = false;
            if (i == loader && _work < LoadPart && crate is { } c)
            {
                Load(m, rig, Basis.Inverse() * c, i == 0 ? -1 : 1, t < 0.3f, dt);
                continue;
            }
            Walk(m, m.Home, i == 0 ? Flat(wheels) : slots[i - 1].LookAt, dt);
            if (t < (i == 0 ? 0.35f : 0.8f))
            {
                m.Body.Target = Pose.Cover;
                m.Body.Speed = 14;
            }
            else if (i == 0)
            {
                AtWheels = true;
                rig.TurnWheels(dt);
                // Elevation with the hand nearer to the muzzle, traverse with the other one
                var elevation = m.Body.ToLocal(WeaponRig.HandleOf(rig.ElevationWheel));
                var traverse = m.Body.ToLocal(WeaponRig.HandleOf(rig.TraverseWheel));
                bool swap = traverse.X < elevation.X;
                m.Body.Target = Laying.Reach(swap ? traverse : elevation, swap ? elevation : traverse);
                m.Body.Speed = 18;
            }
            else
            {
                m.Body.Target = Pose.Kneel;
                m.Body.Speed = 5;
            }
        }
    }

    private static readonly Pose Laying = Pose.Stand with { Torso = -9, Head = 4, LHip = 12, RHip = -10, LKnee = -8, RKnee = -6 };

    /// <summary>One man's loading: to the ammunition, pick up, to the gun, put it in, back to the post.</summary>
    private void Load(Man m, WeaponRig rig, Vector3 crate, int side, bool flinch, float dt)
    {
        int rounds = RoundsPerShot(_weapon);
        float total = _work / LoadPart * rounds;
        int n = Mathf.Min((int)total, rounds - 1);
        float u = total - n;

        var (at, into) = rig.LoadPoint;
        at = ToLocal(at);
        into = (GlobalBasis.Inverse() * into).Normalized();
        var (pick, ammo, gun) = (crate * 0.72f, crate + Vector3.Up * 0.3f, GunPost(_weapon, side, at));

        var start = n == 0 ? m.Home : gun;
        var end = n == rounds - 1 ? m.Home : gun;
        var post = u < 0.35f ? Around(start, pick, Part(u, 0.06f, 0.2f)) : u < 0.78f ? Around(pick, gun, Part(u, 0.35f, 0.52f)) : gun.Lerp(end, Part(u, 0.8f, 1));
        if (_weapon is WeaponId.Mortar82 or WeaponId.Mortar120 && u is > 0.35f and < 1)
        {
            // Around the bipod, and up onto the box at the muzzle
            float way = u < 0.78f ? Part(u, 0.35f, 0.52f) : 1 - Part(u, 0.8f, 1);
            post += new Vector3(side * 0.55f * Mathf.Sin(way * Mathf.Pi), 0, 0);
            post.Y = WeaponRig.StepHeight * Part(way, 0.75f, 1);
        }
        bool walking = Walk(m, post, u < 0.35f ? ammo : u < 0.8f ? Flat(at) : end + Vector3.Right * -side, dt);
        m.Body.Speed = 14;
        if (flinch)
        {
            m.Body.Target = Pose.Cover;
            return;
        }

        var legs = walking ? m.Body.Target : Pose.Stand;
        var chest = new Vector3(0, 1.12f, -0.42f);
        bool low = at.Y - post.Y < 1.3f;
        var forward = -m.Body.Basis.Z;
        Vector3 held;
        Vector3 nose = forward;
        if (u < 0.2f || u > 0.8f) return; // only walking
        if (u < 0.35f)
        {
            // Down for the round and up with it
            float bend = Mathf.Sin(Part(u, 0.18f, 0.35f) * Mathf.Pi);
            legs = Pose.Lerp(legs, ammo.Y > 0.8f ? Laying : Pose.PickUp, bend);
            held = m.Body.Transform * chest.Lerp(new Vector3(0, Mathf.Max(ammo.Y, 0.35f), -0.6f), bend);
            m.Round.Visible = u > PickedUp;
        }
        else if (u < 0.54f) // carrying
        {
            held = m.Body.Transform * chest;
            m.Round.Visible = true;
        }
        else
        {
            // Up to the opening, then in
            float up = Part(u, 0.54f, 0.63f), inside = Part(u, 0.63f, 0.74f);
            legs = Pose.Lerp(legs, low ? Pose.Stoop : Laying with { Torso = 4, Head = 16 }, up * (1 - Part(u, 0.74f, 0.8f)));
            float length = RoundSize(_weapon).Length;
            held = (m.Body.Transform * chest).Lerp(at - into * length * 0.5f, up) + into * length * 1.1f * inside;
            nose = forward.Slerp(into, up);
            m.Round.Visible = inside < 1;
        }
        var upVector = Mathf.Abs(nose.Y) > 0.95f ? forward : Vector3.Up;
        m.Round.Transform = new Transform3D(Basis.LookingAt(nose, upVector), held);
        var grip = m.Body.Transform.AffineInverse() * held;
        m.Body.Target = legs.Reach(grip + Vector3.Left * 0.13f, grip + Vector3.Right * 0.13f);
    }

    /// <summary>The part of a trip after which the round has left the crate.</summary>
    private const float PickedUp = 0.27f;
    public static int RoundsPerShot(WeaponId w) => w == WeaponId.RocketLauncher ? 3 : 1;
    /// <summary>Rounds already taken from the crate for the next shot.</summary>
    public int Taken
    {
        get
        {
            int rounds = RoundsPerShot(_weapon);
            float total = _work / LoadPart * rounds;
            return Mathf.Min(rounds, (int)total + (total - (int)total > PickedUp ? 1 : 0));
        }
    }

    /// <summary>Between two posts, going round the gun rather than through it.</summary>
    private static Vector3 Around(Vector3 from, Vector3 to, float t)
    {
        float a = Mathf.Atan2(from.X, from.Z), turn = Mathf.AngleDifference(a, Mathf.Atan2(to.X, to.Z));
        if (Mathf.Abs(turn) < 1.2f) return from.Lerp(to, t);
        float r = Mathf.Lerp(Flat(from).Length(), Flat(to).Length(), t) + Mathf.Sin(t * Mathf.Pi) * 0.6f;
        return new Vector3(Mathf.Sin(a + turn * t) * r, 0, Mathf.Cos(a + turn * t) * r);
    }

    /// <summary>Moves the man there, walking if it is a real distance. True while he walks.</summary>
    private static bool Walk(Man m, Vector3 to, Vector3 lookAt, float dt)
    {
        var body = m.Body;
        var step = to - body.Position;
        float length = step.Length();
        bool walking = length > 0.35f * dt && length > 1e-4f;
        body.Position = to;
        var look = walking ? step : lookAt - to;
        if (look.X * look.X + look.Z * look.Z > 1e-8f)
            body.Rotation = new Vector3(0, Mathf.LerpAngle(body.Rotation.Y, Mathf.Atan2(-look.X, -look.Z), 1 - Mathf.Exp(-14 * dt)), 0);
        if (!walking) return false;
        m.Step += length * StrideRadians;
        body.Target = Pose.Walk(m.Step);
        return true;
    }

    private static Vector3 Flat(Vector3 v) => new(v.X, 0, v.Z);
    private static float Part(float u, float from, float to) => Mathf.SmoothStep(0, 1, Mathf.Clamp((u - from) / (to - from), 0, 1));

    /// <summary>Where the loader stands to put the round in. Side: −1 left of the gun, 1 right.</summary>
    private static Vector3 GunPost(WeaponId w, int side, Vector3 opening) => w switch
    {
        WeaponId.Mortar82 or WeaponId.Mortar120 => new(side * WeaponRig.StepX, 0, WeaponRig.MuzzleStepZ(opening.Z)),
        WeaponId.Howitzer152 => new(side * 0.35f, 0, opening.Z + 0.85f),
        _ => new(side * 2f, 0, Mathf.Clamp(opening.Z, -2.4f, 2.6f)),
    };

    internal static (float Radius, float Length) RoundSize(WeaponId w) => w switch
    {
        WeaponId.Mortar82 => (0.065f, 0.55f),
        WeaponId.Mortar120 => (0.085f, 0.7f),
        WeaponId.Howitzer152 => (0.12f, 0.85f),
        _ => (0.12f, 1.6f),
    };

    private static readonly Dictionary<WeaponId, ArrayMesh> Rounds = new();

    /// <summary>A round lying along −Z, centred; the mortar's has a tail with fins, the rocket too.</summary>
    internal static ArrayMesh RoundMesh(WeaponId w)
    {
        if (Rounds.TryGetValue(w, out var mesh)) return mesh;
        var (r, length) = RoundSize(w);
        float h = length / 2;
        bool finned = w != WeaponId.Howitzer152;
        float tail = w is WeaponId.Mortar82 or WeaponId.Mortar120 ? h * 0.15f : h;
        var b = new MeshBuilder();
        b.Tube("metal_tan", new Vector3(0, 0, tail), new Vector3(0, 0, -h * 0.4f), w is WeaponId.Mortar82 or WeaponId.Mortar120 ? r * 0.5f : r, r, 14);
        b.Tube(w == WeaponId.RocketLauncher ? "rocket_tip" : "metal_tan", new Vector3(0, 0, -h * 0.4f), new Vector3(0, 0, -h * 0.88f), r, r * 0.35f, 14);
        b.Tube("brass", new Vector3(0, 0, -h * 0.88f), new Vector3(0, 0, -h), r * 0.3f, r * 0.15f, 10);
        if (tail < h) b.Tube("metal_dark", new Vector3(0, 0, tail), new Vector3(0, 0, h), r * 0.3f, r * 0.3f, 8);
        if (finned)
        {
            b.Box("metal_dark", new Vector3(0, 0, h * 0.88f), new Vector3(r * 2, 0.008f, h * 0.24f), bottom: true);
            b.Box("metal_dark", new Vector3(0, 0, h * 0.88f), new Vector3(0.008f, r * 2, h * 0.24f), bottom: true);
        }
        else b.Tube("brass", new Vector3(0, 0, h * 0.85f), new Vector3(0, 0, h * 0.75f), r * 1.05f, r * 1.05f, 14);
        return Rounds[w] = b.Build(Materials.All);
    }

    /// <summary>Posts of the hired men around each weapon, in the crew's space (forward −Z).</summary>
    private static Slot[] SlotsFor(WeaponId w) => w switch
    {
        WeaponId.Mortar82 => new Slot[]
        {
            new(new(1.0f, 0, -0.9f), new(0, 0, -0.9f)),
            new(new(2.2f, 0, 0.1f), new(0.6f, 0, 0)),
            new(new(-1.0f, 0, 2.0f), new(-0.2f, 0, 0)),
        },
        WeaponId.Mortar120 => new Slot[]
        {
            new(new(1.15f, 0, -1.1f), new(0, 0, -1.1f)),
            new(new(2.5f, 0, 0.1f), new(0.6f, 0, 0)),
            new(new(-1.2f, 0, 2.3f), new(-0.2f, 0, 0)),
        },
        WeaponId.Howitzer152 => new Slot[]
        {
            new(new(1.5f, 0, 1.9f), new(0, 0, 1.2f)), // beside the breech, clear of the recoil
            new(new(3.0f, 0, 3.6f), new(1, 0, 2)),
            new(new(-2.0f, 0, 3.6f), new(-1, 0, 2)),
        },
        _ => new Slot[] // rocket launcher: in trailer space, clear of the wheels
        {
            new(new(2.3f, 0, 0.3f), new(0, 0, 0.3f)),
            new(new(2.6f, 0, -2.8f), new(0, 0, -1)),
            new(new(-2.4f, 0, 3.2f), new(0, 0, 1.5f)),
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
        public required CastlePart Side;
    }

    private const float WalkSpeed = 1.15f;
    private const float StrideRadians = Mathf.Tau / 1.5f; // one full cycle per 1.5 m
    private readonly List<Patrol> _patrols = new();
    private CastleRuins _ruins = null!;
    private Soldier _gate = null!;
    /// <summary>Living sentries; the one at the gate is the last to fall.</summary>
    public int Count = Balance.GuardCount;

    /// <summary>Where sentry number i is now.</summary>
    public Vector3 PlaceOf(int i) => i == 0 ? _gate.Position : _patrols[Mathf.Min(i, _patrols.Count) - 1].Man.Position;

    public static SentryView Create(Color team, ulong seed, CastleRuins ruins, PlayerLook look = default)
    {
        var v = new SentryView { Name = "Sentries", _ruins = ruins };
        var rng = new System.Random((int)(seed % int.MaxValue));
        float h = CastleModel.WallH, half = CastleModel.Half, run = 16f;
        var walks = new[]
        {
            (new Vector3(-run, h, -half), new Vector3(run, h, -half), CastlePart.North),
            (new Vector3(half, h, -run), new Vector3(half, h, run), CastlePart.East),
            (new Vector3(-half, h, run), new Vector3(-half, h, -run), CastlePart.West),
        };
        foreach (var (a, b, side) in walks)
        {
            var man = Soldier.Create(team, Outfit.Sentry, (float)rng.NextDouble() * 10, look);
            v.AddChild(man);
            v._patrols.Add(new Patrol
            {
                Man = man, A = a, B = b, Side = side,
                T = (float)rng.NextDouble(), Dir = rng.Next(2) == 0 ? 1 : -1, Phase = (float)rng.NextDouble() * Mathf.Tau,
            });
        }

        // Gate guard: stands outside the gate next to the torch.
        var guard = Soldier.Create(team, Outfit.Sentry, 3.3f, look);
        guard.Position = new Vector3(3.6f, 0, half + 4.6f);
        guard.Rotation = new Vector3(0, Mathf.Pi, 0); // faces south, away from the castle
        guard.Snap(Pose.Guard);
        v.AddChild(guard);
        v._gate = guard;
        return v;
    }

    public override void _Process(double delta)
    {
        if (!IsVisibleInTree()) return;
        float dt = (float)delta;
        _gate.Visible = Count > 0;
        int number = 0;
        foreach (var p in _patrols)
        {
            bool alive = ++number < Count;
            float length = p.A.DistanceTo(p.B);
            // Nobody walks on a wall that is gone: the guard turns back before a breach
            bool Broken(float t) =>
                _ruins.WallTop(p.Side, p.A.Lerp(p.B, t).Dot(WallView.Along(p.Side))) < CastleModel.WallH - 0.15;
            p.Man.Visible = alive && !Broken(p.T);
            if (p.Man.Visible && p.Pause <= 0 && Broken(p.T + p.Dir * 0.8f / length)) p.Dir = -p.Dir;
            if (p.Pause > 0)
            {
                p.Pause -= dt;
                p.Man.Target = Pose.Guard;
                p.Man.Speed = 4f;
                p.Man.Face(p.Man.Position + WallView.Outward(p.Side));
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
