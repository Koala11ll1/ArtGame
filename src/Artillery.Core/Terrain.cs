namespace Artillery.Core;

public interface ITerrain
{
    double HeightAt(double x, double z);
}

/// <summary>Flat ground; used by tests and tools.</summary>
public sealed class FlatTerrain : ITerrain
{
    public double Height { get; }
    public FlatTerrain(double height = 0) => Height = height;
    public double HeightAt(double x, double z) => Height;
}

/// <summary>
/// The single source of truth for ground height: seed → noise hills + plateaus at the spawn spots.
/// Map coordinates: X east, Z south, origin in the map center, Y up. Both server and clients
/// collide shells against this function, never against a Godot mesh.
/// </summary>
public sealed class Terrain : ITerrain
{
    private readonly PerlinNoise _noise;
    private readonly PerlinNoise _detail;
    private readonly Vec2[] _spots;
    private readonly double[] _spotHeights;
    private readonly double[] _peaks;

    public Biome Biome { get; }

    public Terrain(ulong seed, IReadOnlyList<Vec2> spots, Biome biome = Biome.ForestHills)
    {
        Biome = biome;
        _noise = new PerlinNoise(Rng.Hash(seed, 1));
        _detail = new PerlinNoise(Rng.Hash(seed, 2));
        _spots = spots.ToArray();
        // Mountains: each base stands on its own summit of a different height.
        var rng = new Rng(Rng.Hash(seed, 0x9EA4));
        _peaks = _spots.Select(_ => biome == Biome.Mountains ? rng.Range(Balance.PeakMinHeight, Balance.PeakMaxHeight) : 0).ToArray();
        _spotHeights = _spots.Select(s => RawHeight(s.X, s.Z)).ToArray();
    }

    public IReadOnlyList<double> SpotHeights => _spotHeights;

    /// <summary>Natural relief without the flattened plateaus.</summary>
    public double RawHeight(double x, double z) => Biome switch
    {
        Biome.Desert => DesertHeight(x, z),
        Biome.Mountains => MountainHeight(x, z),
        _ => HillsHeight(x, z),
    };

    private double HillsHeight(double x, double z)
    {
        // Broad rolling hills
        double h = _noise.Fbm(x / 900.0, z / 900.0, 4) * 70.0;
        // Ridges give the landscape some structure
        double ridge = _noise.Ridged(x / 520.0 + 31.7, z / 520.0 - 12.4, 3);
        h += ridge * ridge * 75.0;
        // Small undulations
        h += _detail.Fbm(x / 120.0, z / 120.0, 3) * 6.0;
        return h + Rim(x, z, 220.0, 90.0) + 20.0;
    }

    private double DesertHeight(double x, double z)
    {
        // Wide, gentle swells
        double h = _noise.Fbm(x / 1100.0, z / 1100.0, 3) * 35.0;
        // Dunes: long crests across the prevailing wind, wandering a little
        double u = x * 0.8 + z * 0.6, v = -x * 0.6 + z * 0.8;
        double warp = _detail.Fbm(x / 400.0, z / 400.0, 2) * 80.0;
        double dune = _detail.Ridged((u + warp) / 170.0, v / 650.0, 2);
        h += dune * dune * 16.0 * (0.5 + 0.5 * _noise.Fbm(x / 700.0 + 9.1, z / 700.0, 2));
        // Mesas: flat-topped rock tables with steep sides, in two steps
        double m = _noise.Fbm(x / 650.0 - 40.3, z / 650.0 + 21.9, 4);
        h += SmoothStep(0.18, 0.24, m) * 32.0 + SmoothStep(0.36, 0.41, m) * 26.0;
        h += _detail.Fbm(x / 90.0, z / 90.0, 2) * 2.0;
        return h + Rim(x, z, 150.0, 70.0) + 15.0;
    }

    private double MountainHeight(double x, double z)
    {
        // Rugged range everywhere: sharp ridges over deep valleys
        double ridge = _noise.Ridged(x / 620.0 + 3.3, z / 620.0 - 8.1, 4);
        double h = ridge * ridge * 110.0 + _noise.Fbm(x / 1000.0, z / 1000.0, 3) * 50.0;
        h += _detail.Fbm(x / 140.0, z / 140.0, 3) * 12.0;
        // A summit under every base, with a rough flank
        for (int i = 0; i < _spots.Length; i++)
        {
            double dx = x - _spots[i].X, dz = z - _spots[i].Z;
            double d = Math.Sqrt(dx * dx + dz * dz);
            if (d > Balance.PeakRadius * 2.2) continue;
            double t = d / Balance.PeakRadius;
            // Gullies and spurs run down the slope: ridged noise, stronger away from the top.
            double gully = _detail.Ridged(x / 95.0 + i * 13.0, z / 95.0 - i * 7.0, 3) - 0.5;
            double flank = 1.0 + 0.2 * _detail.Fbm(x / 70.0 + i * 13.0, z / 70.0, 2) + 0.55 * gully * Math.Min(1.0, t);
            h += _peaks[i] * Math.Exp(-Math.Pow(t, 1.6)) * flank;
        }
        return h + Rim(x, z, 300.0, 120.0) + 30.0;
    }

    /// <summary>Rising rim so the battlefield reads as a valley surrounded by mountains.</summary>
    private double Rim(double x, double z, double height, double variation)
    {
        double edge = Math.Max(Math.Abs(x), Math.Abs(z));
        double rim = SmoothStep(Balance.MapHalf - 180, Balance.MapHalf + 250, edge);
        return rim * rim * (height + _noise.Fbm(x / 260.0, z / 260.0, 3) * variation);
    }

    public double HeightAt(double x, double z)
    {
        double h = RawHeight(x, z);
        for (int i = 0; i < _spots.Length; i++)
        {
            double dx = x - _spots[i].X, dz = z - _spots[i].Z;
            double d2 = dx * dx + dz * dz;
            if (d2 >= Balance.SpotBlendRadius * Balance.SpotBlendRadius) continue;
            double t = SmoothStep(Balance.SpotBlendRadius, Balance.SpotFlatRadius, Math.Sqrt(d2));
            h += (_spotHeights[i] - h) * t;
        }
        return h;
    }

    /// <summary>Surface normal from central differences.</summary>
    public Vec3 NormalAt(double x, double z, double eps = 1.0)
    {
        double hx = HeightAt(x + eps, z) - HeightAt(x - eps, z);
        double hz = HeightAt(x, z + eps) - HeightAt(x, z - eps);
        var n = new Vec3(-hx, 2 * eps, -hz);
        return n * (1.0 / n.Length);
    }

    public static double SmoothStep(double edge0, double edge1, double x)
    {
        double t = Math.Clamp((x - edge0) / (edge1 - edge0), 0, 1);
        return t * t * (3 - 2 * t);
    }
}
