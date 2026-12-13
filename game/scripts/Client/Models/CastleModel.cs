using System;
using Artillery.Core;
using Godot;

namespace NightArtillery.Client.Models;

/// <summary>
/// Procedural castle: curtain walls, four round towers, gatehouse, keep, hall, braziers.
/// Origin = base center on the ground; the weapon pit sits in the middle of the courtyard.
/// Footprint ≈ 47 m, inside the 30 m damage radius visually.
/// </summary>
public static class CastleModel
{
    public const float Half = 19f;
    public const float WallH = 8f;
    public const float WallT = 2.4f;
    public const float TowerR = 4.2f;
    public const float TowerH = 12.5f;

    public static Node3D Build(Color team, ulong variantSeed = 0, PlayerLook look = default)
    {
        var root = new Node3D { Name = "Castle" };
        var mats = Materials.ForCastle(team, look);
        var b = new MeshBuilder();
        var rng = new Random((int)(variantSeed % int.MaxValue));

        BuildWalls(b);
        foreach (var (sx, sz) in new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) })
        {
            bool roofed = rng.NextDouble() < 0.75;
            if (look.Towers != TowerStyle.Mixed) roofed = look.Towers != TowerStyle.Flat;
            BuildTower(b, new Vector3(sx * Half, 0, sz * Half), roofed, look.Towers == TowerStyle.Spire ? 13f : 7.5f);
        }
        BuildGatehouse(b);
        BuildKeep(b, new Vector3(-10.5f, 0, -10.5f));
        BuildHall(b, new Vector3(11f, 0, -11.5f));
        BuildYard(b, rng);
        BuildPit(b);
        BuildMasonryDetails(b, rng);

        var mesh = new MeshInstance3D { Name = "CastleMesh", Mesh = b.Build(mats) };
        root.AddChild(mesh);

        // Fire light: braziers in the yard and torches at the gate.
        foreach (var p in new[] { new Vector3(-10, 0, 9), new Vector3(10, 0, 9), new Vector3(-4, 0, -6.5f), new Vector3(13, 0, 1) })
            AddBrazier(root, p);
        AddTorch(root, new Vector3(-2.6f, 4.6f, Half + 3.6f));
        AddTorch(root, new Vector3(2.6f, 4.6f, Half + 3.6f));

        AddBanner(root, new Vector3(-10.5f, 22.5f, -10.5f), mats, look.Banner);
        return root;
    }

    private static void BuildWalls(MeshBuilder b)
    {
        float inner = Half - TowerR + 0.6f;
        // North, South (with a gap for the gatehouse), East, West
        b.Box("stone", new Vector3(0, WallH / 2 - 1, -Half), new Vector3(inner * 2, WallH + 2, WallT));
        b.Box("stone", new Vector3(0, WallH / 2 - 1, Half), new Vector3(inner * 2, WallH + 2, WallT));
        b.Box("stone", new Vector3(-Half, WallH / 2 - 1, 0), new Vector3(WallT, WallH + 2, inner * 2));
        b.Box("stone", new Vector3(Half, WallH / 2 - 1, 0), new Vector3(WallT, WallH + 2, inner * 2));

        // Battlements on the outer edge, a low parapet on the inner edge
        float o = Half + WallT / 2 - 0.35f, i = Half - WallT / 2 + 0.2f;
        // Wall tops are at WallH: battlements and parapet stand on them so the guards are covered to the chest.
        b.Merlons("stone", new Vector3(-inner, 0, -o), new Vector3(inner, 0, -o), WallH, 0.7f);
        b.Merlons("stone", new Vector3(-inner, 0, o), new Vector3(-5, 0, o), WallH, 0.7f);
        b.Merlons("stone", new Vector3(5, 0, o), new Vector3(inner, 0, o), WallH, 0.7f);
        b.Merlons("stone", new Vector3(-o, 0, -inner), new Vector3(-o, 0, inner), WallH, 0.7f);
        b.Merlons("stone", new Vector3(o, 0, -inner), new Vector3(o, 0, inner), WallH, 0.7f);
        b.Box("stone", new Vector3(0, WallH + 0.35f, -i), new Vector3(inner * 2, 0.7f, 0.4f));
        b.Box("stone", new Vector3(-i, WallH + 0.35f, 0), new Vector3(0.4f, 0.7f, inner * 2));
        b.Box("stone", new Vector3(i, WallH + 0.35f, 0), new Vector3(0.4f, 0.7f, inner * 2));

        // Buttresses on the outside
        for (int k = -1; k <= 1; k += 2)
        {
            b.Box("stone_dark", new Vector3(k * 8, 1.5f, -Half - WallT / 2 - 0.5f), new Vector3(1.6f, 5, 1.2f));
            b.Box("stone_dark", new Vector3(-Half - WallT / 2 - 0.5f, 1.5f, k * 8), new Vector3(1.2f, 5, 1.6f));
            b.Box("stone_dark", new Vector3(Half + WallT / 2 + 0.5f, 1.5f, k * 8), new Vector3(1.2f, 5, 1.6f));
        }
        // Arrow slits
        for (int k = -2; k <= 2; k++)
        {
            if (k == 0) continue;
            b.Box("dark", new Vector3(k * 5.5f, 4.5f, -Half - WallT / 2 - 0.01f), new Vector3(0.25f, 1.4f, 0.05f));
            b.Box("dark", new Vector3(-Half - WallT / 2 - 0.01f, 4.5f, k * 5.5f), new Vector3(0.05f, 1.4f, 0.25f));
            b.Box("dark", new Vector3(Half + WallT / 2 + 0.01f, 4.5f, k * 5.5f), new Vector3(0.05f, 1.4f, 0.25f));
        }
    }

    private static void BuildTower(MeshBuilder b, Vector3 c, bool roofed, float roofH)
    {
        const int seg = 18;
        b.Cylinder("stone", c + Vector3.Down * 2, TowerR + 0.5f, TowerR, 3.0f, seg, capTop: false);
        b.Cylinder("stone", c + Vector3.Up * 1, TowerR, TowerR, TowerH - 1, seg, capTop: true);
        // Doorways from the wall walks into the tower.
        foreach (var dir in new[] { new Vector3(-Mathf.Sign(c.X), 0, 0), new Vector3(0, 0, -Mathf.Sign(c.Z)) })
        {
            var d = c + dir * (TowerR + 0.02f) + Vector3.Up * (WallH + 1.15f);
            var size = dir.X != 0 ? new Vector3(0.08f, 2.3f, 1.3f) : new Vector3(1.3f, 2.3f, 0.08f);
            b.Box("dark", d, size);
            b.Box("stone_dark", d + Vector3.Up * 1.25f + dir * 0.06f, dir.X != 0 ? new Vector3(0.2f, 0.25f, 1.7f) : new Vector3(1.7f, 0.25f, 0.2f));
        }
        // Corbelled top ring
        b.Cylinder("stone_dark", c + Vector3.Up * (TowerH - 0.6f), TowerR, TowerR + 0.6f, 0.6f, seg, capTop: false);
        b.Cylinder("stone", c + Vector3.Up * TowerH, TowerR + 0.6f, TowerR + 0.6f, 0.5f, seg, capTop: true);
        // Merlons around the rim
        int count = 12;
        for (int k = 0; k < count; k++)
        {
            float a = Mathf.Tau * k / count;
            var p = c + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * (TowerR + 0.25f);
            b.BoxRotated("stone", new Vector3(p.X, TowerH + 1.1f, p.Z), new Vector3(1.0f, 1.2f, 0.6f), -a + Mathf.Pi / 2);
        }
        // Slit windows, some lit
        for (int k = 0; k < 3; k++)
        {
            float a = Mathf.Tau * (k + 0.5f) / 3 + c.X * 0.1f;
            var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
            var p = c + dir * (TowerR + 0.02f);
            b.BoxRotated(k == 0 ? "window" : "dark", new Vector3(p.X, 6.5f + k * 1.5f, p.Z), new Vector3(0.35f, 1.3f, 0.08f), -a + Mathf.Pi / 2);
        }
        if (roofed)
        {
            b.Cylinder("roof_slate", c + Vector3.Up * (TowerH + 0.4f), TowerR + 0.3f, 0.0f, roofH, seg, capTop: false);
            b.Tube("metal_dark", c + Vector3.Up * (TowerH + roofH + 0.1f), c + Vector3.Up * (TowerH + roofH + 1.7f), 0.06f, 0.02f, 6);
        }
    }

    private static void BuildGatehouse(MeshBuilder b)
    {
        float z = Half;
        foreach (int s in new[] { -1, 1 })
        {
            var c = new Vector3(s * 4.3f, 0, z + 0.6f);
            b.Box("stone", c + new Vector3(0, 6, 0), new Vector3(4.2f, 16, 5.2f));
            b.Merlons("stone", c + new Vector3(-2.1f, 0, 2.3f), c + new Vector3(2.1f, 0, 2.3f), 14, 0.6f, 0.9f, 0.7f);
            b.Merlons("stone", c + new Vector3(-2.1f, 0, -2.3f), c + new Vector3(2.1f, 0, -2.3f), 14, 0.6f, 0.9f, 0.7f);
            b.Box("window", c + new Vector3(s * -0.6f, 9.5f, 2.62f), new Vector3(0.5f, 1.0f, 0.05f));
        }
        // Gate block over the passage
        b.Box("stone", new Vector3(0, 9.5f, z + 0.6f), new Vector3(4.4f, 9, 5.2f));
        b.Merlons("stone", new Vector3(-2.2f, 0, z + 2.9f), new Vector3(2.2f, 0, z + 2.9f), 14, 0.6f, 0.9f, 0.7f);
        // Dark passage and the wooden gate
        b.Box("dark", new Vector3(0, 2.5f, z + 0.6f), new Vector3(4.4f, 5.0f, 5.0f));
        b.Box("wood_dark", new Vector3(0, 2.5f, z + 2.4f), new Vector3(4.0f, 5.0f, 0.25f));
        for (int k = 0; k < 3; k++)
            b.Box("metal_dark", new Vector3(0, 0.9f + k * 1.6f, z + 2.56f), new Vector3(4.0f, 0.12f, 0.05f));
        // Portcullis teeth
        for (int k = -3; k <= 3; k++)
            b.Box("metal_dark", new Vector3(k * 0.55f, 4.85f, z + 3.0f), new Vector3(0.08f, 0.5f, 0.08f));
        // Wooden hoardings above the gate
        b.Box("wood", new Vector3(0, 12.2f, z + 3.6f), new Vector3(4.6f, 1.2f, 1.4f));
        b.PyramidRoof("roof", new Vector3(0, 12.8f, z + 3.6f), 2.6f, 0.9f, 1.0f);
    }

    private static void BuildKeep(MeshBuilder b, Vector3 c)
    {
        const float h = 19f, w = 10f;
        b.Box("stone", c + new Vector3(0, h / 2 - 1, 0), new Vector3(w, h + 2, w));
        b.Box("stone_dark", c + new Vector3(0, 0.6f, 0), new Vector3(w + 1.2f, 3.2f, w + 1.2f));
        // Corbel + battlements
        b.Box("stone_dark", c + new Vector3(0, h - 0.3f, 0), new Vector3(w + 1.0f, 0.6f, w + 1.0f));
        float e = w / 2 + 0.2f;
        b.Merlons("stone", c + new Vector3(-e, 0, -e), c + new Vector3(e, 0, -e), h, 0.6f);
        b.Merlons("stone", c + new Vector3(-e, 0, e), c + new Vector3(e, 0, e), h, 0.6f);
        b.Merlons("stone", c + new Vector3(-e, 0, -e), c + new Vector3(-e, 0, e), h, 0.6f);
        b.Merlons("stone", c + new Vector3(e, 0, -e), c + new Vector3(e, 0, e), h, 0.6f);
        // Corner turret with a pointy roof
        var t = c + new Vector3(w / 2, 0, w / 2);
        b.Cylinder("stone", t + Vector3.Up * (h - 4), 1.0f, 1.6f, 4.0f, 12, capTop: false);
        b.Cylinder("stone", t + Vector3.Up * h, 1.6f, 1.6f, 2.5f, 12);
        b.Cylinder("roof_slate", t + Vector3.Up * (h + 2.5f), 1.9f, 0, 4.5f, 12, capTop: false);
        // Windows (lit and dark) on every face
        for (int floor = 0; floor < 3; floor++)
        {
            float y = 5.5f + floor * 4.5f;
            for (int k = -1; k <= 1; k += 2)
            {
                string m1 = (floor + k) % 3 == 0 ? "window" : "dark";
                string m2 = (floor * 2 + k) % 4 == 1 ? "window" : "dark";
                b.Box(m1, c + new Vector3(k * 2.2f, y, w / 2 + 0.03f), new Vector3(0.7f, 1.5f, 0.08f));
                b.Box(m2, c + new Vector3(w / 2 + 0.03f, y, k * 2.2f), new Vector3(0.08f, 1.5f, 0.7f));
                b.Box("dark", c + new Vector3(k * 2.2f, y, -w / 2 - 0.03f), new Vector3(0.7f, 1.5f, 0.08f));
                b.Box(floor == 1 && k == 1 ? "window" : "dark", c + new Vector3(-w / 2 - 0.03f, y, k * 2.2f), new Vector3(0.08f, 1.5f, 0.7f));
                // Stone sills
                b.Box("stone_dark", c + new Vector3(k * 2.2f, y - 0.85f, w / 2 + 0.12f), new Vector3(0.95f, 0.15f, 0.25f));
            }
        }
        // Door with stairs
        b.Box("wood_dark", c + new Vector3(0, 3.6f, w / 2 + 0.05f), new Vector3(1.6f, 2.6f, 0.12f));
        for (int s = 0; s < 6; s++)
        {
            float hgt = (s + 1) * 0.4f;
            b.Box("stone_dark", c + new Vector3(0, hgt / 2, w / 2 + 0.35f + (5 - s) * 0.5f), new Vector3(2.0f, hgt, 0.5f));
        }
        // Flag pole
        b.Tube("metal_dark", c + Vector3.Up * h, c + Vector3.Up * (h + 6), 0.07f, 0.05f, 6);
    }

    private static void BuildHall(MeshBuilder b, Vector3 c)
    {
        b.Box("stone", c + new Vector3(0, 2.5f, 0), new Vector3(8, 7, 6.5f));
        b.PyramidRoof("roof", c + new Vector3(0, 6, 0), 4.6f, 3.8f, 3.6f);
        b.Box("wood_dark", c + new Vector3(-1.5f, 1.4f, 3.3f), new Vector3(1.4f, 2.4f, 0.1f));
        b.Box("window", c + new Vector3(1.6f, 3.2f, 3.27f), new Vector3(0.9f, 1.0f, 0.06f));
        b.Box("window", c + new Vector3(-4.03f, 3.2f, 0.5f), new Vector3(0.06f, 1.0f, 0.9f));
        // Chimney
        b.Box("stone_dark", c + new Vector3(2.4f, 8.0f, -1.2f), new Vector3(0.9f, 3.5f, 0.9f));
    }

    /// <summary>
    /// Plinths, string courses, corbels, quoins and putlog holes: small relief that breaks up the big wall boxes
    /// without changing the footprint.
    /// </summary>
    private static void BuildMasonryDetails(MeshBuilder b, Random rng)
    {
        float inner = Half - TowerR + 0.6f;
        float face = Half + WallT / 2;
        // Each outer wall as (direction along the wall, outward normal); the south wall has the gate in the middle.
        var walls = new[] { (Vector3.Right, Vector3.Forward), (Vector3.Right, Vector3.Back), (Vector3.Back, Vector3.Left), (Vector3.Back, Vector3.Right) };
        foreach (var (along, outward) in walls)
        {
            bool south = outward == Vector3.Back;
            var size = new Vector3(Mathf.Abs(along.X), 0, Mathf.Abs(along.Z));
            var thick = new Vector3(Mathf.Abs(outward.X), 0, Mathf.Abs(outward.Z));
            // Battered plinth and a string course two thirds up.
            b.Box("stone_dark", outward * (face + 0.25f) + Vector3.Up * 0.3f, size * inner * 2 + thick * 0.7f + Vector3.Up * 2.2f);
            b.Box("stone_dark", outward * (face + 0.08f) + Vector3.Up * (WallH - 2.6f), size * inner * 2 + thick * 0.25f + Vector3.Up * 0.25f);
            // Corbels under the battlements.
            for (float t = -inner + 0.6f; t < inner - 0.3f; t += 1.4f)
            {
                if (south && Mathf.Abs(t) < 7.2f) continue;
                b.Box("stone_dark", along * t + outward * (face + 0.15f) + Vector3.Up * (WallH - 0.45f), size * 0.45f + thick * 0.35f + Vector3.Up * 0.5f);
            }
            // Putlog holes left from the scaffolding.
            for (int k = 0; k < 9; k++)
            {
                float t = -inner + 2 + (float)rng.NextDouble() * (inner * 2 - 4);
                if (south && Mathf.Abs(t) < 7.5f) continue;
                float y = 2.5f + (int)(rng.NextDouble() * 3) * 1.7f;
                b.Box("dark", along * t + outward * (face + 0.005f) + Vector3.Up * y, size * 0.22f + thick * 0.02f + Vector3.Up * 0.22f);
            }
        }
        // Tower plinth rings and string courses.
        foreach (var (sx, sz) in new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) })
        {
            var c = new Vector3(sx * Half, 0, sz * Half);
            b.Cylinder("stone_dark", c + Vector3.Up * 1.0f, TowerR + 0.15f, TowerR + 0.02f, 0.35f, 18, capTop: false);
            b.Cylinder("stone_dark", c + Vector3.Up * (WallH - 2.6f), TowerR + 0.12f, TowerR + 0.12f, 0.25f, 18, capTop: false);
        }
        // Keep quoins: alternating long and short corner stones.
        var keep = new Vector3(-10.5f, 0, -10.5f);
        const float kw = 5f;
        foreach (var (sx, sz) in new[] { (-1, -1), (1, -1), (-1, 1) })
            for (int k = 0; k < 16; k++)
            {
                float y = 2.6f + k * 1.0f;
                bool longX = k % 2 == 0;
                var c = keep + new Vector3(sx * (kw + 0.04f), y, sz * (kw + 0.04f));
                var off = longX ? new Vector3(-sx * 0.55f, 0, 0) : new Vector3(0, 0, -sz * 0.55f);
                b.Box("stone_dark", c + off, longX ? new Vector3(1.2f, 0.9f, 0.14f) : new Vector3(0.14f, 0.9f, 1.2f));
            }
        // Timber framing on the hall's gable side and a lean-to over its door.
        var hall = new Vector3(11f, 0, -11.5f);
        foreach (float x in new[] { -3.6f, -0.8f, 0.8f, 3.6f })
            b.Box("wood_dark", hall + new Vector3(x, 3.5f, 3.28f), new Vector3(0.22f, 4.6f, 0.08f));
        b.Box("wood_dark", hall + new Vector3(0, 4.6f, 3.29f), new Vector3(7.6f, 0.2f, 0.08f));
        b.BoxRotated("roof", hall + new Vector3(-1.5f, 2.95f, 3.75f), new Vector3(2.2f, 0.12f, 1.1f), 0);
        b.Tube("wood_dark", hall + new Vector3(-2.5f, 0, 4.2f), hall + new Vector3(-2.5f, 2.9f, 4.2f), 0.08f, 0.08f, 6);
        b.Tube("wood_dark", hall + new Vector3(-0.5f, 0, 4.2f), hall + new Vector3(-0.5f, 2.9f, 4.2f), 0.08f, 0.08f, 6);
    }

    private static void BuildYard(MeshBuilder b, Random rng)
    {
        // Paved courtyard slightly above the terrain so it never z-fights
        b.Box("paving", new Vector3(0, -0.4f + 0.06f, 0), new Vector3(Half * 2 - 1, 0.8f, Half * 2 - 1));
        // Stairs up to the walls
        for (int s = 0; s < 8; s++)
            b.Box("stone_dark", new Vector3(-Half + 2.2f, 0.5f + s * 0.95f, 4 + s * 0.9f), new Vector3(2.0f, 1.0f, 0.9f));

        // Barrels and crates
        for (int k = 0; k < 7; k++)
        {
            var p = new Vector3(-14 + (float)rng.NextDouble() * 4, 0, 10 + (float)rng.NextDouble() * 5);
            b.Cylinder("wood", p, 0.42f, 0.42f, 1.1f, 10);
            b.Torus("metal_dark", p + Vector3.Up * 0.2f, 0.43f, 0.03f, 12, 4);
            b.Torus("metal_dark", p + Vector3.Up * 0.9f, 0.43f, 0.03f, 12, 4);
        }
        for (int k = 0; k < 6; k++)
        {
            var p = new Vector3(11 + (float)rng.NextDouble() * 5, 0, 8 + (float)rng.NextDouble() * 7);
            float s = 0.8f + (float)rng.NextDouble() * 0.5f;
            b.BoxRotated("wood", p + Vector3.Up * (s / 2), new Vector3(s, s, s), (float)rng.NextDouble());
        }
        // Hay cart
        b.Box("wood", new Vector3(-12, 1.1f, -1), new Vector3(2.2f, 0.3f, 4.0f));
        b.Box("sandbag", new Vector3(-12, 1.7f, -1), new Vector3(2.0f, 0.9f, 3.6f));
        foreach (int s in new[] { -1, 1 })
        {
            var saved = b.Xform;
            b.Xform = b.Xform * new Transform3D(new Basis(Vector3.Forward, Mathf.Pi / 2), new Vector3(-12 + s * 1.2f, 0.7f, -1));
            b.Torus("wood_dark", Vector3.Zero, 0.65f, 0.08f, 16, 5);
            b.Xform = saved;
        }
    }

    /// <summary>Sandbag ring around the weapon in the middle of the yard.</summary>
    private static void BuildPit(MeshBuilder b)
    {
        const float r = 5.6f;
        for (int layer = 0; layer < 3; layer++)
        {
            int count = 34 - layer * 2;
            for (int k = 0; k < count; k++)
            {
                float a = Mathf.Tau * (k + layer * 0.5f) / count;
                // Leave an opening at the back (south) for the crew
                float deg = Mathf.RadToDeg(a);
                if (deg > 70 && deg < 110) continue;
                var p = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * (r - layer * 0.12f);
                var saved = b.Xform;
                b.Xform = b.Xform * new Transform3D(new Basis(Vector3.Up, -a), p + Vector3.Up * (0.18f + layer * 0.3f));
                b.Sphere("sandbag", Vector3.Zero, new Vector3(0.22f, 0.17f, 0.55f), 5, 8);
                b.Xform = saved;
            }
        }
        // Ammo boxes
        for (int k = 0; k < 4; k++)
            b.Box("metal", new Vector3(3.2f + (k % 2) * 0.75f, 0.2f + (k / 2) * 0.4f, 3.2f), new Vector3(0.7f, 0.4f, 0.45f));
        b.Box("wood", new Vector3(-3.4f, 0.35f, 3.0f), new Vector3(1.2f, 0.7f, 0.8f));
    }

    private static void AddBrazier(Node3D root, Vector3 p)
    {
        var b = new MeshBuilder();
        b.Cylinder("stone_dark", p, 0.45f, 0.35f, 1.3f, 8);
        b.Cylinder("metal_dark", p + Vector3.Up * 1.3f, 0.35f, 0.6f, 0.4f, 10, capTop: false, capBottom: true);
        b.Sphere("flame", p + Vector3.Up * 1.75f, new Vector3(0.38f, 0.5f, 0.38f), 5, 8);
        root.AddChild(new MeshInstance3D { Mesh = b.Build(Materials.All), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        root.AddChild(new FireLight { Position = p + Vector3.Up * 2.6f, OmniRange = 16f, LightEnergy = 2.4f });
    }

    private static void AddTorch(Node3D root, Vector3 p)
    {
        var b = new MeshBuilder();
        b.Tube("wood_dark", p + new Vector3(0, -0.7f, -0.3f), p + new Vector3(0, 0.1f, 0.1f), 0.06f, 0.08f, 6);
        b.Sphere("flame", p + new Vector3(0, 0.3f, 0.15f), new Vector3(0.16f, 0.3f, 0.16f), 4, 6);
        root.AddChild(new MeshInstance3D { Mesh = b.Build(Materials.All), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        root.AddChild(new FireLight { Position = p + new Vector3(0, 0.6f, 0.8f), OmniRange = 11f, LightEnergy = 1.8f });
    }

    private static void AddBanner(Node3D root, Vector3 top, System.Collections.Generic.IReadOnlyDictionary<string, Material> mats, BannerStyle style)
    {
        var b = new MeshBuilder();
        // Swallow-tail banner hanging from the pole
        var a = top + new Vector3(0.05f, 0, 0);
        b.Box("cloth", a + new Vector3(1.6f, -1.1f, 0), new Vector3(3.2f, 2.0f, 0.04f));
        b.Box("cloth", a + new Vector3(3.6f, -0.65f, 0), new Vector3(0.8f, 1.1f, 0.04f));
        // The pattern is slightly thicker than the flag, so it shows on both sides
        if (style is BannerStyle.Stripe or BannerStyle.Cross)
            b.Box("cloth2", a + new Vector3(1.6f, -1.1f, 0), new Vector3(3.2f, 0.45f, 0.06f));
        if (style == BannerStyle.Cross)
            b.Box("cloth2", a + new Vector3(1.2f, -1.1f, 0), new Vector3(0.45f, 2.0f, 0.06f));
        if (style == BannerStyle.Halves)
            b.Box("cloth2", a + new Vector3(1.6f, -1.6f, 0), new Vector3(3.2f, 1.0f, 0.06f));
        var mesh = new MeshInstance3D { Mesh = b.Build(mats), Name = "Banner" };
        root.AddChild(mesh);
    }
}

/// <summary>Warm flickering point light for torches and braziers.</summary>
public partial class FireLight : OmniLight3D
{
    private float _t;
    private float _base;

    public override void _Ready()
    {
        LightColor = new Color(1.0f, 0.58f, 0.25f);
        ShadowEnabled = false;
        OmniAttenuation = 1.4f;
        _base = LightEnergy;
        _t = (float)GD.RandRange(0, 100);
    }

    public override void _Process(double delta)
    {
        _t += (float)delta;
        LightEnergy = _base * (0.85f + 0.1f * Mathf.Sin(_t * 13.1f) + 0.07f * Mathf.Sin(_t * 23.7f + 1.3f));
    }
}
