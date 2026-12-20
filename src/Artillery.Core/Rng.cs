namespace Artillery.Core;

/// <summary>
/// Deterministic, platform-independent RNG (SplitMix64). System.Random is not used because
/// its algorithm is not guaranteed to stay the same across .NET versions.
/// </summary>
public sealed class Rng
{
    private ulong _state;

    public Rng(ulong seed) => _state = seed;

    private readonly Func<ulong>? _source;
    /// <summary>Numbers nobody can predict (the server's secrets), from outside.</summary>
    public Rng(Func<ulong> source) => _source = source;

    public ulong NextULong()
    {
        if (_source != null) return _source();
        ulong z = _state += 0x9E3779B97F4A7C15UL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    /// <summary>Uniform in [0, 1).</summary>
    public double NextDouble() => (NextULong() >> 11) * (1.0 / (1UL << 53));

    public double Range(double min, double max) => min + (max - min) * NextDouble();

    /// <summary>Uniform integer in [0, maxExclusive).</summary>
    public int NextInt(int maxExclusive) => (int)(NextULong() % (ulong)maxExclusive);

    /// <summary>Standard normal sample (Box–Muller).</summary>
    public double NextGaussian()
    {
        double u1 = 1.0 - NextDouble();
        double u2 = NextDouble();
        return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2);
    }

    /// <summary>Uniform point inside a disk of the given radius.</summary>
    public Vec2 InDisk(double radius)
    {
        double r = radius * Math.Sqrt(NextDouble());
        double a = NextDouble() * 2 * Math.PI;
        return new Vec2(Math.Cos(a) * r, Math.Sin(a) * r);
    }

    public static ulong Hash(ulong a, ulong b)
    {
        var r = new Rng(a * 0xD6E8FEB86659FD93UL ^ (b + 0x9E3779B97F4A7C15UL));
        r.NextULong();
        return r.NextULong();
    }
}
