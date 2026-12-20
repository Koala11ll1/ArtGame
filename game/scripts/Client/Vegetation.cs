using System;
using System.Collections.Generic;
using Artillery.Core;
using Godot;
using NightArtillery.Client.Models;

namespace NightArtillery.Client;

/// <summary>
/// Forests and rocks scattered with MultiMesh, one batch per terrain chunk for culling. The desert gets cacti, dry
/// bushes and red boulders instead; the mountains keep their trees below the tree line and have more scree.
/// </summary>
public partial class Vegetation : Node3D
{
    public static Vegetation Create(GameMap map, TerrainRenderer terrain, float density = 1f)
    {
        var veg = new Vegetation { Name = "Vegetation" };
        veg.Build(map, terrain, density);
        return veg;
    }

    private void Build(GameMap map, TerrainRenderer terrain, float density)
    {
        if (density <= 0.01f) return;
        var biome = map.Style.Biome;
        bool desert = biome == Biome.Desert;
        var meshes = desert
            ? new[] { CactusMesh(0), CactusMesh(1), BushMesh(), DeadTreeMesh() }
            : new[] { PineMesh(0), PineMesh(1), FirMesh(), DeadTreeMesh() };
        var rock = RockMesh();
        var bunkers = Bunkers.Positions(map);
        float treeLine = biome == Biome.Mountains ? TerrainRenderer.TreeLine : 215f;
        // Chance of a rock on flat ground and on steep slopes
        var (rockFlat, rockSteep) = biome switch { Biome.Desert => (0.012, 0.09), Biome.Mountains => (0.014, 0.11), _ => (0.006, 0.05) };
        var rng = new Rng(Rng.Hash(map.Seed, 0x7EE5));
        float cell = 11f / Mathf.Sqrt(density);
        float extent = (float)Balance.MapHalf + 450;
        int chunks = Mathf.CeilToInt(extent * 2 / TerrainRenderer.ChunkSize);

        for (int cz = 0; cz < chunks; cz++)
            for (int cx = 0; cx < chunks; cx++)
            {
                float x0 = -extent + cx * TerrainRenderer.ChunkSize, z0 = -extent + cz * TerrainRenderer.ChunkSize;
                var lists = new List<Transform3D>[meshes.Length];
                var colors = new List<Color>[meshes.Length];
                for (int k = 0; k < meshes.Length; k++) { lists[k] = new(); colors[k] = new(); }
                var rocks = new List<Transform3D>();
                var rockColors = new List<Color>();

                for (float z = z0; z < z0 + TerrainRenderer.ChunkSize; z += cell)
                    for (float x = x0; x < x0 + TerrainRenderer.ChunkSize; x += cell)
                    {
                        double px = x + rng.Range(0, cell), pz = z + rng.Range(0, cell);
                        float f = terrain.ForestDensity(px, pz);
                        double h = map.Terrain.HeightAt(px, pz);
                        var n = map.Terrain.NormalAt(px, pz, 2);
                        double roll = rng.NextDouble();
                        if (bunkers.Exists(k => new Vector2((float)px - k.At.X, (float)pz - k.At.Z).Length() < Bunkers.Clearing)) continue;

                        // Sparse lone trees in fields too; in the desert only scattered cacti and bushes.
                        float p = desert ? 0.03f * (1 - terrain.ClearingAt(px, pz)) : f * 0.95f + 0.025f * (1 - terrain.ClearingAt(px, pz));
                        if (h > treeLine || n.Y < 0.8) p *= desert ? 0.3f : 0.15f;
                        if (roll < p && terrain.ClearingAt(px, pz) < 0.05f)
                        {
                            int kind = desert
                                ? (rng.NextDouble() < 0.5 ? 2 : rng.NextDouble() < 0.1 ? 3 : rng.NextInt(2))
                                : rng.NextDouble() < 0.06 ? 3 : (rng.NextDouble() < 0.35 ? 2 : rng.NextInt(2));
                            float s = (float)rng.Range(0.75, 1.35);
                            var basis = new Basis(Vector3.Up, (float)rng.Range(0, Math.Tau))
                                .Scaled(new Vector3(s, s * (float)rng.Range(0.9, 1.15), s));
                            lists[kind].Add(new Transform3D(basis, new Vector3((float)px, (float)h - 0.3f, (float)pz)));
                            float tint = (float)rng.Range(0.75, 1.15);
                            colors[kind].Add(new Color(tint, tint * (float)rng.Range(0.92, 1.08), tint, 1));
                        }
                        else if (rng.NextDouble() < (n.Y < 0.85 ? rockSteep : rockFlat))
                        {
                            float s = (float)rng.Range(0.6, 3.2);
                            var basis = new Basis(new Vector3((float)rng.Range(-1, 1), 1, (float)rng.Range(-1, 1)).Normalized(), (float)rng.Range(0, Math.Tau))
                                .Scaled(new Vector3(s, s * (float)rng.Range(0.5, 0.9), s * (float)rng.Range(0.8, 1.3)));
                            rocks.Add(new Transform3D(basis, new Vector3((float)px, (float)h - s * 0.25f, (float)pz)));
                            float g = (float)rng.Range(0.8, 1.1);
                            rockColors.Add(desert ? new Color(g * 1.35f, g * 0.95f, g * 0.7f) : new Color(g, g, g * 0.97f));
                        }
                    }

                for (int k = 0; k < meshes.Length; k++)
                    AddBatch(meshes[k], lists[k], colors[k], 2200f);
                AddBatch(rock, rocks, rockColors, 1500f);
            }
    }

