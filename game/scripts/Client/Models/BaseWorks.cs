using System;
using System.Collections.Generic;
using Artillery.Core;
using Godot;

namespace NightArtillery.Client.Models;

/// <summary>Places in a castle yard used by builders, rubble and scaffolding (castle space).</summary>
public static class YardLayout
{
    /// <summary>Where builders pick up bricks and planks.</summary>
    public static readonly Vector3 Pile = new(5.2f, 0, -6.6f);
    /// <summary>Hall door: builders hide here under fire.</summary>
    public static readonly Vector3 Shelter = new(9.6f, 0, -7.0f);

    /// <summary>Wall sections that crumble as the base is damaged, in the order they break.
    /// Position at the foot of the inner wall face, and the direction into the yard.</summary>
    public static readonly (Vector3 at, Vector3 inward)[] DamageSpots =
    {
        (new(0.8f, 0, -16.6f), Vector3.Back),
        (new(-16.6f, 0, -2.8f), Vector3.Right),
        (new(16.6f, 0, -3.5f), Vector3.Left),
        (new(8.5f, 0, 16.6f), Vector3.Forward),
        (new(-8.6f, 0, 16.6f), Vector3.Forward),
    };

    /// <summary>Scaffolding site for each fortification level under construction.</summary>
    public static (Vector3 at, Vector3 inward) ScaffoldSite(int level) => level switch
    {
        1 => (new(3.5f, 0, -16.9f), Vector3.Back),
        2 => (new(16.9f, 0, -2.5f), Vector3.Left),
        _ => (new(-16.9f, 0, -7.0f), Vector3.Right),
    };

    /// <summary>Straight path with a detour around the weapon pit.</summary>
    public static Vector3[] PathTo(Vector3 from, Vector3 to)
    {
        const float clear = 7.2f;
        var d = to - from;
        d.Y = 0;
        float len = d.Length();
        if (len < 0.01f) return new[] { to };
        var dir = d / len;
        float t = Mathf.Clamp(-from.Dot(dir), 0, len);
        var closest = from + dir * t;
        closest.Y = 0;
        if (closest.Length() >= clear) return new[] { to };
        var side = closest.LengthSquared() < 1e-4f ? new Vector3(-dir.Z, 0, dir.X) : closest.Normalized();
        return new[] { side * (clear + 0.6f), to };
    }
}

