namespace Artillery.Core;

public enum CastlePart { North, South, West, East, TowerNW, TowerNE, TowerSW, TowerSE, Gate, Keep, Hall }

/// <summary>
/// Where one castle is broken: every hit takes down the part nearest to the splash, right at that place;
/// repairs close the oldest breach first. Only looks: damage itself is <see cref="CastleDamage"/>.
/// The sum of all breaches always matches the integrity (keep and walls) that is missing.
/// </summary>
public sealed class CastleRuins
{
    /// <summary>One broken place, metres from the castle's centre.</summary>
    /// <param name="Damage">Integrity lost here.</param>
    public readonly record struct Breach(CastlePart Part, double X, double Z, double Damage)
    {
        public double Radius => 1.2 + 0.28 * Math.Sqrt(Damage);
        /// <summary>How far the top comes down in the middle, m.</summary>
        public double Depth => HeightOf(Part) * 1.1 * (1 - Math.Exp(-Damage / (IsWall(Part) ? 55 : 90)));
        public double Along => Part is CastlePart.North or CastlePart.South ? X : Z;
    }

    public const double WallHeight = 8;
    /// <summary>Nothing is razed lower than this: the foot of the masonry and the heaps stay.</summary>
    private const double Stump = 0.6;
    private const double Line = Balance.WallHalf, Thick = 1.2, Reach = Line - 5.5, Gate = 6.4, TowerRadius = 4.2;

    /// <summary>Footprints: centre and half sizes; towers are round.</summary>
    private static readonly (CastlePart part, double x, double z, double hx, double hz)[] Parts =
    {
        (CastlePart.North, 0, -Line, Reach, Thick),
        (CastlePart.South, -(Reach + Gate) / 2, Line, (Reach - Gate) / 2, Thick),
        (CastlePart.South, (Reach + Gate) / 2, Line, (Reach - Gate) / 2, Thick),
        (CastlePart.West, -Line, 0, Thick, Reach),
        (CastlePart.East, Line, 0, Thick, Reach),
        (CastlePart.TowerNW, -Line, -Line, TowerRadius, TowerRadius),
        (CastlePart.TowerNE, Line, -Line, TowerRadius, TowerRadius),
        (CastlePart.TowerSW, -Line, Line, TowerRadius, TowerRadius),
        (CastlePart.TowerSE, Line, Line, TowerRadius, TowerRadius),
        (CastlePart.Gate, 0, Line + 1.6, Gate, 4.8),
        (CastlePart.Keep, -10.5, -10.5, 5, 5),
        (CastlePart.Hall, 11, -11.5, 4, 3.25),
    };

    /// <summary>Where the castle is broken when nobody saw the hits: fires in the keep, matches joined late, attackers' worn castles.</summary>
    private static readonly (double x, double z)[] Unseen = { (-7, -7), (0.8, -24), (26, 26), (-24, -2.8), (24, -3.5), (-25, 23), (9, -10), (9.5, 24) };
    private const double UnseenDamage = 80;

    private readonly List<Breach> _all = new();
    public IReadOnlyList<Breach> All => _all;
    /// <summary>Changes with every change of the breaches.</summary>
    public int Version { get; private set; }
    public double Total => _all.Sum(b => b.Damage);

    public static bool IsWall(CastlePart p) => p <= CastlePart.East;
    private static bool IsTower(CastlePart p) => p is >= CastlePart.TowerNW and <= CastlePart.TowerSE;

    private static double HeightOf(CastlePart p) => p switch
    {
        <= CastlePart.East => WallHeight, CastlePart.Gate => 14.5, CastlePart.Hall => 10, _ => 20,
    };

    /// <summary>The breach a shell makes that landed at this offset from the castle's centre.</summary>
    public static Breach Place(double dx, double dz, double damage)
    {
        var best = default(Breach);
        double bestDistance = double.MaxValue;
        foreach (var (part, cx, cz, hx, hz) in Parts)
        {
            double x = dx - cx, z = dz - cz;
            if (IsTower(part))
            {
                double far = Math.Max(1, Math.Sqrt(x * x + z * z) / hx);
                (x, z) = (x / far, z / far);
            }
            else (x, z) = (Math.Clamp(x, -hx, hx), Math.Clamp(z, -hz, hz));
            double distance = Vec3.HorizontalDistance(new Vec3(dx, 0, dz), new Vec3(cx + x, 0, cz + z));
            if (distance >= bestDistance) continue;
            bestDistance = distance;
            // A curtain wall breaks through its whole thickness
            if (part is CastlePart.North or CastlePart.South) z = 0;
            if (part is CastlePart.West or CastlePart.East) x = 0;
            best = new Breach(part, cx + x, cz + z, damage);
        }
        return best;
    }

    /// <summary>The breaches as they are now, safe to read from another thread.</summary>
    public CastleRuins Copy()
    {
        var copy = new CastleRuins();
        copy._all.AddRange(_all);
        return copy;
    }

    public void Add(Breach hit)
    {
        Version++;
        int near = _all.FindIndex(b => b.Part == hit.Part && Math.Abs(b.X - hit.X) < 1.5 && Math.Abs(b.Z - hit.Z) < 1.5);
        if (near < 0)
        {
            _all.Add(hit);
            return;
        }
        var old = _all[near];
        double sum = old.Damage + hit.Damage, share = hit.Damage / sum;
        _all[near] = new Breach(hit.Part, old.X + (hit.X - old.X) * share, old.Z + (hit.Z - old.Z) * share, sum);
    }

    /// <summary>Follows the integrity that is missing now: repairs, a new base, damage whose place is unknown.</summary>
    public void Sync(double missing)
    {
        double repaired = Total - missing;
        if (repaired > 1e-6) Version++;
        while (repaired > 1e-6 && _all.Count > 0)
        {
            var b = _all[0];
            double left = b.Damage - repaired;
            repaired -= b.Damage;
            if (left > 1e-6) _all[0] = b with { Damage = left };
            else _all.RemoveAt(0);
        }
        for (int i = 0; missing - Total > 1; i++)
        {
            var (x, z) = Unseen[i % Unseen.Length];
            Add(Place(x, z, Math.Min(UnseenDamage, missing - Total)));
        }
    }

    /// <summary>What still stands at this point is lower than this; infinity where nothing was hit. Curtain walls: <see cref="WallTop"/>.</summary>
    public double TopAt(double x, double z)
    {
        double top = double.PositiveInfinity;
        foreach (var b in _all)
        {
            if (IsWall(b.Part)) continue;
            double dx = x - b.X, dz = z - b.Z, u = (dx * dx + dz * dz) / (b.Radius * b.Radius);
            if (u < 1) top = Math.Min(top, Math.Max(Stump, HeightOf(b.Part) - b.Depth * (1 - u)));
        }
        return top;
    }

    /// <summary>Height of a curtain wall at so many metres from its middle, before the stones' own unevenness.</summary>
    public double WallTop(CastlePart wall, double at)
    {
        double top = WallHeight;
        foreach (var b in _all)
        {
            if (b.Part != wall) continue;
            double u = (at - b.Along) / b.Radius;
            if (u * u < 1) top -= b.Depth * (1 - u * u);
        }
        // A tower or the gatehouse takes the wall next to it down with it
        double beside = wall switch
        {
            CastlePart.North => TopAt(at, -Line), CastlePart.South => TopAt(at, Line),
            CastlePart.West => TopAt(-Line, at), _ => TopAt(Line, at),
        };
        return Math.Max(Stump, Math.Min(top, beside));
    }
}
