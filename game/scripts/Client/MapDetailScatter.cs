using System;
using System.Collections.Generic;
using Artillery.Core;
using Godot;

namespace NightArtillery.Client;

/// <summary>Placement data lives only during construction. No physics bodies or gameplay state.</summary>
internal sealed class MapDetailScatter(GameMap map, TerrainRenderer terrain, MapDetailMeshes meshes,
    List<(Vector3 At, float Yaw)> bunkers, float density)
{
    private const float SmallRange = 160;
    private const float Half = (float)Balance.MapHalf;
    private readonly Dictionary<Vector2I, List<(Vector2 At, float Radius)>> _occupied = new();
    private readonly Dictionary<(string Name, Vector2I Cell), List<Transform3D>> _groups = new();

    private static Vector2I Cell(Vector2 p, float size) =>
        new(Mathf.FloorToInt((p.X + Half) / size), Mathf.FloorToInt((p.Y + Half) / size));

    private readonly List<(float X, float Z, float Radius)> _grid = new();
    private readonly List<Vector3> _camps = new();

    // Reserve trenches first. Grid neighbours may overlap one another, but not earthworks.
    public bool TryGrid(float x, float z, float radius)
    {
        if (!Free(new(x, z), radius, true)) return false;
        _grid.Add((x, z, radius));
        return true;
    }

    private void Reserve(float x, float z, float radius)
    {
        Vector2 p = new(x, z);
        var cell = Cell(p, 12);
        if (!_occupied.TryGetValue(cell, out var list)) _occupied[cell] = list = new();
        list.Add((p, radius));
    }

    // Fade back into normal altitude rules on the shoulders of the flattened summit.
    public float Plateau(float x, float z, float height)
    {
        foreach (var spot in map.Spots)
        {
            double dx = spot.Position.X - x, dz = spot.Position.Z - z;
            double d2 = dx * dx + dz * dz;
            if (d2 >= 165 * 165 || height > spot.Position.Y + 18) continue;
            return 1 - Mathf.SmoothStep(110, 165, (float)Math.Sqrt(d2));
        }
        return 0;
    }

    private bool Clear(float x, float z, float radius)
    {
        Vector2 p = new(x, z);
        foreach (var (at, _) in bunkers)
            if (p.DistanceSquaredTo(new(at.X, at.Z)) < (Bunkers.Clearing + radius) * (Bunkers.Clearing + radius)) return false;
        // Castle clearance is applied to the finished batches using visible positions.
        return true;
    }

    private bool Free(Vector2 p, float radius, bool grid = false) => Free(p, radius, out _, grid);

    private bool Free(Vector2 p, float radius, out bool edge, bool grid = false)
    {
        edge = false;
        if ((!grid && Math.Max(Math.Abs(p.X), Math.Abs(p.Y)) + radius > Half) || !Clear(p.X, p.Y, radius)) return false;
        var cell = Cell(p, 12);
        for (int i = -1; i <= 1; i++)
            for (int j = -1; j <= 1; j++)
                if (_occupied.TryGetValue(cell + new Vector2I(i, j), out var list))
                    foreach (var (at, r) in list)
                    {
                        float d = p.DistanceSquaredTo(at);
                        if (d < (r + radius) * (r + radius)) return false;
                        // Trench sections reserve 2 m, outcrops and larger rocks more.
                        if (r >= 2 && d < (r + 4) * (r + 4)) edge = true;
                    }
        return true;
    }

    private Rng Stream(string name, int x, int z)
    {
        ulong seed = map.Seed;
        foreach (char c in name) seed = Rng.Hash(seed, c);
        return new(Rng.Hash(seed, (ulong)(x * 100 + z)));
    }

    public void ReserveEarthworks()
    {
        Lines(false, 108);
        Lines(true, 45);
        Large("foxhole", 72, 0, 1, 1);
    }

    public void Build(Vegetation owner, float treeDensity)
    {
        foreach (var at in _camps) Models.Hearth.Camp(owner, at);
        foreach (var (x, z, radius) in _grid) Reserve(x, z, radius);
        switch (map.Style.Biome)
        {
            case Biome.ForestHills:
                Large("cart_wreck", 12, 0, 1, 1);
                Large("fence_split", 60, 4, 3, 5);
                Formations("moss", 8);
                Logs();
                Patches("fern_patch", 81, .94f);
                Patches("twig_litter", 24, .72f);
                Patches("grass_meadow", 120, .9f);
                PlateauPatches("heather", "grass_meadow");
                break;
            case Biome.Desert:
                Large("truck_husk", 10, 0, 1, 1);
                Large("fence_canvas", 42, 3, 2, 3);
                Formations("red", 12);
                Logs();
                Patches("cactus_hook", 81, 1.4f);
                Patches("scrub_dry", 24, 1.1f);
                Patches("acacia_dry", 6, 1.8f);
                Patches("shale_red", 72, 1.15f);
                Patches("grass_straw", 64, .8f);
                PlateauPatches("scrub_dry", "grass_straw");
                break;
            case Biome.Mountains:
                Large("trailer_wreck", 8, 0, 1, 1);
                Large("fence_pass", 36, 3, 2, 4);
                Formations("granite", 16);
                Logs();
                Patches("scree_patch", 52, 1.42f);
                Alpine(owner, treeDensity);
                break;
        }
        foreach (var ((name, _), transforms) in _groups)
        {
            if (meshes.Get(name) is not { } mesh) continue;
            var colors = new List<Color>(transforms.Count);
            foreach (var transform in transforms)
            {
                float g = .97f + .1f * Mathf.Sin(transform.Origin.X);
                colors.Add(new Color(g, g, g));
            }
            float range = Range(name);
            owner.AddBatch(mesh, transforms, colors, range, range == SmallRange ? 20 : 50, range >= 600);
        }
    }

    // Keep only one chunk of transforms in managed memory, even at D = 4.
    private void Alpine(Vegetation owner, float scale)
    {
        const int size = 150;
        var noise = new PerlinNoise(Rng.Hash(map.Seed, 0xA1F));
        float cells = 50 * Mathf.Sqrt(scale);
        for (int cx = 0; cx < 2 * Half / size; cx++)
            for (int cz = 0; cz < 2 * Half / size; cz++)
            {
                var rng = Stream("alpine", cx, cz);
                var batches = new Dictionary<string, (List<Transform3D> Items, List<Color> Colors)>();
                int n = (int)cells + (rng.NextDouble() < cells % 1 ? 1 : 0);
                float step = (float)size / n;
                for (int i = 0; i < n; i++)
                    for (int j = 0; j < n; j++)
                    {
                        float x = cx * size - Half + (i + (float)rng.Range(.08, .92)) * step;
                        float z = cz * size - Half + (j + (float)rng.Range(.08, .92)) * step;
                        var (h, y, forest) = terrain.Surface(x, z);
                        Vector2 p = new(x, z);
                        float plateau = Plateau(x, z, h);
                        if (y < .69f || (h >= TerrainRenderer.SnowLine && rng.NextDouble() >= plateau)
                            || !Free(p, .35f, out bool edge)) continue;

                        double patch = noise.Fbm(x / 54, z / 54, 2);
                        bool high = h >= TerrainRenderer.TreeLine;
                        double chance = high ? .027 * (230 - h) / 40 :
                            .048 + .10 * forest + (h < 120 ? .045 : 0) + patch * .12;
                        if (plateau > 0)
                        {
                            // Favour low cover over a second dense canopy beside the gun.
                            chance = chance * (1 - plateau) + .018 * plateau;
                            if (rng.NextDouble() < plateau * (.38 - .6 * patch)) continue;
                        }
                        string name;
                        float s;
                        bool tree = y > .76f && rng.NextDouble() < chance
                            && Free(p, 1.3f) && (plateau > 0 || map.Terrain.HeightAt(x, z) < 230);
                        if (tree)
                        {
                            name = high || rng.NextDouble() < .42 ? "pine_wind" : "fir_alpine";
                            s = (float)rng.Range(.7, 1.08) * (high ? .48f : 1 - .45f * plateau);
                            Reserve(x, z, s);
                        }
                        else
                        {
                            double roll = rng.NextDouble();
                            if (roll < (edge ? .83 : .23 + .13 * plateau + 2.6 * patch + (y < .92 ? .12 : 0))
                                && Free(p, 1.25f))
                            {
                                double mix = noise.Sample(x / 32 + 11, z / 32) + rng.Range(-.075, .075);
                                name = mix < -.12 ? "heather" : mix < 0 ? "juniper_spread" :
                                    mix < .13 ? "alpine_scrub" : "dwarf_pine";
                                s = (float)rng.Range(.85, 1.42);
                            }
                            else
                            {
                                double kind = rng.NextDouble();
                                name = kind < .04 ? "boulder_moss" :
                                    kind < .19 && patch < -.08 ? "alpine_bloom" :
                                    kind < .33 && forest > .12 ? "fern_patch" : "grass_alpine";
                                s = (float)rng.Range(.95, 1.65) * (name == "grass_alpine" ? 1.65f :
                                    name == "boulder_moss" ? .55f : 1);
                            }
                        }
                        var up = tree || y > .995f ? Vector3.Up : SurfaceNormal(p, .8f);
                        var basis = new Basis(new Quaternion(Vector3.Up, up)) *
                            new Basis(Vector3.Up, (float)rng.Range(0, Math.Tau));
                        if (!batches.TryGetValue(name, out var batch)) batches[name] = batch = (new(), new());
                        batch.Items.Add(new(basis.Scaled(Vector3.One * s), new(x, tree ? h - .3f : h, z)));
                        float tint = (float)rng.Range(.72, 1.08);
                        batch.Colors.Add(new(tint, tint, tint));
                    }
                foreach (var (name, batch) in batches)
                {
                    if (meshes.Get(name) is not { } mesh) continue;
                    int range = name switch
                    {
                        "pine_wind" or "fir_alpine" => 440,
                        "heather" or "juniper_spread" or "alpine_scrub" or "dwarf_pine" => 240,
                        _ => 120
                    };
                    // The original long-range canopy still casts shadows.
                    owner.AddBatch(mesh, batch.Items, batch.Colors, range, 15, shadows: false);
                }
            }
    }

    private static float Range(string name) => name switch
    {
        "fallen_pine" or "log_root" or "log_snap" or "log_dry" => 350,
        "ditch" or "elbow" or "end" or "breach" or "collapse" or "gully" or "foxhole" => 480,
        "cactus_hook" or "cactus_fork" or "acacia_dry" => 550,
        "scrub_dry" => 350,
        _ when name.StartsWith("slab_") || name.StartsWith("spire_") || name.StartsWith("cluster_") => 1500,
        "cart_wreck" or "truck_husk" or "trailer_wreck" or
        "fence_split" or "fence_canvas" or "fence_pass" => 850,
        _ => SmallRange
    };

    private bool Suitable(string name, Vector2 p, float h, float y)
    {
        float f = terrain.Surface(p.X, p.Y).Forest;
        bool plateau = Plateau(p.X, p.Y, h) > 0;
        return name switch
        {
            "fern_patch" or "twig_litter" => f > .48f && y > .84f,
            "heather" => y > .88f,
            "grass_meadow" => (plateau || f < .2f) && y > .93f,
            "log_root" or "log_snap" => y > .93f && (plateau || (f > .05f &&
                (map.Style.Biome != Biome.Mountains || h < TerrainRenderer.TreeLine))),
            "log_dry" => y > .94f,
            "foxhole" => y > .98f,
            "cactus_hook" or "scrub_dry" or "acacia_dry" => y > .91f,
            "fallen_pine" => f is > .08f and < .75f && y > .95f,
            "fence_split" or "cart_wreck" => f is > .015f and < .38f && y >= .94f,
            "grass_straw" => y > .96f && (plateau || h < 115),
            "shale_red" => y < .94f || h > 95,
            "scree_patch" => h > TerrainRenderer.SnowLine || y < .9f,
            "fence_pass" => y > .96f && h > 105 && h < TerrainRenderer.SnowLine,
            "trailer_wreck" => y >= .94f && h < TerrainRenderer.SnowLine,
            "truck_husk" => y >= .96f && h < 115,
            "fence_canvas" => y >= .97f && h < 165,
            _ => false
        };
    }

    // Small irregular clumps break up the transition from the open yard to the surrounding biome.
    private void PlateauPatches(string shrub, string grass)
    {
        foreach (var spot in map.Spots)
        {
            var rng = Stream("plateau", spot.Index, 0);
            Vector2 center = new((float)spot.Position.X, (float)spot.Position.Z);
            int count = (int)(55 * density + rng.NextDouble());
            for (int i = 0; i < count; i++)
            {
                var anchor = center + Vector2.Right.Rotated((float)rng.Range(0, Math.Tau)) * (float)rng.Range(45, 145);
                for (int j = 0; j < 5; j++)
                {
                    var p = anchor + Vector2.Right.Rotated((float)rng.Range(0, Math.Tau)) * (float)rng.Range(0, 7);
                    string name = j == 0 ? shrub : grass;
                    if (Fit(name, p, 1, (float)rng.Range(0, Math.Tau), out var t)) Place(name, t, 1);
                }
            }
        }
    }

    private void Logs()
    {
        bool dry = map.Style.Biome == Biome.Desert;
        int attempts = dry ? 13 : map.Style.Biome == Biome.Mountains ? 18 : 27;
        for (int x = 0; x < 9; x++)
            for (int z = 0; z < 9; z++)
            {
                var rng = Stream("deadwood", x, z);
                int count = (int)(attempts * density + rng.NextDouble());
                for (int i = 0; i < count; i++)
                {
                    Vector2 center = new(x * 300 - Half + (float)rng.Range(0, 300),
                                         z * 300 - Half + (float)rng.Range(0, 300));
                    string anchor = dry ? "log_dry" : "log_snap";
                    float radius = dry ? 2.2f : 1.9f;
                    if (!Fit(anchor, center, radius, (float)rng.Range(0, Math.Tau), out var trunk)) continue;
                    int target = 2 + rng.NextInt(3);
                    int placed = 0;
                    for (int j = 0; j < 12 && placed < target; j++)
                    {
                        string name = dry ? anchor : rng.NextInt(3) switch
                        {
                            0 => "log_root",
                            1 when map.Style.Biome == Biome.ForestHills => "fallen_pine",
                            _ => anchor
                        };
                        float r = name == "log_root" ? 4.35f : name == "fallen_pine" ? 3.2f : radius;
                        var p = center + Vector2.Right.Rotated((float)rng.Range(0, Math.Tau))
                            * (float)rng.Range(radius + r, 12);
                        if (!Fit(name, p, r, (float)rng.Range(0, Math.Tau), out var log)) continue;
                        if (placed == 0)
                        {
                            Place(anchor, trunk, radius);
                            placed++;
                        }
                        Place(name, log, r);
                        placed++;
                    }
                }
            }
    }

    private void Formations(string palette, int attempts)
    {
        string[] names = ["slab_" + palette, "spire_" + palette, "cluster_" + palette];
        for (int x = 0; x < 9; x++)
            for (int z = 0; z < 9; z++)
            {
                var rng = Stream(palette, x, z);
                int count = (int)(attempts * density + rng.NextDouble());
                for (int i = 0; i < count; i++)
                {
                    Vector2 p = new(x * 300 - Half + (float)rng.Range(0, 300), z * 300 - Half + (float)rng.Range(0, 300));
                    var (h, y, forest) = terrain.Surface(p.X, p.Y);
                    if (forest > .55f || y < .56f) continue;
                    int kind = y > .96f ? 2 : rng.NextInt(3);
                    float scale = (float)rng.Range(.74, 1.18);
                    float radius = (kind == 1 ? 3.6f : 5.2f) * scale;
                    if (!Free(p, radius)) continue;
                    // Align the long side across the slope, bury the skirt.
                    var up = SurfaceNormal(p, 3);
                    float angle = y > .96f ? (float)rng.Range(0, Math.Tau) : Mathf.Atan2(up.X, up.Z);
                    var basis = new Basis(Vector3.Up, angle).Scaled(Vector3.One * scale);
                    Place(names[kind], new(basis, new(p.X, h - .35f, p.Y)), radius);
                }
            }
    }

    private float Ground(Vector2 p) => terrain.Surface(p.X, p.Y).Height;

    private Vector3 SurfaceNormal(Vector2 p, float radius)
    {
        var dx = Vector2.Right * radius;
        var dz = Vector2.Down * radius;
        return new Vector3(Ground(p - dx) - Ground(p + dx), 2 * radius,
            Ground(p - dz) - Ground(p + dz)).Normalized();
    }

    private void Lines(bool natural, int count)
    {
        var rng = Stream(natural ? "gully" : "ditch", 0, 0);
        int left = Mathf.RoundToInt(count * density);
        var row = new List<(string Name, Transform3D Transform)>();
        // Long, flat strips are scarce on mountain ridges.
        int attempts = left * (map.Style.Biome == Biome.Mountains ? 1000 : 80);
        int sector = rng.NextInt(9);
        int[] placed = new int[9];
        // Spend the last quarter of the search on any sector with suitable ground.
        int quota = (left + 8) / 9;
        for (int attempt = 0; attempt < attempts && left > 0; attempt++)
        {
            sector = (sector + 1) % 9;
            bool summit = !natural && attempt < map.Spots.Count;
            if (!summit && placed[sector] >= quota && attempt < attempts * .75) continue;
            Vector2 start = new(sector % 3 * 900 - Half + (float)rng.Range(48, 852),
                                sector / 3 * 900 - Half + (float)rng.Range(48, 852));
            float angle = (float)rng.Range(0, Math.Tau);
            // Give each flat summit a chance at a short trench before sampling the wider sector.
            if (summit)
            {
                var basePos = map.Spots[attempt].Position;
                start = new Vector2((float)basePos.X, (float)basePos.Z)
                    + Vector2.Right.Rotated(angle).Orthogonal() * (float)rng.Range(70, 95);
                var cell = Cell(start, 900);
                sector = cell.X + 3 * cell.Y;
            }
            int n = natural ? 6 + rng.NextInt(7) : 9 + rng.NextInt(7);
            int sign = rng.NextInt(2) * 2 - 1;
            row.Clear();
            for (int i = 0; i < n; i++)
            {
                bool end = !natural && (i == 0 || i == n - 1);
                bool bend = natural || (!end && i % 3 == 2);
                float turn = bend ? sign * Mathf.Pi / (natural ? 12 : 6) : 0;
                if (bend && (!natural || rng.NextInt(3) != 0)) sign *= -1;
                Vector2 p = start + Vector2.Right.Rotated(angle) * 1.5f;
                angle += turn;
                var next = p + Vector2.Right.Rotated(angle) * 1.5f;
                if (!Free(p, 2)) break;
                var side = (next - start).Normalized().Orthogonal();
                float h = Ground(p), a = Ground(start), b = Ground(next);
                float rise = (Ground(p + side) - Ground(p - side)) / 2;
                if (Math.Abs(h - (a + b) / 2) > .063f || Math.Abs(rise) > .22f ||
                    Math.Abs(b - a) > (natural ? .85f : .63f)) break;
                if (Math.Abs(Ground(start + side * .6f) - a - rise * .6f) > .09f ||
                    Math.Abs(Ground(next - side * .6f) - b + rise * .6f) > .09f) break;
                var axis = new Vector3(next.X - start.X, b - a, next.Y - start.Y) / (next - start).Length();
                var across = new Vector3(-side.X, -rise, -side.Y);
                // The same elbow turned around joins the opposite bend.
                float flip = turn < 0 || (end && i == 0) ? -1 : 1;
                var basis = new Basis(axis * flip, across.Cross(axis).Normalized(), across * flip);
                string name = natural ? "gully" : end ? "end" : bend ? "elbow" :
                    rng.NextInt(6) switch { 0 => "breach", 1 => "collapse", _ => "ditch" };
                row.Add((name, new(basis, new(p.X, (a + b) / 2, p.Y))));
                start = next;
            }
            if (row.Count != n) continue;
            foreach (var (name, transform) in row) Place(name, transform, 2);
            if (!natural && map.Style.Time != DayTime.Day && placed[sector] < 2)
            {
                // Use public plateau centres only. Leave room for every possible castle offset.
                var endPoint = row[^1].Transform;
                var at = endPoint.Origin + endPoint.Basis.X * 4;
                Vector2 site = new(at.X, at.Z);
                bool clear = Free(site, 1.2f) && SurfaceNormal(site, 1).Y > .99f;
                foreach (var spot in map.Spots)
                    if (site.DistanceTo(new((float)spot.Position.X, (float)spot.Position.Z)) < Balance.CircleMaxOffset + 50)
                        clear = false;
                if (clear)
                {
                    _camps.Add(new(at.X, Ground(site), at.Z));
                    Reserve(at.X, at.Z, 1.2f);
                }
            }
            placed[sector]++;
            left--;
        }
    }

    private void Patches(string name, int count, float radius)
    {
        for (int x = 0; x < 9; x++)
            for (int z = 0; z < 9; z++)
            {
                var rng = Stream(name, x, z);
                int left = (int)(count * density + rng.NextDouble());
                while (left > 0)
                {
                    int n = name switch
                    {
                        "cactus_hook" or "scrub_dry" or "acacia_dry" => 3,
                        "shale_red" or "grass_meadow" => 3 + rng.NextInt(4),
                        _ => 1
                    };
                    if (left < 3 && n > 1) break;
                    n = Math.Min(left, n);
                    left -= n;
                    Vector2 center = new(x * 300 - Half + (float)rng.Range(0, 300), z * 300 - Half + (float)rng.Range(0, 300));
                    float angle = (float)rng.Range(0, Math.Tau);
                    List<Transform3D> patch = new();
                    for (int j = 0; j < n; j++)
                    {
                        Vector2 p = n == 1 ? center : center + Vector2.Right.Rotated(angle + Mathf.Tau * j / n) * (name == "shale_red" ? 2.8f : 2.1f);
                        if (!Fit(name, p, radius, (float)rng.Range(0, Math.Tau), out var transform)) break;
                        patch.Add(transform);
                    }
                    if (patch.Count == n)
                        foreach (var t in patch)
                            Place(name == "cactus_hook" && rng.NextInt(2) == 0 ? "cactus_fork" : name, t, radius);
                }
            }
    }

    private void Large(string name, int count, int width, int min, int max)
    {
        var rng = Stream(name, 0, 0);
        int left = Mathf.RoundToInt(count * density);
        int start = rng.NextInt(9);
        for (int turn = 0; turn < 180 && left >= min; turn++)
        {
            int sector = (start + turn) % 9;
            int n = min + rng.NextInt(Math.Min(max, left) - min + 1);
            // Leave enough sections for a final complete row.
            if (left <= max) n = left;
            else if (left - n < min) n = left - min;
            float radius = name == "foxhole" ? 1.4f : width == 0 ? 3.5f : width * .5f;
            for (int attempt = 0; attempt < 32; attempt++)
            {
                Vector2 center = new(sector % 3 * 900 - Half + (float)rng.Range(12, 888),
                                     sector / 3 * 900 - Half + (float)rng.Range(12, 888));
                float angle = (float)rng.Range(0, Math.Tau);
                var step = Vector2.Right.Rotated(angle) * width;
                List<Transform3D> row = new();
                for (int i = 0; i < n; i++)
                {
                    var p = center + step * (i - (n - 1) * .5f);
                    if (!Fit(name, p, radius, angle, out var transform)) break;
                    row.Add(transform);
                }
                if (row.Count != n) continue;
                foreach (var t in row) Place(name, t, radius);
                left -= n;
                break;
            }
        }
    }

    private bool Fit(string name, Vector2 p, float radius, float angle, out Transform3D transform)
    {
        transform = default;
        float h = Ground(p);
        if (!Free(p, radius)) return false;
        var up = SurfaceNormal(p, Math.Min(radius, 2));
        if (up.Y < .35f || !Suitable(name, p, h, up.Y)) return false;
        var axis = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
        axis.Y = -axis.Dot(up) / up.Y;
        var basis = new Basis(axis.Normalized(), up, axis.Cross(up).Normalized());
        var origin = new Vector3(p.X, h, p.Y);
        if (radius >= 1.5f)
        {
            // Check both ends of logs and fence rails, and all four chassis supports.
            float halfWidth = name is "truck_husk" or "cart_wreck" or "trailer_wreck" ? 1 : 0;
            float halfLength = halfWidth == 0 ? radius - .12f : name == "truck_husk" ? 2.6f : 1.65f;
            for (int i = -1; i <= 1; i += 2)
                for (int j = -1; j <= 1; j += 2)
                {
                    var foot = origin + basis.X * (i * halfLength) + basis.Z * (j * halfWidth);
                    if (Math.Abs(Ground(new(foot.X, foot.Z)) - foot.Y) > .21) return false;
                }
        }
        transform = new(basis, origin);
        return true;
    }

    private void Place(string name, Transform3D t, float radius)
    {
        Vector2 p = new(t.Origin.X, t.Origin.Z);
        Reserve(p.X, p.Y, radius);
        var key = (name, Cell(p, Range(name) == SmallRange ? 100 : 300));
        if (!_groups.TryGetValue(key, out var list)) _groups[key] = list = new();
        list.Add(t);
    }
}
