using System.Collections.Generic;
using Artillery.Core;
using Godot;

namespace NightArtillery.Client.Models;

/// <summary>
/// A weapon on its emplacement. Root yaws to the azimuth; <see cref="Pivot"/> pitches the barrel.
/// Forward is −Z (azimuth 0 = north = −Z in map space).
/// </summary>
public partial class WeaponRig : Node3D
{
    public WeaponId Weapon { get; private set; }
    public Node3D Yaw { get; private set; } = null!;
    public Node3D Pivot { get; private set; } = null!;
    public Node3D Recoil { get; private set; } = null!;
    /// <summary>Muzzle position in <see cref="Recoil"/> space.</summary>
    public Vector3 MuzzleLocal { get; private set; }
    private MeshInstance3D? _bipod;
    private float _lastBipodPitch = -1;
    private float _recoil;
    private float _pitch = Mathf.DegToRad(65);

    public static WeaponRig Create(WeaponId id)
    {
        var rig = new WeaponRig { Name = $"Weapon_{id}", Weapon = id };
        rig.Yaw = new Node3D { Name = "Yaw" };
        rig.AddChild(rig.Yaw);
        switch (id)
        {
            case WeaponId.Mortar82: BuildMortar(rig, 1.0f); break;
            case WeaponId.Mortar120: BuildMortar(rig, 1.45f); break;
            case WeaponId.Howitzer152: BuildHowitzer(rig); break;
            case WeaponId.RocketLauncher: BuildRockets(rig); break;
        }
        // Slightly oversized so the guns read well next to a 40 m castle.
        rig.Scale = Vector3.One * id switch
        {
            WeaponId.Mortar82 => 2.0f,
            WeaponId.Mortar120 => 1.6f,
            _ => 1.25f,
        };
        rig.SetAim(0, rig._pitch);
        return rig;
    }

    /// <summary>Azimuth in radians (0 = north, clockwise), pitch in radians above the horizon.</summary>
    public void SetAim(float azimuth, float pitch)
    {
        Yaw.Rotation = new Vector3(0, -azimuth, 0);
        _pitch = pitch;
        Pivot.Rotation = new Vector3(pitch, 0, 0);
        if (_bipod != null && Mathf.Abs(pitch - _lastBipodPitch) > 0.005f)
        {
            _lastBipodPitch = pitch;
            _bipod.Mesh = BuildBipod(Weapon == WeaponId.Mortar120 ? 1.45f : 1.0f, pitch);
        }
    }

    public Vector3 MuzzleGlobal => Recoil.GlobalTransform * MuzzleLocal;
    public Vector3 BarrelDirection => -Pivot.GlobalTransform.Basis.Z.Normalized();

    public void Kick() => _recoil = 1f;

    public override void _Process(double delta)
    {
        if (_recoil <= 0) return;
        _recoil = Mathf.Max(0, _recoil - (float)delta * 2.2f);
        float k = _recoil * _recoil;
        float dist = Weapon switch { WeaponId.Howitzer152 => 0.9f, WeaponId.RocketLauncher => 0.05f, _ => 0.12f };
        Recoil.Position = new Vector3(0, 0, dist * k);
    }

    // ─────────────────────────── Mortars ───────────────────────────

