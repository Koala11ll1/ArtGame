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

    public Terrain(ulong seed, IReadOnlyList<Vec2> spots)
    {
        _noise = new PerlinNoise(Rng.Hash(seed, 1));
        _detail = new PerlinNoise(Rng.Hash(seed, 2));
        _spots = spots.ToArray();
        _spotHeights = _spots.Select(s => RawHeight(s.X, s.Z)).ToArray();
    }

    public IReadOnlyList<double> SpotHeights => _spotHeights;

    /// <summary>Natural relief without the flattened plateaus.</summary>
    public double RawHeight(double x, double z)
    {
        // Broad rolling hills
        double h = _noise.Fbm(x / 900.0, z / 900.0, 4) * 70.0;
        // Ridges give the landscape some structure
        double ridge = _noise.Ridged(x / 520.0 + 31.7, z / 520.0 - 12.4, 3);
        h += ridge * ridge * 75.0;
        // Small undulations
        h += _detail.Fbm(x / 120.0, z / 120.0, 3) * 6.0;
        // Rising rim so the battlefield reads as a valley surrounded by mountains
        double edge = Math.Max(Math.Abs(x), Math.Abs(z));
        double rim = SmoothStep(Balance.MapHalf - 180, Balance.MapHalf + 250, edge);
        h += rim * rim * (220.0 + _noise.Fbm(x / 260.0, z / 260.0, 3) * 90.0);
        return h + 20.0;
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
