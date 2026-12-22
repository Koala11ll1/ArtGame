using System;
using System.Collections.Generic;
using Artillery.Core;
using Godot;
using NightArtillery.Client.Models;

namespace NightArtillery.Client.Siege;

/// <summary>What moves on a map: chandeliers, bells and loads that fall when their rope is shot through, and the outpost's flag.</summary>
public partial class SiegeMapView
{
    private sealed class Hanging
    {
        public required Block Block;
        public required Node3D Thing;
        public required MeshInstance3D Rope;
        public Vector3 Rest, Floor;
        public float Speed;
        public bool Falling, Lies;
    }

    private readonly Dictionary<int, Hanging> _hanging = new();
    /// <summary>Told where something heavy came down.</summary>
    public Action<Vector3>? Landed;
    private SiegeMatch? _match;
    private Node3D _cloth = null!, _pole = null!;
    private StandardMaterial3D _clothMat = null!;
    private float _wave;

    public void Follow(SiegeMatch match) => _match = match;

    private void Dangers()
    {
        for (int i = 0; i < _p.Blocks.Count; i++)
        {
            var k = _p.Blocks[i];
            if (!k.Heavy) continue;
            var body = new MeshBuilder();
            float half = (float)k.Size.Y / 2, r = (float)k.Size.X / 2;
            switch (k.Stuff)
            {
                case Stuff.Chandelier: Chandelier(body, 0, r * 0.8, 0, r * 0.8f, r); break;
                case Stuff.Bell: Bell(body, half, r); break;
                case Stuff.Load when _p.Id == SiegeMapId.Stronghold: Rocks(body, half, r); break;
                default: Bales(body, half, r); break;
            }
            // Up to whatever it hangs from
            double top = _p.Ray(k.Middle with { Y = k.Max.Y + 0.05 }, new(0, 1, 0), 20) is { } hit ? k.Max.Y + 0.05 + hit.Distance : k.Max.Y + 3;
            var rope = new MeshBuilder();
            rope.Tube(k.Stuff == Stuff.Load ? "wood_dark" : "metal_dark", V(k.Middle.X, k.Max.Y - (k.Stuff == Stuff.Chandelier ? 0.1 : 0), k.Middle.Z), V(k.Middle.X, top, k.Middle.Z), 0.045f, 0.045f, 6);
            bool inside = k.Stuff == Stuff.Chandelier;
            MeshInstance3D Node(MeshBuilder b) => new() { Mesh = b.Build(Mats), VisibilityRangeEnd = inside ? (float)InsideSight : 0 };
            var h = new Hanging
            {
                Block = k, Thing = Node(body), Rope = Node(rope), Rest = k.Middle.ToGd(),
                Floor = V(k.Middle.X, _p.FloorAt(k.Middle.X, k.Middle.Z, k.Min.Y) + k.Size.Y / 2, k.Middle.Z),
            };
            h.Thing.Position = h.Rest;
            AddChild(h.Thing);
            AddChild(h.Rope);
            _hanging[i] = h;
            // Joined in the middle of a battle: it already lies there
            if (_p.Stands(i)) continue;
            h.Rope.Visible = false;
            h.Thing.Position = h.Floor;
            h.Lies = true;
        }
    }

    private static void Bell(MeshBuilder b, float half, float r)
    {
        var o = new Vector3(0, -half, 0);
        b.Cylinder("brass", o, r, r * 0.92f, half * 0.2f, 28, capTop: false);
        b.Cylinder("brass", o + Vector3.Up * half * 0.2f, r * 0.92f, r * 0.68f, half * 0.4f, 28, capTop: false);
        b.Cylinder("brass", o + Vector3.Up * half * 0.6f, r * 0.68f, r * 0.55f, half * 0.7f, 28, capTop: false);
        b.Cylinder("brass", o + Vector3.Up * half * 1.3f, r * 0.55f, r * 0.2f, half * 0.35f, 28);
        b.Torus("brass", o + Vector3.Up * half * 0.12f, r * 0.97f, 0.05f, 28, 6);
        b.Torus("brass", o + Vector3.Up * half * 0.66f, r * 0.68f, 0.035f, 28, 6);
        b.Cylinder("metal_dark", o + Vector3.Up * half * 1.6f, 0.12f, 0.12f, half * 0.4f, 8);
        b.Sphere("metal_dark", o + Vector3.Up * 0.05f, Vector3.One * 0.2f, 6, 10);
    }

