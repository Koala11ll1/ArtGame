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

    public static Mesh Get(string name)
    {
        if (Meshes.TryGetValue(name, out var m)) return m;
        var root = GD.Load<PackedScene>($"res://assets/props/{name}.glb").Instantiate<Node>();
        var mi = root as MeshInstance3D ?? (MeshInstance3D)root.FindChildren("*", nameof(MeshInstance3D), true, false)[0];
        m = mi.Mesh;
        root.Free();
        return Meshes[name] = m;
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
