using Godot;

namespace NightArtillery.Client.Models;

/// <summary>
/// Ammunition depot under the yard (castle space): stairs go down to the east into a room full of crates.
/// The opening is left out of the paving here and cut out of the ground by <see cref="TerrainRenderer.SetHoles"/>.
/// </summary>
public static class DepotModel
{
    /// <summary>Stairwell opening in the yard, and the room at its lower (east) end.</summary>
    public const float StairX0 = 1.5f, StairX1 = 5.9f, StairZ0 = 10.2f, StairZ1 = 12.2f;
    public const float RoomX1 = 12.1f, RoomZ0 = 8.0f, RoomZ1 = 14.4f;
    public const float Floor = -3.6f, Ceiling = -0.9f;
    public const float MidZ = (StairZ0 + StairZ1) / 2;
    private const int Steps = 12;
    /// <summary>Where a man stands to take a crate.</summary>
    public static readonly Vector3 Pick = new(10.2f, Floor, MidZ);

    public static bool OnStairs(float x, float z) => x >= StairX0 && x <= StairX1 && z >= StairZ0 && z <= StairZ1;
    public static float StairY(float x) =>
        Floor / Steps * Mathf.Clamp(1 + Mathf.FloorToInt((x - StairX0) / (StairX1 - StairX0) * Steps), 1, Steps);
    /// <summary>The free floor between the stacks.</summary>
    public static bool InRoom(float x, float z) => x > StairX1 && x < 10.7f && z > RoomZ0 + 1.5f && z < RoomZ1 - 1.5f;

    /// <summary>Is this point (the camera) in the open air above the yard, in the stairwell or in the room?</summary>
    public static bool Open(Vector3 p)
    {
        const float gap = 0.25f;
        if (p.Y > gap) return true;
        if (p.X > StairX0 + gap && p.X <= StairX1 + gap && p.Z > StairZ0 + gap && p.Z < StairZ1 - gap)
            return p.Y > StairY(p.X) + gap && (p.X < StairX1 - gap || p.Y < Ceiling - gap);
        return p.X > StairX1 + gap && p.X < RoomX1 - gap && p.Z > RoomZ0 + gap && p.Z < RoomZ1 - gap && p.Y > Floor + gap && p.Y < Ceiling - gap;
    }

    /// <summary>The yard's paving with the opening left out, the stairs and the room.</summary>
    public static void Build(MeshBuilder b, float yard)
    {
        const float top = 0.06f, thick = 0.8f, t = 0.3f;
        void Slab(string mat, float x0, float x1, float y0, float y1, float z0, float z1, bool bottom = false) =>
            b.Box(mat, new Vector3(x0 + x1, y0 + y1, z0 + z1) / 2, new Vector3(x1 - x0, y1 - y0, z1 - z0), bottom);

        Slab("paving", -yard, yard, top - thick, top, -yard, StairZ0);
        Slab("paving", -yard, yard, top - thick, top, StairZ1, yard);
        Slab("paving", -yard, StairX0, top - thick, top, StairZ0, StairZ1);
        Slab("paving", StairX1, yard, top - thick, top, StairZ0, StairZ1);

        float w = (StairX1 - StairX0) / Steps;
        for (int i = 0; i < Steps; i++)
            Slab("stone_dark", StairX0 + i * w, StairX0 + (i + 1) * w, Floor - t, Floor / Steps * (i + 1), StairZ0, StairZ1);
        // The stairwell walls rise above the yard as a parapet; the west end stays open
        Slab("stone", StairX0, StairX1 + t, Floor, 0.85f, StairZ0 - t, StairZ0);
        Slab("stone", StairX0, StairX1 + t, Floor, 0.85f, StairZ1, StairZ1 + t);
        Slab("stone", StairX1, StairX1 + t, Ceiling, 0.85f, StairZ0, StairZ1, bottom: true);
        Slab("stone_dark", StairX0 - 0.05f, StairX1 + t + 0.06f, 0.85f, 0.97f, StairZ0 - t - 0.06f, StairZ0 + 0.04f, bottom: true);
        Slab("stone_dark", StairX0 - 0.05f, StairX1 + t + 0.06f, 0.85f, 0.97f, StairZ1 - 0.04f, StairZ1 + t + 0.06f, bottom: true);
        Slab("stone_dark", StairX1 - 0.04f, StairX1 + t + 0.06f, 0.85f, 0.97f, StairZ0, StairZ1, bottom: true);

        // The room: floor, ceiling on beams, walls with a doorway to the stairs
        Slab("paving", StairX1, RoomX1, Floor - t, Floor, RoomZ0, RoomZ1);
        Slab("stone_dark", StairX1, RoomX1, Ceiling, Ceiling + 0.1f, RoomZ0, RoomZ1, bottom: true);
        Slab("stone", StairX1, RoomX1, Floor, Ceiling, RoomZ0 - t, RoomZ0);
        Slab("stone", StairX1, RoomX1, Floor, Ceiling, RoomZ1, RoomZ1 + t);
        Slab("stone", RoomX1, RoomX1 + t, Floor, Ceiling, RoomZ0, RoomZ1);
        Slab("stone", StairX1 - t, StairX1, Floor, Ceiling, RoomZ0, StairZ0 - t);
        Slab("stone", StairX1 - t, StairX1, Floor, Ceiling, StairZ1 + t, RoomZ1);
        for (float x = StairX1 + 0.6f; x < RoomX1; x += 1.7f)
            Slab("wood_dark", x, x + 0.22f, Ceiling - 0.22f, Ceiling, RoomZ0, RoomZ1, bottom: true);

        // Stacks along the side walls and at the far end
        for (int col = 0; col < 5; col++)
            for (int row = 0; row < 3 - col % 2; row++)
                foreach (float z in new[] { RoomZ0 + 0.6f, RoomZ1 - 0.6f })
                    Crate(b, new Vector3(6.7f + col * 1.05f, Floor + row * CrateSize.Y, z), 0.04f * ((col * 3 + row * 5) % 4 - 1.5f));
        for (int k = 0; k < 3; k++)
            for (int row = 0; row < 2; row++)
                Crate(b, new Vector3(11.4f, Floor + row * CrateSize.Y, MidZ - 1.1f + k * 1.1f), Mathf.Pi / 2);
    }