    private static void BuildMortar(WeaponRig rig, float s)
    {
        if (Model("mortar", "Baseplate", s) is { } plate && Model("mortar", "Tube", s) is { } tubeModel
            && Model("mortar", "Ammo", s) is { } ammoModel)
        {
            rig.Yaw.AddChild(plate);
            rig.Pivot = new Node3D { Name = "Pivot", Position = new Vector3(0, 0.1f * s, 0) };
            rig.Yaw.AddChild(rig.Pivot);
            rig.Recoil = new Node3D { Name = "Recoil" };
            rig.Pivot.AddChild(rig.Recoil);
            rig.Recoil.AddChild(tubeModel);
            rig.MuzzleLocal = new Vector3(0, 0, -1.35f * s);
            rig._bipod = new MeshInstance3D { Name = "Bipod" };
            rig.Yaw.AddChild(rig._bipod);
            rig.AddChild(ammoModel);
            return;
        }

        // Baseplate (static, on the ground)
        var b = new MeshBuilder();
        b.Cylinder("metal", Vector3.Zero, 0.55f * s, 0.5f * s, 0.07f * s, 16);
        for (int k = 0; k < 6; k++)
        {
            float a = Mathf.Tau * k / 6;
            b.BoxRotated("metal", new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 0.3f * s + Vector3.Up * 0.09f * s,
                new Vector3(0.5f * s, 0.05f * s, 0.04f * s), -a);
        }
        b.Sphere("metal_dark", new Vector3(0, 0.1f * s, 0), new Vector3(0.09f, 0.09f, 0.09f) * s, 6, 8);
        rig.Yaw.AddChild(new MeshInstance3D { Mesh = b.Build(Materials.All), Name = "Baseplate" });

        // Pivot at the ball socket; the tube points along −Z and is rotated up by pitch.
        rig.Pivot = new Node3D { Name = "Pivot", Position = new Vector3(0, 0.1f * s, 0) };
        rig.Yaw.AddChild(rig.Pivot);
        rig.Recoil = new Node3D { Name = "Recoil" };
        rig.Pivot.AddChild(rig.Recoil);

        float len = 1.35f * s, r = 0.05f * s;
        var t = new MeshBuilder();
        t.Tube("metal", Vector3.Zero, new Vector3(0, 0, -len), r * 1.15f, r, 14);
        t.Tube("metal_dark", new Vector3(0, 0, 0.05f * s), new Vector3(0, 0, -0.12f * s), r * 1.4f, r * 1.25f, 12);
        // Muzzle ring and collar for the bipod
        t.Tube("metal_dark", new Vector3(0, 0, -len + 0.06f * s), new Vector3(0, 0, -len), r * 1.25f, r * 1.25f, 12);
        t.Tube("metal_dark", new Vector3(0, 0, -len * 0.62f), new Vector3(0, 0, -len * 0.7f), r * 1.5f, r * 1.5f, 12);
        // Sight on the left
        t.Box("metal_dark", new Vector3(-r * 2.4f, r * 0.6f, -len * 0.66f), new Vector3(0.05f, 0.12f, 0.14f) * s);
        t.Tube("steel", new Vector3(-r * 2.4f, r * 1.8f, -len * 0.62f), new Vector3(-r * 2.4f, r * 1.8f, -len * 0.74f), 0.018f * s, 0.018f * s, 6);
        rig.Recoil.AddChild(new MeshInstance3D { Mesh = t.Build(Materials.All), Name = "Tube" });
        rig.MuzzleLocal = new Vector3(0, 0, -len);

        rig._bipod = new MeshInstance3D { Name = "Bipod" };
        rig.Yaw.AddChild(rig._bipod);

        // Spare rounds lying next to the plate
        var ammo = new MeshBuilder();
        for (int k = 0; k < 4; k++)
        {
            var p = new Vector3(0.75f * s + k * 0.12f * s, 0.05f * s, 0.5f * s);
            ammo.Tube("metal_tan", p, p + new Vector3(0, 0, -0.3f * s), 0.04f * s, 0.04f * s, 8);
            ammo.Tube("brass", p + new Vector3(0, 0, -0.3f * s), p + new Vector3(0, 0, -0.38f * s), 0.04f * s, 0.01f * s, 8);
        }
        rig.AddChild(new MeshInstance3D { Mesh = ammo.Build(Materials.All), Name = "Ammo" });
    }