    private void AddBatch(Mesh mesh, List<Transform3D> xforms, List<Color> colors, float range)
    {
        if (xforms.Count == 0) return;
        var mm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            Mesh = mesh,
            InstanceCount = xforms.Count,
        };
        for (int i = 0; i < xforms.Count; i++)
        {
            mm.SetInstanceTransform(i, xforms[i]);
            mm.SetInstanceColor(i, colors[i]);
        }
        AddChild(new MultiMeshInstance3D { Multimesh = mm, VisibilityRangeEnd = range, VisibilityRangeEndMargin = 100 });
    }

    // ─────────────── Meshes ───────────────

    private static ArrayMesh PineMesh(int variant)
    {
        var b = new MeshBuilder();
        float height = variant == 0 ? 15f : 11f;
        b.VertexColor = new Color(0.17f, 0.12f, 0.08f);
        b.Cylinder("foliage", Vector3.Zero, 0.32f, 0.12f, height * 0.75f, 6, capTop: false);
        int layers = variant == 0 ? 5 : 4;
        for (int i = 0; i < layers; i++)
        {
            float t = (float)i / layers;
            float y = height * (0.3f + 0.62f * t);
            float r = Mathf.Lerp(3.1f, 1.0f, t) * (variant == 0 ? 1f : 1.15f);
            float g = 0.85f + 0.3f * t;
            b.VertexColor = new Color(0.055f * g, 0.095f * g, 0.050f * g);
            b.Cylinder("foliage", new Vector3(0, y - 0.8f, 0), r * 0.55f, r, 0.8f, 8, capTop: false, smooth: false, angleOffset: i * 0.4f);
            b.VertexColor = new Color(0.075f * g, 0.125f * g, 0.065f * g);
            b.Cylinder("foliage", new Vector3(0, y, 0), r, 0.0f, height * 0.32f, 8, capTop: false, smooth: false, angleOffset: i * 0.4f);
        }
        return b.Build(Materials.All);
    }

    private static ArrayMesh FirMesh()
    {
        var b = new MeshBuilder();
        b.VertexColor = new Color(0.15f, 0.11f, 0.08f);
        b.Cylinder("foliage", Vector3.Zero, 0.3f, 0.2f, 2.0f, 6, capTop: false);
        b.VertexColor = new Color(0.045f, 0.085f, 0.055f);
        b.Cylinder("foliage", new Vector3(0, 1.4f, 0), 3.4f, 0f, 9.5f, 10, capTop: false, smooth: false);
        b.Disk("foliage", new Vector3(0, 1.4f, 0), 3.4f, 10, false);
        b.VertexColor = new Color(0.06f, 0.11f, 0.07f);
        b.Cylinder("foliage", new Vector3(0, 4.5f, 0), 2.6f, 0f, 7.5f, 10, capTop: false, smooth: false, angleOffset: 0.3f);
        return b.Build(Materials.All);
    }

    /// <summary>Saguaro-like column with one or two arms.</summary>
    private static ArrayMesh CactusMesh(int variant)
    {
        var b = new MeshBuilder();
        float h = variant == 0 ? 5.5f : 3.8f;
        b.VertexColor = new Color(0.12f, 0.17f, 0.08f);
        b.Cylinder("foliage", Vector3.Zero, 0.32f, 0.3f, h, 10, capTop: false);
        b.Sphere("foliage", new Vector3(0, h, 0), new Vector3(0.3f, 0.3f, 0.3f), 4, 10);
        foreach (var (side, y, len) in variant == 0 ? new[] { (1, 2.0f, 1.8f), (-1, 2.8f, 1.4f) } : new[] { (1, 1.5f, 1.3f) })
        {
            b.VertexColor = new Color(0.11f, 0.16f, 0.075f);
            b.Tube("foliage", new Vector3(0, y, 0), new Vector3(side * 0.85f, y + 0.15f, 0), 0.2f, 0.2f, 8);
            b.Cylinder("foliage", new Vector3(side * 0.85f, y, 0), 0.21f, 0.19f, len, 8, capTop: false);
            b.Sphere("foliage", new Vector3(side * 0.85f, y + len, 0), new Vector3(0.19f, 0.19f, 0.19f), 4, 8);
        }
        return b.Build(Materials.All);
    }

    /// <summary>Low dry bush: a few squashed blobs in dusty olive and straw colours.</summary>
    private static ArrayMesh BushMesh()
    {
        var b = new MeshBuilder();
        var rng = new Random(5);
        for (int i = 0; i < 6; i++)
        {
            float g = 0.8f + 0.4f * (float)rng.NextDouble();
            b.VertexColor = i % 2 == 0 ? new Color(0.17f * g, 0.16f * g, 0.08f * g) : new Color(0.24f * g, 0.2f * g, 0.11f * g);
            var c = new Vector3((float)rng.NextDouble() * 1.4f - 0.7f, 0.35f, (float)rng.NextDouble() * 1.4f - 0.7f);
            float r = 0.5f + 0.4f * (float)rng.NextDouble();
            b.Sphere("foliage", c, new Vector3(r, r * 0.6f, r), 4, 7);
        }
        return b.Build(Materials.All);
    }

    private static ArrayMesh DeadTreeMesh()
    {
        var b = new MeshBuilder();
        b.VertexColor = new Color(0.20f, 0.17f, 0.14f);
        b.Tube("foliage", Vector3.Zero, new Vector3(0.3f, 9, 0.2f), 0.35f, 0.1f, 6);
        b.Tube("foliage", new Vector3(0.1f, 4, 0), new Vector3(2.2f, 6.5f, 0.6f), 0.13f, 0.04f, 5);
        b.Tube("foliage", new Vector3(0.2f, 5.5f, 0), new Vector3(-1.8f, 7.8f, -0.5f), 0.11f, 0.03f, 5);
        b.Tube("foliage", new Vector3(0.25f, 7, 0.1f), new Vector3(1.0f, 9.5f, -1.1f), 0.08f, 0.02f, 5);
        return b.Build(Materials.All);
    }

    private static ArrayMesh RockMesh()
    {
        // Icosphere with deterministic displacement and flat shading
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        st.SetSmoothGroup(uint.MaxValue);
        float t = (1f + Mathf.Sqrt(5f)) / 2f;
        var verts = new List<Vector3>
        {
            new(-1, t, 0), new(1, t, 0), new(-1, -t, 0), new(1, -t, 0),
            new(0, -1, t), new(0, 1, t), new(0, -1, -t), new(0, 1, -t),
            new(t, 0, -1), new(t, 0, 1), new(-t, 0, -1), new(-t, 0, 1),
        };
        int[] f =
        {
            0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11, 1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8,
            3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9, 4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1,
        };
        // One subdivision
        var faces = new List<int>();
        var cache = new Dictionary<long, int>();
        int Mid(int a, int b)
        {
            long key = ((long)Math.Min(a, b) << 32) | (uint)Math.Max(a, b);
            if (cache.TryGetValue(key, out int m)) return m;
            verts.Add(((verts[a] + verts[b]) / 2).Normalized() * verts[a].Length());
            cache[key] = verts.Count - 1;
            return verts.Count - 1;
        }
        for (int i = 0; i < f.Length; i += 3)
        {
            int a = f[i], b = f[i + 1], c = f[i + 2];
            int ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
            faces.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
        }
        var noise = new PerlinNoise(99);
        var disp = new Vector3[verts.Count];
        for (int i = 0; i < verts.Count; i++)
        {
            var d = verts[i].Normalized();
            float k = 0.75f + 0.45f * (float)noise.Fbm(d.X * 1.7 + 3, d.Z * 1.7 + d.Y * 1.3, 3);
            disp[i] = d * k * new Vector3(1, d.Y < 0 ? 0.5f : 0.8f, 1);
        }
        for (int i = 0; i < faces.Count; i += 3)
        {
            // Reverse order: Godot front faces are clockwise
            foreach (int k in new[] { faces[i], faces[i + 2], faces[i + 1] })
            {
                st.SetColor(new Color(0.95f, 0.95f, 0.95f));
                st.AddVertex(disp[k]);
            }
        }
        st.GenerateNormals();
        var mesh = st.Commit();
        mesh.SurfaceSetMaterial(0, Materials.Get("rock"));
        return mesh;
    }
}