/// <summary>Fortification levels: buttresses and armoured gate, gabion ring, concrete bastions.</summary>
public static class FortificationModel
{
    public static Node3D Build(int level, Color team, Artillery.Core.PlayerLook look = default)
    {
        var root = new Node3D { Name = $"Fortification_{level}" };
        if (level <= 0) return root;
        var b = new MeshBuilder();
        float h = CastleModel.Half, face = h + CastleModel.WallT / 2;

        // Level 1: battered stone footing on every wall, armoured gate, timber hoardings on the walls
        foreach (var (dir, along) in new[] { (Vector3.Forward, Vector3.Right), (Vector3.Right, Vector3.Back), (Vector3.Left, Vector3.Forward), (Vector3.Back, Vector3.Right) })
        {
            bool south = dir == Vector3.Back;
            for (float k = -12; k <= 12; k += 4)
            {
                if (south && Mathf.Abs(k) < 7) continue;
                var c = dir * (face + 0.7f) + along * k;
                float yaw = Mathf.Atan2(dir.X, dir.Z);
                b.BoxRotated("stone_dark", c + Vector3.Up * 1.1f, new Vector3(3.9f, 2.6f, 1.4f), yaw);
                b.BoxRotated("stone_dark", c + dir * 0.5f + Vector3.Up * 0.4f, new Vector3(3.9f, 0.8f, 1.2f), yaw);
            }
            if (!south)
            {
                // Hoarding: covered timber gallery on brackets along the top of the wall
                float yaw = Mathf.Atan2(dir.X, dir.Z);
                var mid = dir * (face + 0.9f) + Vector3.Up * (CastleModel.WallH + 0.2f);
                b.BoxRotated("wood", mid, new Vector3(22f, 0.15f, 1.9f), yaw);
                b.BoxRotated("wood_dark", mid + dir * 0.9f + Vector3.Up * 0.8f, new Vector3(22f, 1.6f, 0.12f), yaw);
                for (float k = -10.5f; k <= 10.5f; k += 1.5f)
                {
                    var p = mid + along * k;
                    b.BoxRotated("wood_dark", p - Vector3.Up * 0.6f, new Vector3(0.18f, 1.0f, 0.18f), yaw);
                    b.BoxRotated("wood_dark", p + dir * 0.9f + Vector3.Up * 0.8f, new Vector3(0.14f, 1.6f, 0.14f), yaw);
                }
                b.BoxRotated("roof", mid + Vector3.Up * 1.75f + dir * 0.3f, new Vector3(22.4f, 0.1f, 2.4f), yaw);
            }
        }
        var gate = new Vector3(0, 0, h + 3.3f);
        b.Box("metal", gate + new Vector3(0, 2.6f, 0), new Vector3(4.6f, 5.2f, 0.16f));
        for (int k = -2; k <= 2; k++)
            b.Box("metal_dark", gate + new Vector3(0, 0.6f + (k + 2) * 1.05f, 0.1f), new Vector3(4.7f, 0.14f, 0.06f));
        for (int k = 0; k < 16; k++)
            b.Sphere("steel", gate + new Vector3(-2.1f + (k % 8) * 0.6f, 1.1f + (k / 8) * 2.6f, 0.15f), new Vector3(0.05f, 0.05f, 0.04f), 3, 5);

        if (level >= 2)
        {
            // Level 2: double row of gabions (wire baskets filled with stone) around the castle, gap at the gate
            const float ring = 28f, unit = 1.6f;
            foreach (var (dir, along) in new[] { (Vector3.Forward, Vector3.Right), (Vector3.Right, Vector3.Back), (Vector3.Left, Vector3.Forward), (Vector3.Back, Vector3.Right) })
            {
                bool south = dir == Vector3.Back;
                float yaw = Mathf.Atan2(dir.X, dir.Z);
                for (float k = -ring + unit / 2; k < ring; k += unit)
                {
                    if (south && Mathf.Abs(k) < 5.5f) continue;
                    for (int row = 0; row < 2; row++)
                        Gabion(b, dir * ring + along * k + Vector3.Up * (0.6f + row * 1.2f), yaw, unit);
                }
            }
        }

        if (level >= 3)
        {
            // Level 3: concrete bastions round the corner towers, Czech hedgehogs in front of the gate
            foreach (var (sx, sz) in new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) })
            {
                var c = new Vector3(sx * (h + 4.6f), 0, sz * (h + 4.6f));
                float yaw = Mathf.Pi / 4;
                b.BoxRotated("concrete", c + Vector3.Up * 1.6f, new Vector3(9f, 3.2f, 9f), yaw);
                b.BoxRotated("concrete", c + Vector3.Up * 3.5f + new Vector3(sx, 0, sz).Normalized() * 3.6f, new Vector3(6.5f, 0.9f, 0.8f), yaw * (sx * sz > 0 ? -1 : 1));
                b.BoxRotated("concrete", c + Vector3.Up * 3.25f, new Vector3(8.2f, 0.12f, 8.2f), yaw);
                for (int k = 0; k < 3; k++)
                    b.Box("dark", c + new Vector3(sx * 1.6f, 2.2f, sz * 1.6f) + new Vector3(-sz, 0, sx) * (k - 1) * 1.6f, new Vector3(0.5f, 0.25f, 0.5f)); // firing slits
            }
            for (int k = 0; k < 6; k++)
            {
                var p = new Vector3(-7.5f + k * 3f, 0, h + 12f + (k % 2) * 2.5f);
                Hedgehog(b, p, k * 0.7f);
            }
        }

        root.AddChild(new MeshInstance3D { Mesh = b.Build(Materials.ForCastle(team, look)), Name = "Fortification" });
        return root;
    }

    private static void Gabion(MeshBuilder b, Vector3 c, float yaw, float unit)
    {
        float w = unit - 0.08f, hh = 1.15f, d = 1.15f;
        b.BoxRotated("paving", c, new Vector3(w - 0.04f, hh - 0.04f, d - 0.04f), yaw);
        var basis = new Basis(Vector3.Up, yaw);
        Vector3 X(float x, float y, float z) => c + basis * new Vector3(x, y, z);
        const float t = 0.035f;
        foreach (float sx in new[] { -w / 2, w / 2 })
            foreach (float sz in new[] { -d / 2, d / 2 })
                b.BoxRotated("steel", X(sx, 0, sz), new Vector3(t, hh, t), yaw);
        foreach (float sy in new[] { -hh / 2, hh / 2 })
        {
            b.BoxRotated("steel", X(0, sy, -d / 2), new Vector3(w, t, t), yaw);
            b.BoxRotated("steel", X(0, sy, d / 2), new Vector3(w, t, t), yaw);
        }
        // Mesh wires on the outer face
        for (int k = 1; k < 3; k++)
        {
            b.BoxRotated("steel", X(-w / 2 + k * w / 3, 0, -d / 2 - 0.01f), new Vector3(0.015f, hh, 0.015f), yaw);
            b.BoxRotated("steel", X(0, -hh / 2 + k * hh / 3, -d / 2 - 0.01f), new Vector3(w, 0.015f, 0.015f), yaw);
        }
    }

    private static void Hedgehog(MeshBuilder b, Vector3 p, float yaw)
    {
        var basis = new Basis(Vector3.Up, yaw);
        var axes = new[] { new Vector3(1, 1, 0), new Vector3(-1, 1, 0.3f), new Vector3(0, 1, -1) };
        foreach (var a in axes)
        {
            var dir = basis * a.Normalized();
            var c = p + Vector3.Up * 0.75f;
            b.Tube("metal", c - dir * 1.1f, c + dir * 1.1f, 0.09f, 0.09f, 6);
        }
    }
}

