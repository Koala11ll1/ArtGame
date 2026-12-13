namespace Artillery.Core;

/// <summary>Seeded 2D Perlin gradient noise. Output roughly in [-1, 1].</summary>
public sealed class PerlinNoise
{
    private readonly int[] _perm = new int[512];

    public PerlinNoise(ulong seed)
    {
        var rng = new Rng(seed);
        var p = new int[256];
        for (int i = 0; i < 256; i++) p[i] = i;
        for (int i = 255; i > 0; i--)
        {
            int j = rng.NextInt(i + 1);
            (p[i], p[j]) = (p[j], p[i]);
        }
        for (int i = 0; i < 512; i++) _perm[i] = p[i & 255];
    }

    private static double Fade(double t) => t * t * t * (t * (t * 6 - 15) + 10);

    private static double Grad(int hash, double x, double y)
    {
        // 8 gradient directions
        switch (hash & 7)
        {
            case 0: return x + y;
            case 1: return -x + y;
            case 2: return x - y;
            case 3: return -x - y;
            case 4: return x;
            case 5: return -x;
            case 6: return y;
            default: return -y;
        }
    }

    public double Sample(double x, double y)
    {
        double fx = Math.Floor(x), fy = Math.Floor(y);
        int xi = (int)fx & 255, yi = (int)fy & 255;
        x -= fx; y -= fy;
        double u = Fade(x), v = Fade(y);
        int aa = _perm[_perm[xi] + yi], ab = _perm[_perm[xi] + yi + 1];
        int ba = _perm[_perm[xi + 1] + yi], bb = _perm[_perm[xi + 1] + yi + 1];
        double x1 = Lerp(Grad(aa, x, y), Grad(ba, x - 1, y), u);
        double x2 = Lerp(Grad(ab, x, y - 1), Grad(bb, x - 1, y - 1), u);
        return Lerp(x1, x2, v) * 0.7071;
    }

    /// <summary>Fractal Brownian motion.</summary>
    public double Fbm(double x, double y, int octaves, double lacunarity = 2.0, double gain = 0.5)
    {
        double sum = 0, amp = 1, norm = 0;
        for (int i = 0; i < octaves; i++)
        {
            sum += Sample(x, y) * amp;
            norm += amp;
            amp *= gain;
            x = x * lacunarity + 17.3;
            y = y * lacunarity - 9.1;
        }
        return sum / norm;
    }

    /// <summary>Ridged multifractal in [0, 1]: sharp crests, used for hill ridges.</summary>
    public double Ridged(double x, double y, int octaves)
    {
        double sum = 0, amp = 1, norm = 0;
        for (int i = 0; i < octaves; i++)
        {
            double n = 1 - Math.Abs(Sample(x, y));
            sum += n * n * amp;
            norm += amp;
            amp *= 0.5;
            x = x * 2.03 + 5.7;
            y = y * 2.03 - 3.3;
        }
        return sum / norm;
    }

    private static double Lerp(double a, double b, double t) => a + (b - a) * t;
}
