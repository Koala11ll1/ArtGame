using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Artillery.Core;
using Godot;
using NightArtillery.Client.Models;

namespace NightArtillery.Client;

/// <summary>
/// Builds the visible ground from <see cref="Terrain.HeightAt"/>: chunked ArrayMeshes with vertex colors
/// (r = trampled ground near spots, g = forest floor). Chunks outside the playable map are coarser;
/// skirts hide cracks between resolutions. The mesh is visual only — shells collide with Core.
/// </summary>
public partial class TerrainRenderer : Node3D
{
    public const float ChunkSize = 300f;
    public const float Extent = 2100f; // half-size of the rendered area (map half is 1350)
    public const float FineStep = 5f;
    public const float CoarseStep = 15f;

    private GameMap _map = null!;
    private PerlinNoise _forest = null!;
    private ShaderMaterial _material = null!;

    /// <summary>The ground's own material, for earth heaped up elsewhere.</summary>
    public Material Ground => _material;

    public static TerrainRenderer Create(GameMap map)
    {
        var r = new TerrainRenderer { Name = "Terrain", _map = map };
        r._forest = new PerlinNoise(Rng.Hash(map.Seed, 77));
        r.Build();
        return r;
    }

    internal event Action<Vector2[], int>? VisibleBasesChanged;

    /// <summary>Bases whose depot stairs are open: the ground over them is not drawn.</summary>
    public void SetHoles(IEnumerable<Vector3> bases)
    {
        var at = new Vector2[Balance.MaxPlayers];
        int n = 0;
        foreach (var b in bases) at[n++] = new Vector2(b.X, b.Z);
        VisibleBasesChanged?.Invoke(at, n);
        _material.SetShaderParameter("holes", at);
        _material.SetShaderParameter("hole_count", n);
    }

    /// <summary>Mountain map: snow above this height, normal tree limit at <see cref="TreeLine"/>.</summary>
    public const float SnowLine = 245f;
    public const float TreeLine = 190f;

    /// <summary>0..1 forest density used by both the ground tint and tree placement.</summary>
    public float ForestDensity(double x, double z)
    {
        if (_map.Style.Biome == Biome.Desert) return 0;
        double n = _forest.Fbm(x / 420.0, z / 420.0, 4) * 0.5 + 0.5;
        double d = Mathf.SmoothStep(0.47f, 0.62f, (float)n);
        if (_map.Style.Biome == Biome.Mountains)
            d *= 1 - Mathf.SmoothStep(TreeLine - 40, TreeLine, (float)_map.Terrain.HeightAt(x, z));
        // Thin the canopy on the plateau. Vegetation handles the actual gun clearance.
        foreach (var s in _map.Spots)
        {
            double dist = Vec3.HorizontalDistance(new Vec3(x, 0, z), s.Position);
            d *= .10f + .90f * Mathf.SmoothStep(110f, 180f, (float)dist);
        }
        return (float)d;
    }

    public float ClearingAt(double x, double z)
    {
        float c = 0;
        foreach (var s in _map.Spots)
        {
            double dist = Vec3.HorizontalDistance(new Vec3(x, 0, z), s.Position);
            c = Mathf.Max(c, 1f - Mathf.SmoothStep(30f, 155f, (float)dist));
        }
        return c;
    }

    private void Build()
    {
        var material = new ShaderMaterial { Shader = GD.Load<Shader>("res://assets/shaders/terrain.gdshader") };
        _material = material;
        const float edge = 0.1f;
        material.SetShaderParameter("hole_rect", new Vector4(DepotModel.StairX0 - edge, DepotModel.StairZ0 - edge, DepotModel.StairX1 + edge, DepotModel.StairZ1 + edge));
        // Ground textures made by tools/textures/terrain_textures.py; without them the shader keeps its procedural look.
        foreach (var layer in new[] { "grass", "dirt", "rock", "cliff", "forest", "sand" })
            foreach (var kind in new[] { "albedo", "normal" })
            {
                string path = $"res://assets/textures/terrain/{layer}_{kind}.png";
                if (ResourceLoader.Exists(path)) material.SetShaderParameter($"{layer}_{kind}", GD.Load<Texture2D>(path));
            }
        var biome = _map.Style.Biome;
        material.SetShaderParameter("biome", (int)biome);
        material.SetShaderParameter("snow_line", biome switch { Biome.Desert => 100000f, Biome.Mountains => SnowLine, _ => 200f });
        material.SetShaderParameter("rock_slope", biome == Biome.Mountains ? 0.16f : 0.22f);
        if (_map.Style.Time == DayTime.Day) material.SetShaderParameter("snow_color", new Color(0.72f, 0.75f, 0.8f));
        else if (biome == Biome.Desert) material.SetShaderParameter("ground_tint", new Vector3(0.62f, 0.5f, 0.36f));
        int n = Mathf.CeilToInt(Extent * 2 / ChunkSize);
        var jobs = new List<(int cx, int cz)>();
        for (int cz = 0; cz < n; cz++)
            for (int cx = 0; cx < n; cx++)
                jobs.Add((cx, cz));

        var results = new ChunkData[jobs.Count];
        Parallel.For(0, jobs.Count, i =>
        {
            var (cx, cz) = jobs[i];
            float x0 = -Extent + cx * ChunkSize, z0 = -Extent + cz * ChunkSize;
            results[i] = BuildChunk(x0, z0);
        });

        foreach (var data in results)
        {
            var samples = new Vector3[data.Width * data.Width];
            for (int k = 0; k < samples.Length; k++)
                samples[k] = new(data.V[k].Y, data.N[k].Y, data.C[k].G / .9f);
            _surface[new((int)(data.Origin.X / ChunkSize), (int)(data.Origin.Z / ChunkSize))] = (samples, data.Width);
            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = data.V;
            arrays[(int)Mesh.ArrayType.Normal] = data.N;
            arrays[(int)Mesh.ArrayType.Color] = data.C;
            arrays[(int)Mesh.ArrayType.Index] = data.I;
            var mesh = new ArrayMesh();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            mesh.SurfaceSetMaterial(0, material);
            AddChild(new MeshInstance3D
            {
                Mesh = mesh,
                Position = data.Origin,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.On,
                Name = $"Chunk_{data.Origin.X}_{data.Origin.Z}",
            });
        }
    }