/// <summary>Timber scaffolding against a wall: two platforms, braces and a ladder.</summary>
public static class ScaffoldModel
{
    public const float PlatformY = 3.1f;

    public static Node3D Build((Vector3 at, Vector3 inward) site)
    {
        var b = new MeshBuilder();
        var along = new Vector3(-site.inward.Z, 0, site.inward.X);
        float yaw = Mathf.Atan2(site.inward.X, site.inward.Z);
        var o = site.at;
        foreach (float a in new[] { -2.1f, 0f, 2.1f })
            foreach (float d in new[] { 0.3f, 2.0f })
                b.Tube("wood", o + along * a + site.inward * d, o + along * a + site.inward * d + Vector3.Up * 6.8f, 0.07f, 0.06f, 6);
        foreach (float y in new[] { PlatformY, 6.2f })
        {
            for (int k = 0; k < 5; k++)
                b.BoxRotated("wood", o + site.inward * (0.45f + k * 0.34f) + Vector3.Up * y, new Vector3(4.6f, 0.06f, 0.3f), yaw);
            b.Tube("wood_dark", o + along * -2.2f + site.inward * 2.0f + Vector3.Up * (y + 1f), o + along * 2.2f + site.inward * 2.0f + Vector3.Up * (y + 1f), 0.04f, 0.04f, 5); // guard rail
        }
        foreach (float a in new[] { -2.1f, 0f })
        {
            b.Tube("wood_dark", o + along * a + site.inward * 2.05f + Vector3.Up * 0.2f, o + along * (a + 2.1f) + site.inward * 2.05f + Vector3.Up * PlatformY, 0.04f, 0.04f, 5);
            b.Tube("wood_dark", o + along * (a + 2.1f) + site.inward * 2.05f + Vector3.Up * PlatformY, o + along * a + site.inward * 2.05f + Vector3.Up * 6.2f, 0.04f, 0.04f, 5);
        }
        // Ladder
        var l = o + along * 2.7f + site.inward * 1.2f;
        foreach (float s in new[] { -0.22f, 0.22f })
            b.Tube("wood_dark", l + along * s, l + along * s + Vector3.Up * 6.5f + site.inward * -0.3f, 0.03f, 0.03f, 5);
        for (int k = 1; k < 16; k++)
        {
            float t = k / 16f;
            var p = l + Vector3.Up * 6.5f * t + site.inward * -0.3f * t;
            b.Tube("wood_dark", p - along * 0.22f, p + along * 0.22f, 0.02f, 0.02f, 4);
        }
        // Bucket and pulley on top, brick stack on the platform
        b.Tube("wood_dark", o + Vector3.Up * 6.8f + site.inward * 0.3f, o + Vector3.Up * 6.8f + site.inward * 2.6f, 0.05f, 0.05f, 5);
        b.Cylinder("metal", o + site.inward * 2.5f + Vector3.Up * 4.6f, 0.16f, 0.2f, 0.3f, 8, capBottom: true);
        b.Tube("rubber", o + site.inward * 2.5f + Vector3.Up * 4.9f, o + site.inward * 2.5f + Vector3.Up * 6.8f, 0.008f, 0.008f, 3);
        for (int k = 0; k < 6; k++)
            b.BoxRotated("brick", o + along * (-1.4f + (k % 3) * 0.26f) + site.inward * 0.6f + Vector3.Up * (PlatformY + 0.07f + (k / 3) * 0.075f), new Vector3(0.24f, 0.07f, 0.12f), yaw);
        return new MeshInstance3D { Mesh = b.Build(Materials.All), Name = "Scaffold" };
    }
}

