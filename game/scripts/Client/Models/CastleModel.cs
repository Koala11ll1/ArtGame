using System;
using Artillery.Core;
using Godot;

namespace NightArtillery.Client.Models;

/// <summary>
/// Procedural castle without its curtain walls (<see cref="WallView"/>): four round towers, gatehouse, keep, hall, braziers.
/// Origin = base center on the ground; the weapon pit sits in the middle of the courtyard.
/// Footprint ≈ 57 m, inside the 30 m damage radius visually.
/// </summary>
public static class CastleModel
{
    public const float Half = (float)Balance.WallHalf;
    public const float WallH = 8f;
    public const float WallT = 2.4f;
    public const float TowerR = 4.2f;
    public const float TowerH = 12.5f;

    public static RuinModel Build(Color team, ulong variantSeed = 0, PlayerLook look = default)
    {
        var mats = Materials.ForCastle(team, look);
        var b = new MeshBuilder();
        var rng = new Random((int)(variantSeed % int.MaxValue));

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
        BuildDecor(b, rng);
        BuildMasonryDetails(b);
        BuildFloors(b);

        var root = RuinModel.Create("Castle", b, mats, rubble: true);

        // Fire light: braziers in the yard and torches at the gate.
        foreach (var p in new[] { new Vector3(-10, 0, 9), new Vector3(10, 0, 9), new Vector3(-4, 0, -6.5f), new Vector3(13, 0, 1), new Vector3(-18, 0, 12), new Vector3(17.5f, 0, -7.5f) })
            AddBrazier(root, p);
        foreach (float x in new[] { -2.6f, 2.6f })
            AddTorch(root.Prop(new Vector3(x, 4.6f, Half + 3)), new Vector3(x, 4.6f, Half + 3.6f));

        // Lanterns over the things by the walls, or the night swallows them
        foreach (var p in new[] { new Vector3(-18, 3.6f, -11), new Vector3(-15, 2.6f, 19), new Vector3(16, 2.6f, 19), new Vector3(17, 3.4f, -15.5f),
                                  new Vector3(-7, 4.6f, -18), new Vector3(-19, 3, 15.5f), new Vector3(12, 3, -19), new Vector3(0, 8, Half + 6) })
        {
            var lantern = root.Prop(p);
            var lb = new MeshBuilder();
            lb.Box("window", p, new Vector3(0.3f, 0.42f, 0.3f), bottom: true);
            lb.Box("metal_dark", p + Vector3.Up * 0.2f, new Vector3(0.34f, 0.08f, 0.34f), bottom: true);
            lantern.AddChild(new MeshInstance3D { Mesh = lb.Build(Materials.All), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
            lantern.AddChild(new FireLight { Position = p, OmniRange = 14f, LightEnergy = 4f, LightVolumetricFogEnergy = 0.2f });
        }

        DepotModel.AddLights(root);
        AddBanner(root.Prop(new Vector3(-10.5f, 19, -10.5f)), new Vector3(-10.5f, 22.5f, -10.5f), mats, look.Banner);
        return root;
    }

    /// <summary>Timber floors inside the hollow buildings: seen only when shells open them.</summary>
    private static void BuildFloors(MeshBuilder b)
    {
        foreach (float y in new[] { 0.1f, 4.4f, 8.9f, 13.4f })
            b.Box("wood", new Vector3(-10.5f, y, -10.5f), new Vector3(9.2f, 0.2f, 9.2f), bottom: true);
        foreach (int sx in new[] { -1, 1 })
        {
            foreach (int sz in new[] { -1, 1 })
                foreach (float y in new[] { 0.1f, 4.2f, WallH - 0.1f })
                    b.Cylinder("wood", new Vector3(sx * Half, y, sz * Half), TowerR - 0.5f, TowerR - 0.5f, 0.15f, 18, capBottom: true);
            foreach (float y in new[] { 0.1f, 5f, 9.5f })
                b.Box("wood", new Vector3(sx * 4.3f, y, Half + 0.6f), new Vector3(3.3f, 0.2f, 4.3f), bottom: true);
        }
        b.Box("wood", new Vector3(0, 5.2f, Half + 0.6f), new Vector3(4.3f, 0.2f, 4.3f), bottom: true);
        b.Box("wood", new Vector3(11, 0.1f, -11.5f), new Vector3(7.2f, 0.2f, 5.7f));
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
    /// Plinths, string courses and quoins: small relief that breaks up the big boxes without changing the footprint.
    /// </summary>
    private static void BuildMasonryDetails(MeshBuilder b)
    {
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
        // Paved courtyard slightly above the terrain so it never z-fights, with the depot under it
        DepotModel.Build(b, Half - 0.5f);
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
    }

    /// <summary>Footprints (x, z, half width, half depth) of the things in the yard a person cannot walk through.</summary>
    public static readonly (float x, float z, float hx, float hz)[] Props =
    {
        (-19f, -12f, 1.4f, 1.4f),     // well
        (-15f, 20.5f, 4.2f, 2.2f),    // stable
        (16f, 20.2f, 2.6f, 2.3f),     // forge
        (19.6f, -13f, 2.1f, 2.1f),    // tents
        (19.6f, -18.3f, 2.1f, 2.1f),
        (-19.6f, -20.2f, 2.2f, 1.2f), // woodpile
        (-20.6f, 15.5f, 0.7f, 1.6f),  // weapon rack
        (-7.5f, -19.8f, 1.2f, 1.2f),  // statue
        (-5.6f, 20f, 1.4f, 0.7f),     // training dummies
        (12.5f, -20.3f, 2.4f, 1.3f),  // supply cart
        (8f, 20.5f, 0.9f, 0.9f),      // cannonballs
    };

    /// <summary>What fills the yard between the old buildings and the walls, and the cloth that dresses the castle.</summary>
    private static void BuildDecor(MeshBuilder b, Random rng)
    {
        // Well with a little roof and a bucket
        var well = new Vector3(-19, 0, -12);
        b.Cylinder("stone", well, 1.15f, 1.1f, 0.95f, 14, capTop: false);
        b.Torus("stone_dark", well + Vector3.Up * 0.95f, 1.1f, 0.13f, 16, 6);
        b.Cylinder("dark", well + Vector3.Up * 0.55f, 0.98f, 0.98f, 0.05f, 14);
        foreach (int s in new[] { -1, 1 })
            b.Box("wood_dark", well + new Vector3(s * 1.05f, 1.7f, 0), new Vector3(0.18f, 1.8f, 0.18f));
        b.Tube("wood_dark", well + new Vector3(-1.05f, 2.25f, 0), well + new Vector3(1.05f, 2.25f, 0), 0.09f, 0.09f, 8);
        b.Tube("metal_dark", well + new Vector3(0.2f, 2.2f, 0), well + new Vector3(0.2f, 1.45f, 0), 0.015f, 0.015f, 4);
        b.Cylinder("wood", well + new Vector3(0.2f, 1.1f, 0), 0.18f, 0.23f, 0.34f, 8, capBottom: true);
        b.PyramidRoof("roof", well + Vector3.Up * 2.55f, 1.5f, 1.2f, 0.9f);

        // Open stable along the south wall: posts, roof, hay and a trough
        var stable = new Vector3(-15, 0, 20.5f);
        foreach (float x in new[] { -3.8f, -1.3f, 1.3f, 3.8f })
            foreach (float z in new[] { -1.8f, 1.8f })
                b.Box("wood_dark", stable + new Vector3(x, 1.5f, z), new Vector3(0.22f, 3.0f, 0.22f));
        b.PyramidRoof("roof", stable + Vector3.Up * 3.0f, 4.3f, 2.3f, 1.5f);
        foreach (float x in new[] { -1.3f, 1.3f })
            b.Box("wood", stable + new Vector3(x, 0.8f, 0.4f), new Vector3(0.12f, 1.3f, 2.8f));
        for (int k = 0; k < 7; k++)
            b.BoxRotated("sandbag", stable + new Vector3(-3.2f + (k % 4) * 0.5f, 0.3f + (k / 4) * 0.55f, 0.9f), new Vector3(0.9f, 0.55f, 0.7f), (float)rng.NextDouble() * 0.3f);
        b.Box("wood_dark", stable + new Vector3(2.5f, 0.55f, 1.2f), new Vector3(1.9f, 0.4f, 0.7f), bottom: true);

        // Forge: furnace with a fire, anvil, water barrel, a roof on posts
        var forge = new Vector3(16, 0, 20.2f);
        b.Box("brick", forge + new Vector3(1.4f, 0.8f, 1.2f), new Vector3(1.8f, 1.6f, 1.4f));
        b.Box("flame", forge + new Vector3(1.4f, 1.0f, 0.49f), new Vector3(0.8f, 0.5f, 0.05f));
        b.Box("brick", forge + new Vector3(1.4f, 3.2f, 1.5f), new Vector3(0.7f, 3.4f, 0.7f));
        b.Box("wood_dark", forge + new Vector3(-0.7f, 0.3f, -0.2f), new Vector3(0.45f, 0.6f, 0.45f));
        b.Box("metal_dark", forge + new Vector3(-0.7f, 0.75f, -0.2f), new Vector3(0.9f, 0.3f, 0.35f), bottom: true);
        b.Cylinder("wood", forge + new Vector3(-1.9f, 0, 1.0f), 0.45f, 0.45f, 0.9f, 10);
        foreach (float x in new[] { -2.4f, 2.4f })
            b.Box("wood_dark", forge + new Vector3(x, 1.5f, -1.9f), new Vector3(0.2f, 3.0f, 0.2f));
        b.PyramidRoof("roof", forge + Vector3.Up * 3.0f, 2.8f, 2.4f, 1.2f);

        // Army tents in the team colour along the east wall
        foreach (float z in new[] { -13f, -18.3f })
        {
            var c = new Vector3(19.6f, 0, z);
            b.Box("cloth", c + Vector3.Up * 0.55f, new Vector3(3.6f, 1.1f, 3.6f));
            b.PyramidRoof("cloth2", c + Vector3.Up * 1.1f, 2.1f, 2.1f, 1.7f);
            b.Box("dark", c + new Vector3(-1.81f, 0.55f, 0), new Vector3(0.05f, 1.1f, 0.9f));
            b.Tube("wood_dark", c + Vector3.Up * 2.7f, c + Vector3.Up * 3.5f, 0.04f, 0.04f, 5);
            b.Box("cloth", c + new Vector3(0.3f, 3.3f, 0), new Vector3(0.6f, 0.3f, 0.03f), bottom: true);
        }

        // Woodpile
        for (int row = 0; row < 4; row++)
            for (int k = 0; k < 9 - row; k++)
            {
                var p = new Vector3(-21.4f + k * 0.44f + row * 0.22f, 0.22f + row * 0.38f, -20.2f);
                b.Tube("wood", p - Vector3.Back * 0.9f, p + Vector3.Back * 0.9f, 0.21f, 0.21f, 7);
            }

        // Weapon rack with spears and shields
        var rack = new Vector3(-20.6f, 0, 15.5f);
        foreach (float z in new[] { -1.4f, 1.4f })
            b.Box("wood_dark", rack + new Vector3(0, 0.75f, z), new Vector3(0.16f, 1.5f, 0.16f));
        b.Box("wood_dark", rack + Vector3.Up * 1.35f, new Vector3(0.14f, 0.14f, 2.9f), bottom: true);
        for (int k = 0; k < 6; k++)
        {
            var p = rack + new Vector3(0.12f, 0, -1.1f + k * 0.44f);
            b.Tube("wood", p, p + new Vector3(-0.2f, 2.5f, 0), 0.025f, 0.025f, 5);
            b.Tube("steel", p + new Vector3(-0.2f, 2.5f, 0), p + new Vector3(-0.23f, 2.85f, 0), 0.06f, 0f, 5);
        }
        foreach (float z in new[] { -0.7f, 0.7f })
            b.Box("cloth", rack + new Vector3(0.3f, 0.55f, z), new Vector3(0.08f, 0.9f, 0.7f), bottom: true);

        // Statue of a warrior on a pedestal
        var statue = new Vector3(-7.5f, 0, -19.8f);
        b.Box("stone_dark", statue + Vector3.Up * 0.2f, new Vector3(2.3f, 0.4f, 2.3f));
        b.Box("stone", statue + Vector3.Up * 1.2f, new Vector3(1.4f, 1.6f, 1.4f));
        foreach (float x in new[] { -0.22f, 0.22f })
            b.Box("stone_dark", statue + new Vector3(x, 2.55f, 0), new Vector3(0.3f, 1.1f, 0.3f));
        b.Box("stone_dark", statue + Vector3.Up * 3.55f, new Vector3(0.85f, 0.95f, 0.45f));
        b.Sphere("stone_dark", statue + Vector3.Up * 4.3f, Vector3.One * 0.28f, 6, 8);
        b.Tube("stone_dark", statue + new Vector3(0.65f, 2.0f, 0.2f), statue + new Vector3(0.65f, 4.9f, 0.2f), 0.05f, 0.05f, 6);
        b.Box("stone_dark", statue + new Vector3(-0.6f, 3.3f, 0.2f), new Vector3(0.14f, 1.0f, 0.75f), bottom: true);

        // Training dummies
        foreach (float x in new[] { -6.4f, -4.8f })
        {
            var p = new Vector3(x, 0, 20);
            b.Box("wood_dark", p + Vector3.Up * 0.8f, new Vector3(0.14f, 1.6f, 0.14f));
            b.Box("wood_dark", p + Vector3.Up * 1.35f, new Vector3(1.0f, 0.1f, 0.1f), bottom: true);
            b.Sphere("sandbag", p + Vector3.Up * 1.2f, new Vector3(0.32f, 0.45f, 0.25f), 6, 8);
            b.Sphere("sandbag", p + Vector3.Up * 1.85f, Vector3.One * 0.2f, 5, 7);
        }

        // Supply cart loaded with barrels
        var cart = new Vector3(12.5f, 0, -20.3f);
        b.Box("wood", cart + Vector3.Up * 0.95f, new Vector3(4.0f, 0.25f, 2.0f), bottom: true);
        for (int k = 0; k < 3; k++)
            b.Cylinder("wood", cart + new Vector3(-1.2f + k * 1.1f, 1.07f, 0), 0.45f, 0.45f, 0.95f, 10);
        foreach (float x in new[] { -1.3f, 1.3f })
            foreach (float z in new[] { -1.1f, 1.1f })
                b.Tube("wood_dark", cart + new Vector3(x, 0.55f, z - 0.08f), cart + new Vector3(x, 0.55f, z + 0.08f), 0.55f, 0.55f, 12);

        // Pyramid of cannonballs
        for (int level = 0; level < 4; level++)
            for (int i = 0; i < 4 - level; i++)
                for (int j = 0; j < 4 - level; j++)
                    b.Sphere("metal_dark", new Vector3(7.4f + i * 0.4f + level * 0.2f, 0.2f + level * 0.32f, 19.9f + j * 0.4f + level * 0.2f), Vector3.One * 0.2f, 5, 8);

        // Banners down every tower, facing out, and a pennant on top of the flat ones
        foreach (var (sx, sz) in new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) })
        {
            var c = new Vector3(sx * Half, 0, sz * Half);
            var out45 = new Vector3(sx, 0, sz).Normalized();
            float yaw = Mathf.Atan2(out45.X, out45.Z);
            var face = c + out45 * (TowerR + 0.14f);
            b.BoxRotated("wood_dark", face + Vector3.Up * 10.6f, new Vector3(1.9f, 0.14f, 0.14f), yaw, bottom: true);
            b.BoxRotated("cloth", face + Vector3.Up * 8.6f, new Vector3(1.6f, 3.9f, 0.05f), yaw, bottom: true);
            b.BoxRotated("cloth2", face + out45 * 0.02f + Vector3.Up * 8.9f, new Vector3(0.5f, 2.6f, 0.05f), yaw, bottom: true);
        }

        // Gatehouse: two long banners, a shield over the gate and a drawbridge in front of it
        float front = Half + 3.23f;
        foreach (int s in new[] { -1, 1 })
        {
            var c = new Vector3(s * 4.3f, 0, front);
            b.Box("wood_dark", c + Vector3.Up * 8.5f, new Vector3(1.9f, 0.14f, 0.14f), bottom: true);
            b.Box("cloth", c + Vector3.Up * 6.4f, new Vector3(1.6f, 4.0f, 0.05f), bottom: true);
            b.Box("cloth2", c + new Vector3(0, 6.7f, 0.02f), new Vector3(0.5f, 2.7f, 0.05f), bottom: true);
            b.Tube("metal_dark", new Vector3(s * 2.0f, 5.9f, Half + 3.1f), new Vector3(s * 2.0f, 0.1f, Half + 7.8f), 0.05f, 0.05f, 5);
        }
        b.Box("metal", new Vector3(0, 7.6f, front), new Vector3(1.7f, 1.7f, 0.12f), bottom: true);
        b.Box("cloth", new Vector3(0, 7.6f, front + 0.07f), new Vector3(1.3f, 1.3f, 0.05f), bottom: true);
        b.Sphere("steel", new Vector3(0, 7.6f, front + 0.13f), new Vector3(0.28f, 0.28f, 0.1f), 5, 8);
        for (int k = 0; k < 11; k++)
            b.Box(k % 2 == 0 ? "wood" : "wood_dark", new Vector3(0, 0.08f, Half + 3.35f + k * 0.44f), new Vector3(4.3f, 0.16f, 0.4f));

        // Banners on the keep
        var keep = new Vector3(-10.5f, 0, -10.5f);
        foreach (float x in new[] { -3.6f, 3.6f })
        {
            b.Box("cloth", keep + new Vector3(x, 12.2f, 5.07f), new Vector3(1.2f, 4.6f, 0.05f), bottom: true);
            b.Box("cloth", keep + new Vector3(5.07f, 12.2f, x), new Vector3(0.05f, 4.6f, 1.2f), bottom: true);
        }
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