    private static void Bales(MeshBuilder b, float half, float r)
    {
        // Sacks and a crate on a pallet, in a sling
        b.Box("wood_dark", new Vector3(0, -half + 0.08f, 0), new Vector3(r * 2, 0.16f, r * 2), true);
        b.Box("wood", new Vector3(-r * 0.35f, -half + 0.72f, -r * 0.3f), new Vector3(r * 1.1f, 1.1f, r * 1.1f), true);
        foreach (var (x, y, z) in new[] { (0.6f, 0.4f, -0.5f), (0.55f, 0.4f, 0.45f), (-0.45f, 0.4f, 0.65f), (0.58f, 0.85f, 0) }) b.Sphere("sandbag", new Vector3(x * r, -half + y, z * r), new Vector3(0.45f, 0.28f, 0.42f), 6, 10);
        foreach (int x in new[] { -1, 1 })
            foreach (int z in new[] { -1, 1 }) b.Tube("linen", new Vector3(x * r * 0.95f, -half + 0.16f, z * r * 0.95f), new Vector3(0, half, 0), 0.03f, 0.03f, 5);
    }

    private static void Rocks(MeshBuilder b, float half, float r)
    {
        b.Box("wood_dark", new Vector3(0, -half + 0.1f, 0), new Vector3(r * 2, 0.2f, r * 2), true);
        var rng = new Random(5);
        for (int i = 0; i < 16; i++)
        {
            float s = 0.34f + (float)rng.NextDouble() * 0.22f;
            b.Sphere("rock", new Vector3((i % 3 - 1) * r * 0.56f, -half + 0.45f + i / 9 * 0.6f, (i / 3 % 3 - 1) * r * 0.56f), new Vector3(s, s * 0.8f, s * 1.1f), 4, 7);
        }
        foreach (int x in new[] { -1, 1 })
            foreach (int z in new[] { -1, 1 })
            {
                b.Box("wood_dark", new Vector3(x * (r - 0.07f), -half + 0.75f, z * (r - 0.07f)), new Vector3(0.14f, 1.3f, 0.14f), true);
                b.Tube("metal_dark", new Vector3(x * (r - 0.07f), -half + 1.4f, z * (r - 0.07f)), new Vector3(0, half, 0), 0.03f, 0.03f, 5);
            }
        foreach (int e in new[] { -1, 1 })
            foreach (float y in new[] { 0.55f, 1.2f })
            {
                b.Box("wood", new Vector3(0, -half + y, e * (r - 0.05f)), new Vector3(r * 2, 0.14f, 0.07f), true);
                b.Box("wood", new Vector3(e * (r - 0.05f), -half + y, 0), new Vector3(0.07f, 0.14f, r * 2), true);
            }
    }

    private static void Fall(Hanging h, bool fell, double floor)
    {
        h.Rope.Visible = !fell;
        (h.Falling, h.Lies, h.Speed) = (fell, false, 0);
        if (fell) { h.Floor.Y = (float)(floor + h.Block.Size.Y / 2); return; }
        h.Thing.Visible = true;
        h.Thing.Position = h.Rest;
        h.Thing.Rotation = Vector3.Zero;
    }