    private static ArrayMesh BuildBipod(float s, float pitch)
    {
        float len = 1.35f * s;
        var pivot = new Vector3(0, 0.1f * s, 0);
        var dir = new Vector3(0, Mathf.Sin(pitch), -Mathf.Cos(pitch));
        var collar = pivot + dir * len * 0.66f;
        var foot = new Vector3(0, 0, collar.Z - 0.25f * s);
        var b = new MeshBuilder();
        foreach (int side in new[] { -1, 1 })
        {
            var f = foot + new Vector3(side * 0.42f * s, 0, 0);
            var mid = collar + new Vector3(side * 0.05f * s, -0.25f * s, 0);
            b.Tube("metal", f, mid, 0.022f * s, 0.022f * s, 6);
            b.Tube("metal", mid, collar, 0.022f * s, 0.022f * s, 6);
            b.Cylinder("metal_dark", f + Vector3.Down * 0.01f, 0.06f * s, 0.04f * s, 0.03f * s, 8);
        }
        // Elevation screw and traverse bar
        b.Tube("steel", collar + Vector3.Down * 0.25f * s, collar, 0.018f * s, 0.018f * s, 6);
        b.Tube("metal", collar + new Vector3(-0.2f * s, -0.15f * s, 0), collar + new Vector3(0.2f * s, -0.15f * s, 0), 0.02f * s, 0.02f * s, 6);
        b.Tube("steel", collar + new Vector3(0.2f * s, -0.15f * s, 0), collar + new Vector3(0.3f * s, -0.15f * s, 0.02f), 0.012f * s, 0.012f * s, 6);
        return b.Build(Materials.All);
    }

    // ─────────────────────────── Howitzer ───────────────────────────