    // Reuse the rendered triangles for decoration instead of resampling procedural noise per plant.
    private readonly Dictionary<Vector2I, (Vector3[] Samples, int Width)> _surface = new();

    internal (float Height, float NormalY, float Forest) Surface(float x, float z)
    {
        int cx = Mathf.FloorToInt(x / ChunkSize), cz = Mathf.FloorToInt(z / ChunkSize);
        var (data, width) = _surface[new Vector2I(cx, cz)];
        float step = ChunkSize / (width - 1);
        float u = (x - cx * ChunkSize) / step, v = (z - cz * ChunkSize) / step;
        int i = Math.Min((int)u, width - 2), j = Math.Min((int)v, width - 2);
        u -= i;
        v -= j;
        int a = i + j * width;
        var b = data[a + 1];
        var c = data[a + width];
        var sample = u + v <= 1
            ? data[a] * (1 - u - v) + b * u + c * v
            : data[a + width + 1] * (u + v - 1) + b * (1 - v) + c * (1 - u);
        return (sample.X, sample.Y, sample.Z);
    }

    private sealed class ChunkData
    {
        public int Width;
        public Vector3 Origin;
        public Vector3[] V = Array.Empty<Vector3>();
        public Vector3[] N = Array.Empty<Vector3>();
        public Color[] C = Array.Empty<Color>();
        public int[] I = Array.Empty<int>();
    }

    private ChunkData BuildChunk(float x0, float z0)
    {
        bool inside = Math.Max(Math.Abs(x0 + ChunkSize / 2), Math.Abs(z0 + ChunkSize / 2)) < Balance.MapHalf + ChunkSize;
        float step = inside ? FineStep : CoarseStep;
        int q = Mathf.RoundToInt(ChunkSize / step);
        int w = q + 1;
        var t = _map.Terrain;
        var origin = new Vector3(x0, 0, z0);

        var v = new List<Vector3>(w * w + 4 * w);
        var nrm = new List<Vector3>(w * w + 4 * w);
        var col = new List<Color>(w * w + 4 * w);
        var idx = new List<int>(q * q * 6 + q * 24);

        for (int j = 0; j < w; j++)
            for (int i = 0; i < w; i++)
            {
                double x = x0 + i * step, z = z0 + j * step;
                double h = t.HeightAt(x, z);
                var n = t.NormalAt(x, z, step * 0.5);
                v.Add(new Vector3(i * step, (float)h, j * step));
                nrm.Add(new Vector3((float)n.X, (float)n.Y, (float)n.Z));
                col.Add(new Color(ClearingAt(x, z), ForestDensity(x, z) * 0.9f, 0f, 1f));
            }

        for (int j = 0; j < q; j++)
            for (int i = 0; i < q; i++)
            {
                int a = j * w + i, b = a + 1, c = a + w, d = c + 1;
                // Clockwise when seen from above = front face in Godot
                idx.AddRange(new[] { a, b, c, b, d, c });
            }

        // Skirts: hang each border edge 8 m down so neighbouring LODs never show gaps.
        void Skirt(int start, int stride, bool flip)
        {
            for (int k = 0; k < q; k++)
            {
                int a = start + k * stride, b = start + (k + 1) * stride;
                int a2 = v.Count;
                v.Add(v[a] + Vector3.Down * 8); nrm.Add(nrm[a]); col.Add(col[a]);
                int b2 = v.Count;
                v.Add(v[b] + Vector3.Down * 8); nrm.Add(nrm[b]); col.Add(col[b]);
                if (flip) idx.AddRange(new[] { a, a2, b, b, a2, b2 });
                else idx.AddRange(new[] { a, b, a2, b, b2, a2 });
            }
        }
        Skirt(0, 1, false);              // north edge (z0)
        Skirt(q * w, 1, true);           // south edge
        Skirt(0, w, true);               // west edge
        Skirt(q, w, false);              // east edge

        return new ChunkData { Width = w, Origin = origin, V = v.ToArray(), N = nrm.ToArray(), C = col.ToArray(), I = idx.ToArray() };
    }
}