/// <summary>Collapsed masonry at one damage spot: rubble heap, fallen blocks, a breach in the wall face.</summary>
public static class RubbleModel
{
    public static Node3D Build((Vector3 at, Vector3 inward) spot, int seed)
    {
        var rng = new Random(seed);
        var b = new MeshBuilder();
        var along = new Vector3(-spot.inward.Z, 0, spot.inward.X);
        var o = spot.at;
        for (int k = 0; k < 26; k++)
        {
            float a = (float)(rng.NextDouble() * 2 - 1);
            float d = (float)rng.NextDouble();
            float s = 0.25f + (float)rng.NextDouble() * 0.45f * (1 - d * 0.6f);
            var p = o + along * a * 2.2f + spot.inward * (0.2f + d * 2.2f) + Vector3.Up * s * 0.35f;
            float g = 0.75f + (float)rng.NextDouble() * 0.35f;
            b.VertexColor = new Color(g, g * 0.97f, g * 0.93f);
            b.Sphere("rubble", p, new Vector3(s, s * 0.7f, s * 0.9f), 3, 5);
        }
        b.VertexColor = Colors.White;
        float yaw = Mathf.Atan2(spot.inward.X, spot.inward.Z);
        for (int k = 0; k < 5; k++)
        {
            var p = o + along * (float)(rng.NextDouble() * 3 - 1.5) + spot.inward * (1.2f + (float)rng.NextDouble() * 1.8f);
            b.BoxRotated("stone", p + Vector3.Up * 0.25f, new Vector3(1.1f, 0.5f, 0.6f), yaw + (float)rng.NextDouble());
        }
        // Breach: dark ragged hole in the wall face above the heap
        for (int k = 0; k < 7; k++)
        {
            var p = o + along * (float)(rng.NextDouble() * 2.4 - 1.2) + spot.inward * -0.02f + Vector3.Up * (1.6f + (float)rng.NextDouble() * 3.2f);
            b.BoxRotated("dark", p, new Vector3(0.7f + (float)rng.NextDouble(), 0.5f + (float)rng.NextDouble() * 0.8f, 0.3f), yaw);
        }
        return new MeshInstance3D { Mesh = b.Build(Materials.All), Name = "Rubble" };
    }
}

/// <summary>The builders of one base: shelter under fire, repair breaches, build fortifications, idle.</summary>
public partial class BuilderView : Node3D
{
    private enum State { Idle, Walk, Pick, Work, Shelter }

    private sealed class Worker
    {
        public required Soldier Man;
        public required int Index;
        public State State = State.Idle;
        public Vector3[] Path = Array.Empty<Vector3>();
        public int PathI;
        public float Speed = 1.4f;
        public State After;
        public float Timer, Phase;
        public Vector3 WorkAt, WorkFace;
        public bool Up;
    }

    private readonly List<Worker> _workers = new();
    private Node3D? _lamp;
    private Color _team;
    private BuilderActivity _activity = BuilderActivity.None;
    private int _repairSpots = 1;
    private (Vector3 at, Vector3 inward) _site;

    public static BuilderView Create(Color team) => new() { Name = "Builders", _team = team };