    private static void BuildHowitzer(WeaponRig rig)
    {
        const float axleY = 0.75f;
        if (Model("howitzer", "Carriage") is { } carriage && Model("howitzer", "Barrel") is { } barrel
            && Model("howitzer", "Ammo") is { } shells)
        {
            rig.Yaw.AddChild(carriage);
            rig.Pivot = new Node3D { Name = "Pivot", Position = new Vector3(0, axleY + 0.75f, 0) };
            rig.Yaw.AddChild(rig.Pivot);
            rig.Recoil = new Node3D { Name = "Recoil" };
            rig.Pivot.AddChild(rig.Recoil);
            rig.Recoil.AddChild(barrel);
            rig.MuzzleLocal = new Vector3(0, 0, -5.6f);
            rig.AddChild(shells);
            return;
        }

        var c = new MeshBuilder();
        // Axle and wheels
        c.Tube("metal_dark", new Vector3(-1.15f, axleY, 0), new Vector3(1.15f, axleY, 0), 0.07f, 0.07f, 8);
        foreach (int side in new[] { -1, 1 })
        {
            var saved = c.Xform;
            c.Xform = c.Xform * new Transform3D(new Basis(Vector3.Back, Mathf.Pi / 2), new Vector3(side * 1.2f, axleY, 0));
            c.Torus("rubber", Vector3.Zero, 0.62f, 0.14f, 24, 8);
            c.Cylinder("metal", new Vector3(0, -0.1f, 0), 0.52f, 0.52f, 0.2f, 16, capTop: true, capBottom: true);
            c.Cylinder("metal_dark", new Vector3(0, -0.14f, 0), 0.16f, 0.12f, 0.28f, 10, capTop: true, capBottom: true);
            for (int k = 0; k < 8; k++)
            {
                float a = Mathf.Tau * k / 8;
                c.Box("metal_dark", new Vector3(Mathf.Cos(a) * 0.4f, 0.11f, Mathf.Sin(a) * 0.4f), new Vector3(0.05f, 0.03f, 0.05f));
            }
            c.Xform = saved;
            // Split trail to the back with a spade
            var start = new Vector3(side * 0.35f, axleY - 0.05f, 0.2f);
            var end = new Vector3(side * 1.5f, 0.15f, 4.6f);
            c.Tube("metal", start, end, 0.13f, 0.09f, 8);
            var dir = (end - start).Normalized();
            c.BoxRotated("metal_dark", end + new Vector3(0, -0.1f, 0.15f), new Vector3(0.7f, 0.55f, 0.06f), Mathf.Atan2(dir.X, dir.Z));
            c.Tube("steel", end + Vector3.Up * 0.1f, end + Vector3.Up * 0.1f + new Vector3(side * -0.4f, 0, 0.0f), 0.03f, 0.03f, 6);
        }
        // Saddle on the axle
        c.Box("metal", new Vector3(0, axleY + 0.3f, 0), new Vector3(0.9f, 0.5f, 0.9f));
        // Shield (two angled plates)
        foreach (int side in new[] { -1, 1 })
        {
            var saved = c.Xform;
            c.Xform = c.Xform * new Transform3D(new Basis(Vector3.Right, -0.15f).Rotated(Vector3.Up, side * 0.18f), new Vector3(side * 0.75f, axleY + 0.75f, -0.75f));
            c.Box("metal", Vector3.Zero, new Vector3(1.3f, 1.3f, 0.05f));
            c.Xform = saved;
        }
        rig.Yaw.AddChild(new MeshInstance3D { Mesh = c.Build(Materials.All), Name = "Carriage" });

        rig.Pivot = new Node3D { Name = "Pivot", Position = new Vector3(0, axleY + 0.75f, 0) };
        rig.Yaw.AddChild(rig.Pivot);
        rig.Recoil = new Node3D { Name = "Recoil" };
        rig.Pivot.AddChild(rig.Recoil);

        var g = new MeshBuilder();
        const float len = 5.6f;
        // Cradle stays under the barrel; breech block at the back
        g.Box("metal", new Vector3(0, -0.15f, -0.4f), new Vector3(0.45f, 0.3f, 2.4f));
        g.Tube("metal", new Vector3(0, 0, 1.0f), new Vector3(0, 0, 0.6f), 0.24f, 0.24f, 14);
        g.Box("metal_dark", new Vector3(0, 0, 1.15f), new Vector3(0.5f, 0.5f, 0.35f));
        g.Tube("steel", new Vector3(0.25f, 0, 1.25f), new Vector3(0.45f, -0.1f, 1.35f), 0.03f, 0.03f, 6);
        // Barrel with a step and a muzzle brake
        g.Tube("metal", new Vector3(0, 0, 0.6f), new Vector3(0, 0, -1.6f), 0.17f, 0.15f, 16);
        g.Tube("metal", new Vector3(0, 0, -1.6f), new Vector3(0, 0, -len + 0.5f), 0.12f, 0.11f, 16);
        g.Tube("metal_dark", new Vector3(0, 0, -len + 0.55f), new Vector3(0, 0, -len), 0.17f, 0.17f, 12);
        foreach (int side in new[] { -1, 1 })
            g.Box("dark", new Vector3(side * 0.17f, 0, -len + 0.27f), new Vector3(0.02f, 0.18f, 0.32f));
        // Recuperator cylinders above the barrel
        g.Tube("metal", new Vector3(-0.13f, 0.25f, 0.5f), new Vector3(-0.13f, 0.25f, -1.8f), 0.08f, 0.08f, 10);
        g.Tube("metal", new Vector3(0.13f, 0.25f, 0.5f), new Vector3(0.13f, 0.25f, -1.8f), 0.08f, 0.08f, 10);
        // Elevation arc on the side
        g.Box("metal_dark", new Vector3(0.3f, -0.25f, 0.0f), new Vector3(0.05f, 0.45f, 0.9f));
        rig.Recoil.AddChild(new MeshInstance3D { Mesh = g.Build(Materials.All), Name = "Barrel" });
        rig.MuzzleLocal = new Vector3(0, 0, -len);

        // Shell crates behind the gun
        var crates = new MeshBuilder();
        crates.Box("wood", new Vector3(-2.4f, 0.25f, 2.3f), new Vector3(1.4f, 0.5f, 0.6f));
        crates.Box("wood", new Vector3(-2.4f, 0.75f, 2.3f), new Vector3(1.4f, 0.5f, 0.6f));
        for (int k = 0; k < 3; k++)
        {
            var p = new Vector3(2.3f, 0.12f, 1.8f + k * 0.3f);
            crates.Tube("metal_tan", p, p + new Vector3(0.6f, 0, 0), 0.12f, 0.12f, 10);
            crates.Tube("metal_dark", p + new Vector3(0.6f, 0, 0), p + new Vector3(0.85f, 0, 0), 0.12f, 0.03f, 10);
        }
        rig.AddChild(new MeshInstance3D { Mesh = crates.Build(Materials.All), Name = "Ammo" });
    }