    private void Move(float dt)
    {
        _wave += dt;
        foreach (var h in _hanging.Values)
        {
            if (!h.Falling)
            {
                if (!h.Lies) h.Thing.Rotation = new Vector3(Mathf.Sin(_wave * 0.9f + h.Rest.X) * 0.02f, 0, Mathf.Sin(_wave * 1.1f + h.Rest.Z) * 0.02f);
                continue;
            }
            h.Speed += (float)Balance.BodyGravity * dt;
            h.Thing.Position += Vector3.Down * h.Speed * dt;
            if (h.Thing.Position.Y > h.Floor.Y) continue;
            h.Thing.Position = h.Floor;
            h.Thing.Rotation = new Vector3(0.12f, 0, 0.16f);
            (h.Falling, h.Lies) = (false, true);
            Landed?.Invoke(h.Floor + Vector3.Down * (float)h.Block.Size.Y / 2);
        }
        if (_match == null) return;
        _pole.Position = _pole.Position with { Y = Mathf.MoveToward(_pole.Position.Y, (float)_p.OutpostNow.Y, dt * 9) };
        // The flag is as high as its owner holds the place
        float taken = (float)_match.OutpostTaken, up = _match.OutpostOf == SiegeSide.Attack ? taken : 1 - taken;
        _clothMat.AlbedoColor = SiegeModels.ColorOf(_match.OutpostOf).Lightened(0.1f);
        _cloth.Position = _cloth.Position with { Y = Mathf.Lerp(1.6f, 4.4f, up) };
        _cloth.Rotation = new Vector3(0, 0.5f + Mathf.Sin(_wave * 1.7f) * 0.22f, Mathf.Sin(_wave * 2.9f) * 0.04f);
    }

    private void Flag()
    {
        var root = _pole = new Node3D { Position = _p.OutpostNow.ToGd() };
        AddChild(root);
        var b = new MeshBuilder();
        b.Cylinder("stone_dark", Vector3.Zero, 0.55f, 0.45f, 0.22f, 10);
        b.Cylinder("wood_dark", Vector3.Up * 0.2f, 0.07f, 0.05f, 5.2f, 8);
        b.Sphere("brass", Vector3.Up * 5.45f, Vector3.One * 0.11f, 6, 8);
        root.AddChild(new MeshInstance3D { Mesh = b.Build(Mats) });
        _clothMat = new StandardMaterial3D { CullMode = BaseMaterial3D.CullModeEnum.Disabled, Roughness = 0.9f, EmissionEnabled = true, Emission = new Color(0.12f, 0.12f, 0.12f), VertexColorUseAsAlbedo = true };
        root.AddChild(_cloth = new Node3D { Position = Vector3.Up * 4.4f });
        // Folds are part of the shape; it turns as a whole in the wind
        var cloth = new MeshBuilder();
        const int n = 10;
        const float w = 1.9f, h = 0.6f;
        static float Fold(int i) => Mathf.Sin(i * 0.95f) * 0.09f * i / n;
        for (int i = 0; i < n; i++)
        {
            float a = 0.06f + w * i / n, c = 0.06f + w * (i + 1) / n;
            cloth.Quad("flag", new Vector3(a, h, Fold(i)), new Vector3(a, -h, Fold(i)), new Vector3(c, -h, Fold(i + 1)), new Vector3(c, h, Fold(i + 1)), Vector2.Zero, Vector2.Down, Vector2.One, Vector2.Right);
        }
        _cloth.AddChild(new MeshInstance3D { Mesh = cloth.Build(new Dictionary<string, Material> { ["flag"] = _clothMat }) });
    }

    /// <summary>Two poles and rungs, leaning.</summary>
    private static void Ladder(MeshBuilder b, Flight f)
    {
        bool x = f.Up is Climb.East or Climb.West;
        double mid = x ? (f.Z0 + f.Z1) / 2 : (f.X0 + f.X1) / 2;
        var (from, to) = f.Up switch { Climb.North => (f.Z1, f.Z0), Climb.South => (f.Z0, f.Z1), Climb.West => (f.X1, f.X0), _ => (f.X0, f.X1) };
        Vector3 P(double t, double side) => x ? V(from + (to - from) * t, f.Y0 + (f.Y1 - f.Y0) * t - 0.05, mid + side) : V(mid + side, f.Y0 + (f.Y1 - f.Y0) * t - 0.05, from + (to - from) * t);
        foreach (double side in new[] { -0.5, 0.5 }) b.Tube("wood_dark", P(0, side), P(1, side) + Vector3.Up * 0.05f, 0.07f, 0.06f, 7);
        int n = (int)((f.Y1 - f.Y0) / 0.34);
        for (int i = 1; i <= n; i++) b.Tube("wood", P((double)i / (n + 0.4), -0.56), P((double)i / (n + 0.4), 0.56), 0.045f, 0.045f, 6);
    }
}
