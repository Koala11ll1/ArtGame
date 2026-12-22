namespace Artillery.Core;

/// <summary>
/// Paths for infantry: A* over a 10 m grid of ground heights. Steep ground costs more, so squads go around cliffs,
/// and strange castles are given a wide berth. Built on first use (only the server needs it).
/// </summary>
public sealed class PathGrid
{
    public const double Cell = 10;
    private const int N = (int)(Balance.MapSize / Cell);
    /// <summary>Cost of a step = length × (1 + this × slope²).</summary>
    private const double SlopeCost = 4;
    private const double CastleCost = 4;

    private readonly GameMap _map;
    private readonly double[] _height = new double[N * N];
    /// <summary>Index of the circle a cell lies in, −1 in the open.</summary>
    private readonly int[] _circle = new int[N * N];
    private readonly Dictionary<(int from, int to), Vec2[]> _between = new();

    public PathGrid(GameMap map)
    {
        _map = map;
        Parallel.For(0, N, z =>
        {
            for (int x = 0; x < N; x++)
            {
                var c = Centre(z * N + x);
                _height[z * N + x] = map.Terrain.HeightAt(c.X, c.Z);
                _circle[z * N + x] = -1;
                foreach (var s in map.Spots)
                    if ((s.CircleCenter - c).Length < Balance.CircleRadius) _circle[z * N + x] = s.Index;
            }
        });
    }

    /// <summary>From circle to circle, middle to middle.</summary>
    public IReadOnlyList<Vec2> Between(int from, int to)
    {
        if (!_between.TryGetValue((from, to), out var path))
            _between[(from, to)] = path = Find(_map.Spots[from].CircleCenter, to);
        return path;
    }

    /// <summary>From anywhere to the middle of a circle.</summary>
    public Vec2[] Find(Vec2 from, int toSpot)
    {
        var target = _map.Spots[toSpot].CircleCenter;
        int start = Index(from), goal = Index(target), home = _circle[start];
        var cost = new double[N * N];
        var came = new int[N * N];
        Array.Fill(cost, double.PositiveInfinity);
        var open = new PriorityQueue<int, double>();
        cost[start] = 0;
        came[start] = -1;
        open.Enqueue(start, 0);
        var done = new bool[N * N];
        while (open.TryDequeue(out int at, out _))
        {
            if (at == goal) break;
            if (done[at]) continue;
            done[at] = true;
            int ax = at % N, az = at / N;
            for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int x = ax + dx, z = az + dz;
                    if ((dx == 0 && dz == 0) || x < 0 || z < 0 || x >= N || z >= N) continue;
                    int next = z * N + x;
                    double length = dx != 0 && dz != 0 ? Cell * Math.Sqrt(2) : Cell;
                    double slope = (_height[next] - _height[at]) / length;
                    double step = length * (1 + SlopeCost * slope * slope);
                    int c = _circle[next];
                    if (c >= 0 && c != toSpot && c != home) step *= CastleCost;
                    if (cost[at] + step >= cost[next]) continue;
                    cost[next] = cost[at] + step;
                    came[next] = at;
                    open.Enqueue(next, cost[next] + (Centre(next) - Centre(goal)).Length);
                }
        }
        var cells = new List<Vec2>();
        for (int i = goal; i >= 0; i = came[i]) cells.Add(Centre(i));
        cells.Reverse();
        cells[0] = from;
        cells[^1] = target;
        return Smooth(cells);
    }

    public static double Length(IReadOnlyList<Vec2> path)
    {
        double sum = 0;
        for (int i = 1; i < path.Count; i++) sum += (path[i] - path[i - 1]).Length;
        return sum;
    }

    /// <summary>Grid paths zigzag; a moving average turns them into a line men could walk.</summary>
    private static Vec2[] Smooth(List<Vec2> p)
    {
        const int reach = 3;
        var r = new Vec2[p.Count];
        for (int i = 0; i < p.Count; i++)
        {
            int k = Math.Min(reach, Math.Min(i, p.Count - 1 - i));
            var sum = new Vec2(0, 0);
            for (int j = i - k; j <= i + k; j++) sum += p[j];
            r[i] = sum * (1.0 / (2 * k + 1));
        }
        return r;
    }

    private static int Index(Vec2 p) => Clamp(p.Z) * N + Clamp(p.X);
    private static int Clamp(double v) => Math.Clamp((int)((v + Balance.MapHalf) / Cell), 0, N - 1);
    private static Vec2 Centre(int i) => new((i % N + 0.5) * Cell - Balance.MapHalf, (i / N + 0.5) * Cell - Balance.MapHalf);
}