    // ─────────────────────────── Rocket launcher ───────────────────────────

    private static void BuildRockets(WeaponRig rig)
    {
        if (Model("rockets", "Trailer") is { } trailer && Model("rockets", "Turntable") is { } turntable
            && Model("rockets", "Pod") is { } pod)
        {
            rig.AddChild(trailer);
            rig.Yaw.AddChild(turntable);
            rig.Pivot = new Node3D { Name = "Pivot", Position = new Vector3(0, 2.1f, 0.4f) };
            rig.Yaw.AddChild(rig.Pivot);
            rig.Recoil = new Node3D { Name = "Recoil" };
            rig.Pivot.AddChild(rig.Recoil);
            rig.Recoil.AddChild(pod);
            rig.MuzzleLocal = new Vector3(0, 0.27f, -2.3f);
            return;
        }

        // Static trailer under the turntable
        var t = new MeshBuilder();
        t.Box("metal", new Vector3(0, 0.95f, 0.2f), new Vector3(2.0f, 0.25f, 4.2f));
        t.Box("metal_dark", new Vector3(0, 0.7f, 0.2f), new Vector3(1.4f, 0.25f, 3.8f));
        foreach (float z in new[] { -1.1f, 1.4f })
            foreach (int side in new[] { -1, 1 })
            {
                var saved = t.Xform;
                t.Xform = t.Xform * new Transform3D(new Basis(Vector3.Back, Mathf.Pi / 2), new Vector3(side * 1.1f, 0.5f, z));
                t.Torus("rubber", Vector3.Zero, 0.4f, 0.12f, 20, 6);
                t.Cylinder("metal", new Vector3(0, -0.1f, 0), 0.32f, 0.32f, 0.2f, 12, capTop: true, capBottom: true);
                t.Xform = saved;
            }
        // Stabilizer jacks
        foreach (var p in new[] { new Vector3(-1.2f, 0, -1.8f), new Vector3(1.2f, 0, -1.8f), new Vector3(-1.2f, 0, 2.2f), new Vector3(1.2f, 0, 2.2f) })
        {
            t.Tube("steel", p + Vector3.Up * 0.9f, p + Vector3.Up * 0.05f, 0.05f, 0.05f, 6);
            t.Cylinder("metal_dark", p, 0.18f, 0.14f, 0.06f, 8);
        }
        // Tow bar
        t.Tube("metal", new Vector3(0, 0.75f, 2.3f), new Vector3(0, 0.45f, 3.6f), 0.06f, 0.06f, 6);
        rig.AddChild(new MeshInstance3D { Mesh = t.Build(Materials.All), Name = "Trailer" });

        // Turntable rotates with yaw
        var tt = new MeshBuilder();
        tt.Cylinder("metal_dark", new Vector3(0, 1.07f, 0), 0.8f, 0.75f, 0.2f, 18);
        tt.Box("metal", new Vector3(0, 1.55f, 0.4f), new Vector3(0.9f, 0.8f, 0.6f));
        foreach (int side in new[] { -1, 1 })
            tt.Box("metal", new Vector3(side * 0.55f, 1.8f, 0.3f), new Vector3(0.12f, 1.0f, 0.9f));
        rig.Yaw.AddChild(new MeshInstance3D { Mesh = tt.Build(Materials.All), Name = "Turntable" });

        rig.Pivot = new Node3D { Name = "Pivot", Position = new Vector3(0, 2.1f, 0.4f) };
        rig.Yaw.AddChild(rig.Pivot);
        rig.Recoil = new Node3D { Name = "Recoil" };
        rig.Pivot.AddChild(rig.Recoil);

        var p2 = new MeshBuilder();
        const float len = 3.4f;
        // 2 × 3 launch tubes in a frame
        for (int row = 0; row < 2; row++)
            for (int col = 0; col < 3; col++)
            {
                var o = new Vector3((col - 1) * 0.34f, 0.1f + row * 0.34f, 0);
                p2.Tube("metal", o + new Vector3(0, 0, 1.1f), o + new Vector3(0, 0, -len + 1.1f), 0.15f, 0.15f, 12);
                // Rocket nose visible in the tube mouth
                p2.Tube("rocket_tip", o + new Vector3(0, 0, -len + 1.35f), o + new Vector3(0, 0, -len + 1.0f), 0.1f, 0.02f, 8);
            }
        foreach (float z in new[] { 0.9f, -0.6f, -2.1f })
        {
            p2.Box("metal_dark", new Vector3(0, 0.27f, z), new Vector3(1.1f, 0.06f, 0.1f));
            p2.Box("metal_dark", new Vector3(-0.55f, 0.27f, z), new Vector3(0.06f, 0.75f, 0.1f));
            p2.Box("metal_dark", new Vector3(0.55f, 0.27f, z), new Vector3(0.06f, 0.75f, 0.1f));
        }
        rig.Recoil.AddChild(new MeshInstance3D { Mesh = p2.Build(Materials.All), Name = "Pod" });
        rig.MuzzleLocal = new Vector3(0, 0.27f, -len + 1.1f);
    }