    /// <param name="activeSpots">How many damage spots are currently broken (repair targets).</param>
    public void Tick(int count, BuilderActivity activity, int activeSpots, (Vector3 at, Vector3 inward) site, float dt)
    {
        while (_workers.Count < count)
        {
            var man = Soldier.Create(_team, Outfit.Builder, _workers.Count * 2.3f);
            man.Position = YardLayout.Pile + new Vector3(1.2f + _workers.Count * 0.9f, 0, 1.0f);
            AddChild(man);
            _workers.Add(new Worker { Man = man, Index = _workers.Count });
            _activity = BuilderActivity.None; // re-plan everyone
        }
        while (_workers.Count > count)
        {
            _workers[^1].Man.QueueFree();
            _workers.RemoveAt(_workers.Count - 1);
        }
        _repairSpots = Math.Max(1, activeSpots);
        _site = site;
        if (activity != _activity)
        {
            _activity = activity;
            foreach (var w in _workers) Plan(w);
            PlaceLamp();
        }
        if (!IsVisibleInTree()) return;
        foreach (var w in _workers) Step(w, dt);
    }

    /// <summary>A work lamp on a stand lights the job: the scaffold or the first breach.</summary>
    private void PlaceLamp()
    {
        bool on = _activity is BuilderActivity.Repairing or BuilderActivity.Building && _workers.Count > 0;
        if (!on)
        {
            _lamp?.QueueFree();
            _lamp = null;
            return;
        }
        if (_lamp == null)
        {
            _lamp = new Node3D { Name = "WorkLamp" };
            var b = new MeshBuilder();
            foreach (var a in new[] { 0f, 2.1f, 4.2f })
                b.Tube("metal_dark", new Vector3(Mathf.Cos(a) * 0.5f, 0, Mathf.Sin(a) * 0.5f), new Vector3(0, 2.2f, 0), 0.025f, 0.02f, 5);
            b.Tube("metal_dark", new Vector3(0, 2.2f, 0), new Vector3(0, 2.6f, 0), 0.03f, 0.03f, 5);
            b.Box("hardhat", new Vector3(0, 2.75f, 0), new Vector3(0.4f, 0.3f, 0.18f));
            b.Box("window", new Vector3(0, 2.75f, -0.095f), new Vector3(0.34f, 0.24f, 0.02f));
            _lamp.AddChild(new MeshInstance3D { Mesh = b.Build(Materials.All), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
            _lamp.AddChild(new SpotLight3D
            {
                Position = new Vector3(0, 2.75f, -0.15f), SpotRange = 16, SpotAngle = 55, LightEnergy = 6f,
                LightColor = new Color(1f, 0.93f, 0.8f), ShadowEnabled = false,
            });
            AddChild(_lamp);
        }
        var job = _activity == BuilderActivity.Building ? _site : YardLayout.DamageSpots[0];
        var along = new Vector3(-job.inward.Z, 0, job.inward.X);
        var at = job.at + job.inward * 5.5f + along * 2.5f;
        _lamp.Position = at;
        // Point the lamp (−Z) at the wall, slightly down
        var target = job.at + Vector3.Up * 2f;
        _lamp.Rotation = new Vector3(0, Mathf.Atan2(-(target.X - at.X), -(target.Z - at.Z)), 0);
    }

    private void Plan(Worker w)
    {
        Climb(w, false);
        w.Man.HoldingHammer = false;
        w.Man.CarryingBricks = false;
        w.Man.CarryingPlank = false;
        switch (_activity)
        {
            case BuilderActivity.Sheltering:
                var hide = YardLayout.Shelter + new Vector3(w.Index * 0.9f, 0, 0.5f + (w.Index % 2) * 0.6f);
                GoTo(w, hide, State.Shelter, 3.4f);
                break;
            case BuilderActivity.Repairing:
            case BuilderActivity.Building:
                GoTo(w, PileSpot(w), State.Pick, 1.4f);
                break;
            default:
                GoTo(w, YardLayout.Pile + new Vector3(1.4f + w.Index * 1.0f, 0, 1.3f + (w.Index % 2) * 0.5f), State.Idle, 1.2f);
                break;
        }
    }

    private static Vector3 PileSpot(Worker w) => YardLayout.Pile + new Vector3(-0.4f + w.Index * 0.6f, 0, 1.2f);

    private void GoTo(Worker w, Vector3 to, State after, float speed)
    {
        w.Path = YardLayout.PathTo(w.Man.Position with { Y = 0 }, to);
        w.PathI = 0;
        w.After = after;
        w.Speed = speed;
        w.State = State.Walk;
    }

    private void Climb(Worker w, bool up)
    {
        w.Up = up;
        w.Man.Position = w.Man.Position with { Y = up ? ScaffoldModel.PlatformY + 0.03f : 0 };
    }

    private void Step(Worker w, float dt)
    {
        var man = w.Man;
        switch (w.State)
        {
            case State.Walk:
            {
                var target = w.Path[w.PathI];
                var pos = man.Position with { Y = 0 };
                var d = target - pos;
                float dist = d.Length();
                float stepLen = w.Speed * dt;
                if (dist <= stepLen)
                {
                    man.Position = target with { Y = man.Position.Y };
                    if (++w.PathI >= w.Path.Length) Arrive(w);
                    break;
                }
                man.Position = (pos + d / dist * stepLen) with { Y = man.Position.Y };
                man.Face(man.Position + d);
                w.Phase += stepLen * Mathf.Tau / (w.Speed > 2 ? 1.7f : 1.25f);
                var walk = Pose.Walk(w.Phase);
                if (man.CarryingBricks) walk = walk.WithArms(Pose.HoldChest);
                else if (man.CarryingPlank) walk = walk with { RShoulder = 165, RShoulderOut = 10, RElbow = 150 };
                if (w.Speed > 2) walk = walk with { Torso = -14 };
                man.Snap(walk);
                break;
            }
            case State.Pick:
                w.Timer -= dt;
                man.Target = Pose.PickUp;
                man.Speed = 5;
                if (w.Timer <= 0)
                {
                    bool plank = _activity == BuilderActivity.Building && w.Index % 2 == 1;
                    man.CarryingPlank = plank;
                    man.CarryingBricks = !plank;
                    PickWorkPlace(w);
                    GoTo(w, w.WorkAt with { Y = 0 }, State.Work, 1.2f);
                }
                break;
            case State.Work:
                w.Timer -= dt;
                w.Phase += dt * 4.2f;
                man.Snap(Pose.Hammer(w.Phase + w.Index, kneel: !w.Up && w.Index % 3 == 2));
                if (w.Timer <= 0)
                {
                    Climb(w, false);
                    man.HoldingHammer = false;
                    GoTo(w, PileSpot(w), State.Pick, 1.4f);
                }
                break;
            case State.Shelter:
                man.Target = Pose.Cover;
                man.Speed = 6;
                man.Face(man.Position + Vector3.Back);
                break;
            case State.Idle:
                man.Target = w.Index % 2 == 0 ? Pose.HandsOnHips : Pose.Stand;
                man.Speed = 3;
                man.Face(Vector3.Zero);
                break;
        }
    }

    private void Arrive(Worker w)
    {
        w.State = w.After;
        switch (w.State)
        {
            case State.Pick:
                w.Timer = 1.4f + w.Index * 0.2f;
                w.Man.Face(YardLayout.Pile);
                break;
            case State.Work:
                w.Man.CarryingBricks = false;
                w.Man.CarryingPlank = false;
                w.Man.HoldingHammer = true;
                w.Timer = 6f + w.Index;
                if (w.WorkAt.Y > 0.1f) Climb(w, true);
                w.Man.Face(w.WorkFace);
                break;
        }
    }

    private void PickWorkPlace(Worker w)
    {
        if (_activity == BuilderActivity.Building)
        {
            var along = new Vector3(-_site.inward.Z, 0, _site.inward.X);
            float a = (w.Index - 1) * 1.5f;
            bool up = w.Index == 1;
            var at = _site.at + along * a + _site.inward * (up ? 0.9f : 2.9f);
            if (up) at.Y = ScaffoldModel.PlatformY;
            w.WorkAt = at;
            w.WorkFace = (at - _site.inward * 3) with { Y = at.Y };
        }
        else
        {
            var spot = YardLayout.DamageSpots[(w.Index + (int)(w.Phase * 7) % 2) % _repairSpots];
            var along = new Vector3(-spot.inward.Z, 0, spot.inward.X);
            var at = spot.at + spot.inward * 2.6f + along * ((w.Index % 3) - 1) * 1.1f;
            w.WorkAt = at;
            w.WorkFace = spot.at + along * ((w.Index % 3) - 1) * 1.1f;
        }
    }
}