    private static readonly Vector3 CrateSize = new(0.9f, 0.4f, 0.6f);

    /// <summary>A closed crate standing on <paramref name="foot"/>, long side along X.</summary>
    public static void Crate(MeshBuilder b, Vector3 foot, float yaw = 0)
    {
        var (s, saved) = (CrateSize, b.Xform);
        b.Xform = b.Xform * new Transform3D(new Basis(Vector3.Up, yaw), foot);
        b.Box("wood", new Vector3(0, s.Y / 2, 0), s - Vector3.One * 0.03f, bottom: true);
        foreach (int side in new[] { -1, 1 })
        {
            b.Box("wood_dark", new Vector3(side * s.X * 0.33f, s.Y / 2, 0), new Vector3(0.07f, s.Y, s.Z), bottom: true);
            b.Box("metal_dark", new Vector3(side * s.X * 0.5f, s.Y * 0.6f, 0), new Vector3(0.03f, 0.05f, 0.2f), bottom: true);
        }
        b.Xform = saved;
    }

    public static void AddLights(Node3D root)
    {
        // Fog glow would shine through the ceiling into the yard
        foreach (var (at, range) in new[] { (new Vector3(7.6f, Ceiling - 0.6f, MidZ), 6.5f), (new Vector3(10.6f, Ceiling - 0.6f, MidZ), 5f), (new Vector3(3.2f, -0.9f, MidZ), 3.2f) })
            root.AddChild(new FireLight { Position = at, OmniRange = range, LightEnergy = 1.7f, LightVolumetricFogEnergy = 0 });
        var b = new MeshBuilder();
        foreach (float x in new[] { 7.6f, 10.6f })
        {
            b.Tube("metal_dark", new Vector3(x, Ceiling, MidZ), new Vector3(x, Ceiling - 0.35f, MidZ), 0.01f, 0.01f, 5);
            b.Cylinder("metal_dark", new Vector3(x, Ceiling - 0.39f, MidZ), 0.1f, 0.03f, 0.06f, 8);
            b.Sphere("flame", new Vector3(x, Ceiling - 0.46f, MidZ), new Vector3(0.06f, 0.08f, 0.06f), 5, 8);
        }
        root.AddChild(new MeshInstance3D { Mesh = b.Build(Materials.All), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        // The name on the parapet, readable from the gun
        root.AddChild(new Label3D
        {
            Text = Localization.T("depot.sign"), FontSize = 64, PixelSize = 0.006f, OutlineSize = 12, Modulate = new Color(1f, 0.86f, 0.55f),
            Position = new Vector3((StairX0 + StairX1) / 2, 0.45f, StairZ0 - 0.32f), RotationDegrees = new Vector3(0, 180, 0),
        });
    }
}