    // ─────────────────────────── Blender models ───────────────────────────

    /// <summary>Use the Blender meshes (tools/blender/weapons.py) when present; false keeps the procedural ones.</summary>
    public static bool UseModels = true;

    private sealed record Part(Mesh Mesh, Material?[] Materials);

    private static readonly Dictionary<string, Dictionary<string, Part>?> Models = new();

    /// <summary>
    /// A named mesh from res://assets/weapons/{file}.glb with the game's materials on its slots, or null when the model
    /// is missing. The meshes are authored in their node's frame, so they go straight under Yaw, Recoil or the root.
    /// </summary>
    private static MeshInstance3D? Model(string file, string name, float scale = 1f)
    {
        if (!UseModels) return null;
        if (!Models.TryGetValue(file, out var parts))
            Models[file] = parts = LoadModels($"res://assets/weapons/{file}.glb");
        if (parts == null || !parts.TryGetValue(name, out var part)) return null;
        var mi = new MeshInstance3D { Name = name, Mesh = part.Mesh, Scale = Vector3.One * scale };
        for (int i = 0; i < part.Materials.Length; i++)
            if (part.Materials[i] is { } m) mi.SetSurfaceOverrideMaterial(i, m);
        return mi;
    }

    private static Dictionary<string, Part>? LoadModels(string path)
    {
        if (!ResourceLoader.Exists(path))
        {
            GD.PushWarning($"{path} not found, using procedural weapons");
            return null;
        }
        var root = GD.Load<PackedScene>(path).Instantiate<Node>();
        var parts = new Dictionary<string, Part>();
        foreach (var node in root.FindChildren("*", nameof(MeshInstance3D), true, false))
        {
            var mi = (MeshInstance3D)node;
            var mats = new Material?[mi.Mesh.GetSurfaceCount()];
            for (int i = 0; i < mats.Length; i++)
            {
                string slot = mi.Mesh.SurfaceGetMaterial(i)?.ResourceName ?? "";
                int dot = slot.IndexOf('.');
                if (dot > 0) slot = slot[..dot];
                mats[i] = Materials.All.TryGetValue(slot, out var m) ? m : null;
            }
            parts[mi.Name] = new Part(mi.Mesh, mats);
        }
        root.Free();
        return parts;
    }
}
