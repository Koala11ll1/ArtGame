namespace Artillery.Core;

/// <summary>
/// Ways through the castle for bots: points a metre apart on every storey and the steps between them. A step through a
/// breakable wall is there too, marked with the blocks in its way, so that a breach becomes a road and a repair closes it.
/// </summary>
public sealed class SiegePaths
{
    private const double Grid = 1, Level = 0.6;
    /// <summary>What a wall costs in metres when looking for the best place to break through.</summary>
    private const int WallCost = 40;
    private readonly record struct Step(int To, int[] Blocks);

    private readonly List<Vec3> _points = new();
    private readonly List<List<Step>> _steps = new();
    private readonly Dictionary<(int, int, int), int> _index = new();

    private static readonly Lazy<SiegePaths>[] Shared = Enum.GetValues<SiegeMapId>().Select(id => new Lazy<SiegePaths>(() => new SiegePaths(SiegeMap.Create(id)))).ToArray();
    /// <summary>A map is always the same, so its paths are made once.</summary>
    public static SiegePaths Of(SiegeMapId id) => Shared[(int)id].Value;

    public int Count => _points.Count;
    public Vec3 this[int point] => _points[point];

    private static (int, int, int) KeyOf(Vec3 p) => ((int)Math.Round(p.X / Grid), (int)Math.Round(p.Y / Level), (int)Math.Round(p.Z / Grid));

    private SiegePaths(SiegeMap p)
    {
        p.Bare = true;
        Point(new Vec3(Math.Round(p.Throne.X), p.Throne.Y, Math.Round(p.Throne.Z + 0.5)));
        for (int at = 0; at < _points.Count; at++)
        {
            var from = _points[at];
            foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                double y = from.Y;
                bool ok = true;
                HashSet<int>? blocks = null;
                for (int i = 1; i <= 5 && ok; i++)
                {
                    double x = from.X + dx * Grid * i / 5, z = from.Z + dz * Grid * i / 5, px = x, pz = z;
                    ok = p.PushOut(ref px, ref pz, Balance.BodyRadius, y + Balance.StepUp, y + Balance.BodyHeight) && Math.Abs(px - x) + Math.Abs(pz - z) < 1e-9;
                    if (!ok) break;
                    double floor = p.FloorAt(x, z, y + Balance.StepUp);
                    ok = floor >= y - Balance.StepUp && p.CeilingAt(x, z, 0.3, floor + 1) >= floor + Balance.BodyHeight;
                    y = floor;
                    foreach (int b in p.InTheWay(x, z, Balance.BodyRadius, y + Balance.StepUp, y + Balance.BodyHeight)) (blocks ??= new()).Add(b);
                }
                if (ok) _steps[at].Add(new Step(Point(new Vec3(from.X + dx * Grid, y, from.Z + dz * Grid)), blocks?.Order().ToArray() ?? Array.Empty<int>()));
            }
        }
    }

    private int Point(Vec3 p)
    {
        var key = KeyOf(p);
        if (_index.TryGetValue(key, out int i)) return i;
        _index[key] = _points.Count;
        _points.Add(p);
        _steps.Add(new List<Step>(4));
        return _points.Count - 1;
    }

    /// <summary>The point nearest to a person, −1 when there is none close by (they are in the air).</summary>
    /// <param name="way">Only points from which this way goes on.</param>
    public int Near(Vec3 feet, Field? way = null)
    {
        int best = -1;
        double least = 9;
        var (kx, ky, kz) = KeyOf(feet);
        for (int x = -1; x <= 1; x++)
            for (int z = -1; z <= 1; z++)
                for (int y = -2; y <= 2; y++)
                    if (_index.TryGetValue((kx + x, ky + y, kz + z), out int i) && (way == null || way.Next[i] >= 0) && (_points[i] - feet) is var gap
                        && gap.X * gap.X + gap.Z * gap.Z + 4 * gap.Y * gap.Y is var d && d < least) (best, least) = (i, d);
        return best;
    }

    /// <summary>For every point the next one on the way to the goal (−1 = no way), and how far it is.</summary>
    public sealed record Field(int Goal, int[] Next, int[] Far);

    /// <param name="through">Count walls as slow ground instead of as the end of the way.</param>
    public Field To(ArenaWorld world, int goal, bool through)
    {
        var next = new int[Count];
        var far = new int[Count];
        Array.Fill(next, -1);
        Array.Fill(far, int.MaxValue);
        far[goal] = 0;
        next[goal] = goal;
        var todo = new PriorityQueue<int, int>();
        todo.Enqueue(goal, 0);
        while (todo.TryDequeue(out int at, out int d))
        {
            if (d > far[at]) continue;
            foreach (var s in _steps[at])
            {
                int cost = d + 1;
                foreach (int b in s.Blocks)
                    if (world.Stands(b))
                    {
                        if (!through || !world.Blocks[b].Repairable) { cost = -1; break; }
                        cost += WallCost;
                    }
                if (cost < 0 || cost >= far[s.To]) continue;
                far[s.To] = cost;
                next[s.To] = at;
                todo.Enqueue(s.To, cost);
            }
        }
        return new Field(goal, next, far);
    }

    /// <summary>A block that stands between two neighbouring points, or −1.</summary>
    public int Between(ArenaWorld world, int a, int b)
    {
        foreach (var s in _steps[a])
            if (s.To == b)
                foreach (int i in s.Blocks)
                    if (world.Stands(i)) return i;
        return -1;
    }
}
