namespace Artillery.Core;

/// <summary>
/// Ways through the castle for bots: points a metre apart on every storey and the steps between them. A step through a
/// breakable wall is there too, marked with the blocks in its way, so that a breach becomes a road and a repair closes it.
/// Every point knows what it stands on: where the floor is gone there is no way on, only down.
/// </summary>
public sealed class SiegePaths
{
    private const double Grid = 1, Storey = 0.6;
    /// <summary>What a wall costs in metres when looking for the best place to break through.</summary>
    private const int WallCost = 40, DropCost = 3;
    private readonly record struct Step(int To, int[] Blocks);

    private readonly List<Vec3> _points = new();
    private readonly List<List<Step>> _steps = new();
    /// <summary>What each point stands on (one of them is enough); empty = the ground.</summary>
    private readonly List<int[]> _footing = new();
    /// <summary>The points straight above each one, the lowest first.</summary>
    private readonly int[][] _above;
    private readonly SiegeMap _map;
    private readonly Dictionary<(int, int, int), int> _index = new();

    private static readonly Lazy<SiegePaths>[] Shared = Enum.GetValues<SiegeMapId>().Select(id => new Lazy<SiegePaths>(() => new SiegePaths(SiegeMap.Create(id)))).ToArray();
    /// <summary>A map is always the same, so its paths are made once.</summary>
    public static SiegePaths Of(SiegeMapId id) => Shared[(int)id].Value;

    /// <summary>
    /// Works the paths out ahead of the battle, in the background: it takes a second or more, and a host that stands still
    /// that long at the start loses everyone who is connected.
    /// </summary>
    public static void Prepare(SiegeMapId id)
    {
        if (Enum.IsDefined(id) && !Shared[(int)id].IsValueCreated) Task.Run(() => Of(id));
    }

    public int Count => _points.Count;
    public Vec3 this[int point] => _points[point];

    private static (int, int, int) KeyOf(Vec3 p) => ((int)Math.Round(p.X / Grid), (int)Math.Round(p.Y / Storey), (int)Math.Round(p.Z / Grid));

    private SiegePaths(SiegeMap p)
    {
        _map = p;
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
        Level(p);
        _above = new int[Count][];
        foreach (var column in Enumerable.Range(0, Count).GroupBy(i => (KeyOf(_points[i]).Item1, KeyOf(_points[i]).Item3)))
        {
            var up = column.OrderBy(i => _points[i].Y).ToArray();
            for (int i = 0; i < up.Length; i++) _above[up[i]] = up[(i + 1)..];
        }
    }

    /// <summary>
    /// Ways over the bare ground under the whole castle, each open once what stands on it is gone: along the line of an outer wall
    /// that came down, or right across the ruins to a throne that lies at the bottom.
    /// </summary>
    private void Level(SiegeMap p)
    {
        p.Bare = false;
        for (int i = 0; i < p.Blocks.Count; i++) if (p.Blocks[i].Strength > 0) p.Set(new WallState(i, 0, false));
        for (int at = 0; at < _points.Count; at++)
        {
            var from = _points[at];
            if (_footing[at].Length > 0) continue;
            foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                double x = from.X + dx * Grid, z = from.Z + dz * Grid, y = from.Y;
                if (Math.Abs(x) > SiegeMap.EdgeX - 1 || z < SiegeMap.EdgeNorth + 1 || z > SiegeMap.EdgeSouth - 1) continue;
                // Mostly the way is known already
                var (kx, _, kz) = KeyOf(new Vec3(x, 0, z));
                if (_steps[at].Any(s => KeyOf(_points[s.To]) is var k && k.Item1 == kx && k.Item3 == kz)) continue;
                bool ok = true;
                double low = y, high = y;
                for (int i = 1; i <= 5 && ok; i++)
                {
                    double px = from.X + (x - from.X) * i / 5, pz = from.Z + (z - from.Z) * i / 5, qx = px, qz = pz;
                    double floor = p.FloorAt(px, pz, y + Balance.StepUp);
                    ok = p.PushOut(ref qx, ref qz, Balance.BodyRadius, y + Balance.StepUp, y + Balance.BodyHeight) && Math.Abs(px - qx) + Math.Abs(pz - qz) < 1e-9
                        && floor >= y - Balance.StepUp && p.CeilingAt(px, pz, 0.3, floor + 1) >= floor + Balance.BodyHeight;
                    y = floor;
                    (low, high) = (Math.Min(low, y), Math.Max(high, y));
                }
                if (!ok) continue;
                double r = Balance.BodyRadius;
                _steps[at].Add(new Step(Point(new Vec3(x, y, z)), p.Filling(new(Math.Min(from.X, x) - r, low + Balance.StepUp, Math.Min(from.Z, z) - r),
                    new(Math.Max(from.X, x) + r, high + Balance.BodyHeight, Math.Max(from.Z, z) + r))));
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
        _footing.Add(_map.FootingAt(p.X, p.Z, p.Y));
        return _points.Count - 1;
    }

    /// <summary>Is there still a floor at this point?</summary>
    public bool Stands(ArenaWorld world, int point)
    {
        var on = _footing[point];
        if (on.Length == 0) return true;
        foreach (int b in on) if (world.Stands(b)) return true;
        return false;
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
        var floor = new bool[Count];
        for (int i = 0; i < Count; i++) floor[i] = Stands(world, i);
        if (!floor[goal]) return new Field(goal, next, far);
        todo.Enqueue(goal, 0);
        while (todo.TryDequeue(out int at, out int d))
        {
            if (d > far[at]) continue;
            foreach (var s in _steps[at])
            {
                if (!floor[s.To]) continue;
                int cost = d + 1;
                foreach (int b in s.Blocks)
                    if (world.Stands(b))
                    {
                        if (!through || world.Blocks[b] is { Repairable: false } or { Frame: true }) { cost = -1; break; }
                        cost += WallCost;
                    }
                if (cost < 0 || cost >= far[s.To]) continue;
                far[s.To] = cost;
                next[s.To] = at;
                todo.Enqueue(s.To, cost);
            }
            // Off the edge of a hole above, down to here
            foreach (int hole in _above[at])
            {
                if (floor[hole]) break;
                foreach (var s in _steps[hole])
                {
                    if (!floor[s.To] || d + DropCost >= far[s.To] || s.Blocks.Any(world.Stands)) continue;
                    far[s.To] = d + DropCost;
                    next[s.To] = at;
                    todo.Enqueue(s.To, d + DropCost);
                }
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
