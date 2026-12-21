using System;
using System.Linq;
using System.Collections.Generic;
using Godot;

namespace NightArtillery.Client;

internal sealed class MapDetailMeshes
{
    private readonly Dictionary<string, Mesh?> _models = new();
    private readonly StandardMaterial3D _plain = Matte();
    private readonly StandardMaterial3D _bark = Matte();

    private readonly ShaderMaterial _grass = new() { Shader = GD.Load<Shader>("res://assets/shaders/grass.gdshader") };

    private static StandardMaterial3D Matte() => new()
    {
        VertexColorUseAsAlbedo = true,
        VertexColorIsSrgb = false,
        Roughness = .94f,
    };

    public Mesh? Get(string name)
    {
        if (_models.TryGetValue(name, out var cached)) return cached;
        bool tree = name.StartsWith("pine_", StringComparison.Ordinal) ||
            name.StartsWith("fir_", StringComparison.Ordinal) || name is "snag_split" or "acacia_dry";
        string folder = tree ? "trees" : "props/map";
        string path = $"res://assets/{folder}/{name}.glb";
        Mesh? mesh = null;
        if (ResourceLoader.Exists(path) && GD.Load<PackedScene>(path) is { } scene)
        {
            var root = scene.Instantiate();
            var node = root as MeshInstance3D ??
                root.FindChildren("*", "MeshInstance3D", true, false).FirstOrDefault() as MeshInstance3D;
            if (node?.Mesh is { } source && source.GetSurfaceCount() == 1)
            {
                mesh = (Mesh)source.Duplicate();
                if (tree) _bark.AlbedoTexture ??= GD.Load<Texture2D>("res://assets/trees/bark_albedo.png");
                mesh.SurfaceSetMaterial(0, name.StartsWith("grass_", StringComparison.Ordinal) ? _grass : tree ? _bark : _plain);
                mesh.ResourceName = name;
            }
            root.Free();
        }
        return _models[name] = mesh;
    }
}
