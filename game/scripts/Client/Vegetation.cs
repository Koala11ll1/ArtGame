using System;
using System.Collections.Generic;
using Artillery.Core;
using Godot;
using NightArtillery.Client.Models;

namespace NightArtillery.Client;

/// <summary>
/// Forests and rocks scattered with MultiMesh, one batch per terrain chunk for culling. The desert gets cacti, dry
/// bushes and red boulders instead. Mountains also get a short-range alpine layer.
/// </summary>
public partial class Vegetation : Node3D
{
    private Func<Vector3, bool>? _keepOut;

    /// <param name="keepOut">Places where nothing may grow or lie.</param>
    public static Vegetation Create(GameMap map, TerrainRenderer terrain, float density = 1f, Func<Vector3, bool>? keepOut = null)
    {
        var veg = new Vegetation { Name = "Vegetation", _keepOut = keepOut };
        veg.Build(map, terrain, density);
        return veg;
    }

    private void Build(GameMap map, TerrainRenderer terrain, float density)
    {
        if (density <= 0.01f) return;
        foreach (var spot in map.Spots)
            _plateaus.Add(new((float)spot.Position.X, (float)spot.Position.Z));
        _centers = _plateaus.ToArray();
        terrain.VisibleBasesChanged += UpdateClearings;
        var biome = map.Style.Biome;
        bool desert = biome == Biome.Desert;
        var cache = new MapDetailMeshes();
        bool mountain = biome == Biome.Mountains;
        Mesh[] meshes = desert
            ? [cache.Get("cactus_fork") ?? CactusMesh(0), cache.Get("cactus_hook") ?? CactusMesh(1),
               cache.Get("scrub_dry") ?? BushMesh(), cache.Get("acacia_dry") ?? DeadTreeMesh()]
            : mountain
            ? [cache.Get("pine_wind") ?? PineMesh(0), cache.Get("fir_alpine") ?? FirMesh(),
               cache.Get("snag_split") ?? DeadTreeMesh()]
            : [cache.Get("pine_tall") ?? PineMesh(0), cache.Get("pine_wide") ?? PineMesh(1),
               cache.Get("fir_dense") ?? FirMesh(), cache.Get("snag_split") ?? DeadTreeMesh()];
        var loadedRock = cache.Get(desert ? "sandstone_step" : mountain ? "granite_split" : "boulder_moss");
        var rock = loadedRock ?? RockMesh();
        var bunkers = Bunkers.Positions(map);
        var scatter = new MapDetailScatter(map, terrain, cache, bunkers, Mathf.Min(1, density));
        scatter.ReserveEarthworks();
        float treeLine = biome == Biome.Mountains ? TerrainRenderer.TreeLine : 215f;
        // Halve the old rock chances to compensate for the denser grid.
        var (rockFlat, rockSteep) = biome switch { Biome.Desert => (0.016, 0.07), Biome.Mountains => (0.011, 0.08), _ => (0.005, 0.04) };
        var rng = new Rng(Rng.Hash(map.Seed, 0x7EE5));
        float cells = (desert ? 55 : 51) * Mathf.Sqrt(density);
        float cell = TerrainRenderer.ChunkSize / cells;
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

                // Clip partial cells to the chunk so adjacent batches never double-seed a strip.
                for (int z = 0; z < cells; z++)
                    for (int x = 0; x < cells; x++)
                    {
                        if ((x + 1 > cells || z + 1 > cells) &&
                            rng.NextDouble() > Math.Min(1, cells - x) * Math.Min(1, cells - z)) continue;
                        float px = x0 + (x + (float)rng.Range(0, Math.Min(1, cells - x))) * cell;
                        float pz = z0 + (z + (float)rng.Range(0, Math.Min(1, cells - z))) * cell;
                        px = Math.Min(px, x0 + TerrainRenderer.ChunkSize - .001f);
                        pz = Math.Min(pz, z0 + TerrainRenderer.ChunkSize - .001f);
                        var (h, ny, f) = terrain.Surface(px, pz);
                        float p = desert ? .095f : Math.Min(1, f * 1.12f + .055f);
                        float plateau = scatter.Plateau(px, pz, h);
                        if (!desert) p = Mathf.Max(p, plateau * (mountain ? .09f : .10f));
                        if (ny < .8f) p *= desert ? .3f : .15f;
                        else if (h > treeLine) p *= Mathf.Lerp(desert ? .3f : .15f, 1, plateau);
                        if (rng.NextDouble() < p && (!mountain || plateau > 0 || (h < treeLine && map.Terrain.HeightAt(px, pz) < treeLine)))
                        {
                            int kind = Species(biome, rng.NextDouble(), f, h, ny);
                            float s = (float)rng.Range(0.75, 1.35);
                            if (mountain) s *= 1 - .45f * plateau;
                            if (!scatter.TryGrid(px, pz, s * (desert ? 1.4f : 1f))) continue;
                            var basis = new Basis(Vector3.Up, (float)rng.Range(0, Math.Tau))
                                .Scaled(new Vector3(s, s * (float)rng.Range(0.9, 1.15), s));
                            lists[kind].Add(new Transform3D(basis, new Vector3(px, h - 0.3f, pz)));
                            float tint = (float)rng.Range(0.75, 1.15);
                            colors[kind].Add(new Color(tint, tint * (float)rng.Range(0.92, 1.08), tint, 1));
                        }
                        else if (rng.NextDouble() < (ny < 0.85 ? rockSteep : rockFlat + .012 * plateau))
                        {
                            float s = (float)rng.Range(0.6, 3.2);
                            if (!scatter.TryGrid(px, pz, s * 1.6f)) continue;
                            // Keep strata upright while retaining the irregular boulder rotations.
                            var axis = new Vector3((float)rng.Range(-1, 1), 1, (float)rng.Range(-1, 1)).Normalized();
                            var basis = new Basis(desert ? Vector3.Up : axis, (float)rng.Range(0, Math.Tau))
                                .Scaled(new Vector3(s, s * (float)rng.Range(0.5, 0.9), s * (float)rng.Range(0.8, 1.3)));
                            rocks.Add(new Transform3D(basis, new Vector3(px, h - s * 0.25f, pz)));
                            float g = (float)rng.Range(0.8, 1.1);
                            if (mountain && h > TerrainRenderer.SnowLine) g *= 1.32f;
                            rockColors.Add(desert && loadedRock == null ? new Color(g * 1.35f, g * 0.95f, g * 0.7f) : new Color(g, g, g * 0.97f));
                        }
                    }

                for (int k = 0; k < meshes.Length; k++)
                    AddBatch(meshes[k], lists[k], colors[k], desert ? (k == 2 ? 420 : 650) : 1660, 75, !desert);
                AddBatch(rock, rocks, rockColors, 1500f);
            }
        scatter.Build(this, density);
    }

    private static int Species(Biome biome, double roll, float forest, double height, double normalY)
    {
        if (biome == Biome.Desert)
        {
            double acacia = .05 + Math.Clamp((72 - height) * .0004, -.035, .035);
            double fork = .225 + Math.Clamp((height - 78) * .001, -.1, .1);
            return roll < acacia ? 3 : roll < acacia + .5 ? 2 : roll < acacia + .5 + fork ? 0 : 1;
        }
        if (roll < .06) return biome == Biome.Mountains ? 2 : 3;
        if (biome == Biome.Mountains)
            return roll < .53 + Math.Clamp((.915 - normalY) * 1.6, -.12, .23) ? 0 : 1;
        double interior = .15 * (forest - .56);
        double valley = Math.Clamp((75 - height) * .001, -.07, .07);
        if (roll < .37 + interior) return 0;
        return roll < .67 - valley - interior * .4 ? 1 : 2;
    }

    // A visible castle can be displaced from its public plateau by up to 45 m.
    // Keep only the variable tail of each batch so reveals and respawns need no rescan of the map.
    private const float OpenRadius = 45, FullRadius = 110;
    private readonly List<Vector2> _plateaus = new();
    private Vector2[] _centers = [];
    private readonly List<PlateauBatch> _nearby = new();
    private readonly record struct Candidate(Transform3D Transform, Color Tint, int Spot, float Roll);

    private sealed class PlateauBatch(MultiMesh mesh, int first, List<Candidate> items, int spots)
    {
        public void Refresh(Vector2[] centers, int changed)
        {
            if ((spots & changed) == 0) return;
            int index = first;
            foreach (var item in items)
            {
                var p = item.Transform.Origin;
                float distance = centers[item.Spot].DistanceTo(new(p.X, p.Z));
                if (item.Roll >= Mathf.SmoothStep(OpenRadius, FullRadius, distance)) continue;
                mesh.SetInstanceTransform(index, item.Transform);
                mesh.SetInstanceColor(index++, item.Tint);
            }
            mesh.VisibleInstanceCount = index;
        }
    }

    private void UpdateClearings(Vector2[] visible, int count)
    {
        const float maxOffset = (float)Balance.CircleMaxOffset + .01f;
        int changed = 0;
        for (int i = 0; i < _plateaus.Count; i++)
        {
            var center = _plateaus[i];
            for (int j = 0; j < count; j++)
                if (center.DistanceSquaredTo(visible[j]) <= maxOffset * maxOffset)
                {
                    center = visible[j];
                    break;
                }
            if (_centers[i] == center) continue;
            _centers[i] = center;
            changed |= 1 << i;
        }
        if (changed != 0)
            foreach (var batch in _nearby) batch.Refresh(_centers, changed);
    }

    internal void AddBatch(Mesh mesh, List<Transform3D> xforms, List<Color> colors, float range, float margin = 100, bool shadows = true)
    {
        if (_keepOut != null)
            for (int i = xforms.Count - 1; i >= 0; i--)
                if (_keepOut(xforms[i].Origin))
                {
                    xforms.RemoveAt(i);
                    colors.RemoveAt(i);
                }
        if (xforms.Count == 0) return;
        var mm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            Mesh = mesh,
            InstanceCount = xforms.Count,
        };
        const float reach = FullRadius + (float)Balance.CircleMaxOffset;
        int fixedCount = 0, spots = 0;
        List<Candidate>? nearby = null;
        for (int i = 0; i < xforms.Count; i++)
        {
            var p = xforms[i].Origin;
            int spot = 0;
            while (spot < _plateaus.Count && _plateaus[spot].DistanceSquaredTo(new(p.X, p.Z)) > reach * reach)
                spot++;
            if (spot == _plateaus.Count)
            {
                mm.SetInstanceTransform(fixedCount, xforms[i]);
                mm.SetInstanceColor(fixedCount++, colors[i]);
                continue;
            }
            spots |= 1 << spot;
            // Stable spatial thinning without consuming the biome's RNG stream.
            ulong hash = Rng.Hash(BitConverter.SingleToUInt32Bits(p.X), BitConverter.SingleToUInt32Bits(p.Z));
            (nearby ??= new()).Add(new(xforms[i], colors[i], spot, (hash & 65535) / 65536f));
        }
        if (nearby != null)
        {
            var batch = new PlateauBatch(mm, fixedCount, nearby, spots);
            _nearby.Add(batch);
            batch.Refresh(_centers, spots);
        }
        var plants = new MultiMeshInstance3D
        {
            Multimesh = mm, VisibilityRangeEnd = range, VisibilityRangeEndMargin = margin,
            CastShadow = shadows ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off
        };
        plants.AddToGroup(Graphics.PlantGroup);
        AddChild(plants);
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

