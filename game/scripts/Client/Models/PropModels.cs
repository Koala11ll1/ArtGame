using System.Collections.Generic;
using Godot;

namespace NightArtillery.Client.Models;

/// <summary>
/// Downloaded props prepared by tools/props/convert.gd: one mesh each, in metres, standing on the origin with the long
/// side along X. They are scenery only: shells and the rules know nothing about them.
/// </summary>
public static class PropModels
{
    private static readonly Dictionary<string, Mesh> Meshes = new();

    /// <summary>
    /// Sizes of the props for a plain stand-in box when a file is missing: any prop can be deleted (say, for want of a
    /// licence) and the game still runs, with grey boxes where it stood.
    /// </summary>
    private static readonly Dictionary<string, Vector3> StandIn = new()
    {
        ["ammo_box"] = new(1.24f, 0.44f, 0.52f), ["ammo_lid"] = new(1.2f, 0.05f, 0.48f),
        ["barricade_concrete"] = new(2.8f, 1.4f, 0.56f), ["barricade_stone"] = new(1.24f, 1.33f, 1.24f),
        ["bunker"] = new(35f, 11f, 26.8f), ["castle_gate"] = new(13f, 11.7f, 9.6f), ["castle_keep"] = new(11.3f, 16.2f, 13.4f),
        ["castle_tower"] = new(8.8f, 13f, 8.8f), ["crate"] = new(1.56f, 0.74f, 1.02f), ["crate_old"] = new(1.36f, 0.42f, 0.62f),
        ["jerrycan"] = new(0.36f, 0.45f, 0.18f), ["mine"] = new(0.32f, 0.06f, 0.32f), ["sandbags"] = new(6.16f, 0.97f, 0.92f),
    };

    public static bool Has(string name) => ResourceLoader.Exists($"res://assets/props/{name}.glb");

    public static Mesh Get(string name)
    {
        if (Meshes.TryGetValue(name, out var m)) return m;
        if (!Has(name))
        {
            GD.PushWarning($"Prop {name}.glb is missing, using a plain box");
            return Meshes[name] = Box(StandIn.GetValueOrDefault(name, Vector3.One));
        }
        var root = GD.Load<PackedScene>($"res://assets/props/{name}.glb").Instantiate<Node>();
        var mi = root as MeshInstance3D ?? (MeshInstance3D)root.FindChildren("*", nameof(MeshInstance3D), true, false)[0];
        m = mi.Mesh;
        root.Free();
        return Meshes[name] = m;
    }

    /// <summary>A box standing on the origin, like the props.</summary>
    private static Mesh Box(Vector3 size)
    {
        var arrays = new BoxMesh { Size = size }.GetMeshArrays();
        var vertices = (Vector3[])arrays[(int)Mesh.ArrayType.Vertex];
        for (int i = 0; i < vertices.Length; i++) vertices[i].Y += size.Y / 2;
        arrays[(int)Mesh.ArrayType.Vertex] = vertices;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        mesh.SurfaceSetMaterial(0, new StandardMaterial3D { AlbedoColor = new Color(0.42f, 0.41f, 0.38f), Roughness = 0.9f });
        return mesh;
    }

    public static MeshInstance3D Place(Node3D parent, string name, Vector3 at, float yaw = 0, float scale = 1)
    {
        var mi = new MeshInstance3D { Mesh = Get(name), Position = at, Rotation = new Vector3(0, yaw, 0), Scale = Vector3.One * scale };
        parent.AddChild(mi);
        return mi;
    }

    /// <summary>The scale that makes the prop exactly this big.</summary>
    public static Vector3 Fit(string name, Vector3 size) => size / Get(name).GetAabb().Size;

    /// <summary>A closed ammunition crate of the given size standing on <paramref name="foot"/>.</summary>
    public static MeshInstance3D Crate(Vector3 size, Vector3 foot, float yaw = 0)
    {
        var (box, lid) = (Get("ammo_box").GetAabb().Size, Get("ammo_lid").GetAabb().Size);
        var crate = new MeshInstance3D
        {
            Mesh = Get("ammo_box"), Position = foot, Rotation = new Vector3(0, yaw, 0),
            Scale = size / new Vector3(box.X, box.Y + lid.Y, box.Z),
        };
        Place(crate, "ammo_lid", new Vector3(0, box.Y, 0)).Scale = new Vector3(box.X / lid.X, 1, box.Z / lid.Z);
        return crate;
    }
}
