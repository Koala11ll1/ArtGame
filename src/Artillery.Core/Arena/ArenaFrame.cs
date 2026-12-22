namespace Artillery.Core;

/// <summary>Which shape a breakable part belongs to.</summary>
public enum ShapeKind : byte { Flight, Round, Spiral }

/// <summary>What a block of <see cref="Stuff.Stair"/>, <see cref="Stuff.Tower"/> or <see cref="Stuff.Tread"/> is a part of.</summary>
/// <param name="Shape">Index of the flight, round wall or spiral.</param>
/// <param name="Sub">Which of its parts, counted from the foot; round walls ring by ring.</param>
public readonly record struct PartOf(ShapeKind Kind, int Shape, int Sub);

/// <summary>
/// How the world comes down. Stairs and round towers are cut into parts that break one by one, and everything has to be
/// carried by the ground: straight down at no cost, sideways over a few metres. What loses that falls.
/// </summary>
public partial class ArenaWorld
{
    private const double RowHeight = 2.75, PartRun = 2.9;
    private const int SpiralParts = 8;

    // ───────────── Parts of stairs and towers ─────────────

    /// <summary>First part of every shape among the blocks, and how many of its parts are gone.</summary>
    private readonly List<int> _flightFirst = new(), _roundFirst = new(), _spiralFirst = new();
    private readonly Dictionary<int, PartOf> _parts = new();
    private readonly Dictionary<(ShapeKind, int), int> _hurt = new();
    private readonly Dictionary<(int, int), List<int>> _shellGrid = new();

    /// <summary>The shape a block is a part of; null for a plain block.</summary>
    public PartOf? ShapeOf(int block) => _parts.TryGetValue(block, out var p) ? p : null;

    public static int PartsOf(Flight f) => f.Ladder ? 1 : Math.Max(1, (int)Math.Round((f.Up is Climb.East or Climb.West ? f.X1 - f.X0 : f.Z1 - f.Z0) / PartRun));
    public static int SectorsOf(RoundWall r) => r.Inner <= 0 ? 1 : Math.Clamp((int)Math.Round(Math.Tau * r.Outer / 3.6), 6, 12);
    public static int RowsOf(RoundWall r) => Math.Max(1, (int)Math.Round((r.Y1 - r.Y0) / RowHeight));
    /// <summary>Where the first sector starts: a doorway is in the middle of it.</summary>
    public static double StartOf(RoundWall r) => r.DoorAngle - Math.PI / SectorsOf(r);
    public static int PartsPerTurn => SpiralParts;

    public void Add(Flight f)
    {
        _flightFirst.Add(_blocks.Count);
        _flights.Add(f);
        int n = PartsOf(f);
        bool x = f.Up is Climb.East or Climb.West;
        for (int i = 0; i < n; i++)
        {
            // Part 0 is at the foot
            double a = (double)i / n, b = (double)(i + 1) / n;
            if (f.Up is Climb.West or Climb.North) (a, b) = (1 - b, 1 - a);
            var (x0, x1) = x ? (f.X0 + (f.X1 - f.X0) * a, f.X0 + (f.X1 - f.X0) * b) : (f.X0, f.X1);
            var (z0, z1) = x ? (f.Z0, f.Z1) : (f.Z0 + (f.Z1 - f.Z0) * a, f.Z0 + (f.Z1 - f.Z0) * b);
            double low = f.Y0 + (f.Y1 - f.Y0) * i / n, high = f.Y0 + (f.Y1 - f.Y0) * (i + 1) / n;
            AddPart(new Block(Stuff.Stair, new(x0, f.Filled || f.Ladder ? f.Y0 : Math.Max(f.Y0, low - Flight.Thickness), z0), new(x1, high, z1), f.Hewn ? 0 : f.Ladder ? Balance.LadderStrength : Balance.StairStrength, true, true),
                new PartOf(ShapeKind.Flight, _flights.Count - 1, i));
        }
    }

    public void Add(RoundWall r)
    {
        _roundFirst.Add(_blocks.Count);
        _rounds.Add(r);
        int rows = RowsOf(r), sectors = SectorsOf(r);
        double strength = Balance.WallStrength(Math.Clamp(r.Outer - r.Inner, 0.4, 1.6));
        for (int k = 0; k < rows; k++)
            for (int s = 0; s < sectors; s++)
            {
                var (min, max) = sectors == 1 ? (new Vec3(r.X - r.Outer, 0, r.Z - r.Outer), new Vec3(r.X + r.Outer, 0, r.Z + r.Outer))
                    : ArcBox(r.X, r.Z, r.Inner, r.Outer, StartOf(r) + Math.Tau * s / sectors, Math.Tau / sectors);
                AddPart(new Block(Stuff.Tower, min with { Y = r.Y0 + (r.Y1 - r.Y0) * k / rows }, max with { Y = r.Y0 + (r.Y1 - r.Y0) * (k + 1) / rows }, strength, true, true),
                    new PartOf(ShapeKind.Round, _rounds.Count - 1, k * sectors + s));
            }
    }

    public void Add(Spiral s)
    {
        _spiralFirst.Add(_blocks.Count);
        _spirals.Add(s);
        for (int i = 0; i <= s.Turns * SpiralParts; i++)
        {
            bool landing = i == s.Turns * SpiralParts;
            double low = s.Y0 + s.Pitch * i / SpiralParts, high = landing ? low : low + s.Pitch / SpiralParts;
            var (min, max) = ArcBox(s.X, s.Z, s.Inner, s.Outer, s.Angle0 + Math.Tau * i / SpiralParts, Math.Tau * (landing ? Spiral.Landing : 1.0 / SpiralParts));
            AddPart(new Block(Stuff.Tread, min with { Y = Math.Max(s.Y0, low - Spiral.Thickness) }, max with { Y = high }, Balance.TreadStrength, true, true), new PartOf(ShapeKind.Spiral, _spirals.Count - 1, i));
        }
    }

    private static (Vec3 Min, Vec3 Max) ArcBox(double x, double z, double inner, double outer, double from, double span)
    {
        double x0 = double.MaxValue, z0 = double.MaxValue, x1 = double.MinValue, z1 = double.MinValue;
        for (int i = 0; i <= 6; i++)
            foreach (double r in new[] { inner, outer })
            {
                double px = x + Math.Cos(from + span * i / 6) * r, pz = z + Math.Sin(from + span * i / 6) * r;
                (x0, x1, z0, z1) = (Math.Min(x0, px), Math.Max(x1, px), Math.Min(z0, pz), Math.Max(z1, pz));
            }
        return (new(x0, 0, z0), new(x1, 0, z1));
    }

    private void AddPart(Block b, PartOf part)
    {
        _parts[_blocks.Count] = part;
        Enter(b, _shellGrid);
    }

    private bool Hurt(ShapeKind kind, int shape) => _hurt.Count > 0 && _hurt.GetValueOrDefault((kind, shape)) > 0;

    private int FlightPart(int i, double x, double z)
    {
        var f = _flights[i];
        int n = PartsOf(f);
        double t = f.Up switch
        {
            Climb.East => (x - f.X0) / (f.X1 - f.X0),
            Climb.West => (f.X1 - x) / (f.X1 - f.X0),
            Climb.South => (z - f.Z0) / (f.Z1 - f.Z0),
            _ => (f.Z1 - z) / (f.Z1 - f.Z0),
        };
        return _flightFirst[i] + Math.Clamp((int)(t * n), 0, n - 1);
    }
    /// <summary>The part of this flight at a point has been shot away.</summary>
    private bool NoStair(int i, double x, double z) => Hurt(ShapeKind.Flight, i) && _gone[FlightPart(i, x, z)];

    private static int Sector(RoundWall r, double dx, double dz)
    {
        int n = SectorsOf(r);
        double a = (Math.Atan2(dz, dx) - StartOf(r)) / Math.Tau;
        return Math.Min(n - 1, (int)((a - Math.Floor(a)) * n));
    }
    private static int Row(RoundWall r, double y) => Math.Clamp((int)((y - r.Y0) / (r.Y1 - r.Y0) * RowsOf(r)), 0, RowsOf(r) - 1);
    private int RoundPart(int i, int sector, int row) => _roundFirst[i] + row * SectorsOf(_rounds[i]) + sector;
    /// <summary>Is any of this sector left between the two heights?</summary>
    private bool RoundStands(int i, int sector, double low, double high)
    {
        var r = _rounds[i];
        for (int k = Row(r, low), last = Row(r, high - 1e-6); k <= last; k++)
            if (!_gone[RoundPart(i, sector, k)]) return true;
        return false;
    }

    /// <summary>In a round wall that has holes: the sides of a hole push a body back into it.</summary>
    /// <returns>True when the body is in a hole (or was put back there): the wall itself does not touch it.</returns>
    private bool InBreach(int i, ref double x, ref double z, double radius, double low, double high, ref bool moved)
    {
        var r = _rounds[i];
        double dx = x - r.X, dz = z - r.Z, d = Math.Sqrt(dx * dx + dz * dz);
        int n = SectorsOf(r), s = Sector(r, dx, dz);
        bool here = RoundStands(i, s, low, high);
        if (n == 1 || d < 1e-6) return !here;
        double at = Math.Atan2(dz, dx), step = Math.Tau / n, from = StartOf(r) + s * step;
        foreach (int side in new[] { -1, 1 })
        {
            if (RoundStands(i, (s + side + n) % n, low, high) == here) continue;
            double edge = side < 0 ? from : from + step, off = Math.Abs(Math.IEEERemainder(at - edge, Math.Tau)), across = d * Math.Sin(Math.Min(off, Math.PI / 2));
            double into = here ? side : -side;
            if (here ? across > 0.3 || d <= r.Inner || d >= r.Outer : across >= radius || d <= r.Inner - radius * 0.5 || d >= r.Outer + radius * 0.5) continue;
            double to = edge + into * Math.Asin(Math.Min(1, (radius + 1e-6) / d));
            (x, z) = (r.X + Math.Cos(to) * d, r.Z + Math.Sin(to) * d);
            moved = true;
            return true;
        }
        return !here;
    }

    /// <summary>Treads that still stand above a point, lowest first.</summary>
    private IEnumerable<double> Treads(int i, double dx, double dz)
    {
        var s = _spirals[i];
        double part = s.Part(dx, dz);
        bool hurt = Hurt(ShapeKind.Spiral, i);
        int sub = Math.Min(SpiralParts - 1, (int)(part * SpiralParts)), first = _spiralFirst[i];
        for (int k = 0; k < s.Turns; k++)
            if (!hurt || !_gone[first + k * SpiralParts + sub]) yield return s.Y0 + s.Pitch * (k + part);
        if (part <= Spiral.Landing && (!hurt || !_gone[first + s.Turns * SpiralParts])) yield return s.Top;
    }

    /// <summary>What a person standing at this height stands on; empty = the ground or something that never breaks.</summary>
    internal int[] FootingAt(double x, double z, double y)
    {
        if (y < 0.05) return [];
        var on = new List<int>();
        foreach (int i in Near(x, z))
        {
            var b = _blocks[i];
            if (Skip(i) || Math.Abs(b.Max.Y - y) > 0.05) continue;
            double dx = Outside(x, b.Min.X, b.Max.X), dz = Outside(z, b.Min.Z, b.Max.Z);
            if (dx * dx + dz * dz >= Foothold * Foothold) continue;
            if (b.Strength <= 0) return [];
            on.Add(i);
        }
        for (int i = 0; i < _flights.Count; i++)
        {
            var f = _flights[i];
            if (x >= f.X0 - Foothold && x <= f.X1 + Foothold && z >= f.Z0 - Foothold && z <= f.Z1 + Foothold && Math.Abs(f.HeightAt(x, z) - y) < 0.05) on.Add(FlightPart(i, x, z));
        }
        for (int i = 0; i < _spirals.Count; i++)
        {
            var s = _spirals[i];
            double dx = x - s.X, dz = z - s.Z, part = s.Part(dx, dz);
            if (dx * dx + dz * dz > s.Outer * s.Outer) continue;
            for (int k = 0; k < s.Turns; k++)
                if (Math.Abs(s.Y0 + s.Pitch * (k + part) - y) < 0.05) on.Add(_spiralFirst[i] + k * SpiralParts + Math.Min(SpiralParts - 1, (int)(part * SpiralParts)));
            if (part <= Spiral.Landing && Math.Abs(s.Top - y) < 0.05) on.Add(_spiralFirst[i] + s.Turns * SpiralParts);
        }
        return on.ToArray();
    }

    // ───────────── What holds what ─────────────

    /// <summary>For every block those that can carry it, and how far its weight goes sideways to them.</summary>
    private (int By, float Far)[][]? _carriers;
    private int[][]? _carried;
    /// <summary>How far the weight of each block may go sideways: as far as when it was built and a little more.</summary>
    private double[]? _most;
    /// <summary>How far it goes now.</summary>
    private double[] _load = [];
    private int _loadOf = -1;

    /// <summary>Glass, furniture and gates carry only each other.</summary>
    private static bool Weak(Block b) => b.Soft || b.Stuff is Stuff.Gate or Stuff.Bars or Stuff.Rail or Stuff.Armour;
    private static bool Rests(Block b) => b.Min.Y < 0.05 || b.Strength <= 0;

    private void Tie()
    {
        int n = _blocks.Count;
        _carriers = new (int, float)[n][];
        var carried = new List<int>[n];
        for (int i = 0; i < n; i++) carried[i] = new();
        for (int i = 0; i < n; i++)
        {
            var b = _blocks[i];
            var by = new List<(int, float)>();
            if (b.Heavy)
            {
                // Whatever its rope is tied to
                if (Ray(b.Middle with { Y = b.Max.Y + 0.05 }, new(0, 1, 0), 20) is { Block: >= 0 } hook) by.Add((hook.Block, 0));
            }
            else if (!Rests(b) && !b.Hangs)
                foreach (int o in Around(b))
                {
                    var c = _blocks[o];
                    if (o == i || c.Hangs || !c.Touches(b) || (Weak(c) && !Weak(b))) continue;
                    bool under = Math.Abs(c.Max.Y - b.Min.Y) < 0.05;
                    if (under && c.Min.X < b.Max.X - 0.05 && c.Max.X > b.Min.X + 0.05 && c.Min.Z < b.Max.Z - 0.05 && c.Max.Z > b.Min.Z + 0.05) by.Add((o, 0));
                    // From the side they must share some height
                    else if (!Weak(c) && Math.Min(c.Max.Y, b.Max.Y) - Math.Max(c.Min.Y, b.Min.Y) > 0.1) by.Add((o, (float)Math.Max(1, Vec3.HorizontalDistance(b.Middle, c.Middle))));
                }
            _carriers[i] = by.OrderBy(x => x.Item1).ToArray();
            foreach (var (o, _) in by) carried[o].Add(i);
        }
        _carried = carried.Select(c => c.ToArray()).ToArray();
        // As built, whatever has already fallen
        var load = Weigh(asBuilt: true);
        _most = load.Select(l => Math.Max(l + Balance.FrameSlack, Balance.FrameReach)).ToArray();
    }

    private double[] Weigh(bool asBuilt = false)
    {
        int n = _blocks.Count;
        var load = new double[n];
        Array.Fill(load, double.PositiveInfinity);
        var todo = new PriorityQueue<int, double>();
        for (int i = 0; i < n; i++)
            if ((asBuilt || !_gone[i]) && (Rests(_blocks[i]) || (_blocks[i].Hangs && _carriers![i].Length == 0)))
            {
                load[i] = 0;
                todo.Enqueue(i, 0);
            }
        while (todo.TryDequeue(out int at, out double d))
        {
            // What is about to fall holds nothing
            if (d > load[at] || (!asBuilt && d > _most![at])) continue;
            foreach (int i in _carried![at])
            {
                if (!asBuilt && _gone[i]) continue;
                double far = d;
                foreach (var (by, side) in _carriers![i]) if (by == at) { far += side; break; }
                if (far >= load[i]) continue;
                load[i] = far;
                todo.Enqueue(i, far);
            }
        }
        return load;
    }

    private double[] Load()
    {
        if (_carriers == null) Tie();
        if (_loadOf != Version) (_load, _loadOf) = (Weigh(), Version);
        return _load;
    }

    /// <summary>Could this block stand where it is: is there a way for its weight down to the ground?</summary>
    public bool Held(int block)
    {
        var load = Load();
        if (Rests(_blocks[block]) || (_blocks[block].Hangs && _carriers![block].Length == 0)) return true;
        foreach (var (by, side) in _carriers![block])
            if (!_gone[by] && load[by] <= _most![by] && load[by] + side <= _most[block]) return true;
        return false;
    }

    /// <summary>Everything that has lost its hold falls.</summary>
    private void Settle()
    {
        var load = Load();
        List<int>? falls = null;
        for (int i = 0; i < load.Length; i++)
            if (!_gone[i] && load[i] > _most![i]) (falls ??= new()).Add(i);
        if (falls == null) return;
        // From the bottom up, as the eye expects
        foreach (int i in falls.OrderBy(i => _blocks[i].Min.Y).ThenBy(i => i)) Break(i);
        // They held nothing any more, so the others stand as they stood
        _loadOf = Version;
        foreach (int i in falls) _load[i] = double.PositiveInfinity;
    }

    private void Break(int block)
    {
        _strength[block] = 0;
        Flip(block, true);
    }

    private void Flip(int block, bool gone)
    {
        _gone[block] = gone;
        if (_parts.TryGetValue(block, out var p)) _hurt[(p.Kind, p.Shape)] = _hurt.GetValueOrDefault((p.Kind, p.Shape)) + (gone ? 1 : -1);
        Version++;
        Changed?.Invoke(block, gone);
    }

    /// <summary>A burst: everything breakable in reach is hurt first, then what has lost its hold comes down.</summary>
    public void Blast(Vec3 p, double damage, double radius)
    {
        bool broke = false;
        foreach (int i in Within(p, radius))
            if (!_gone[i] || _strength[i] > 0) broke |= Wound(i, damage * (1 - _blocks[i].DistanceTo(p) / radius));
        if (broke) Settle();
    }

    /// <summary>Damages a block; what it held up falls with it.</summary>
    /// <returns>True when it broke.</returns>
    public bool Damage(int block, double amount)
    {
        if (!Wound(block, amount)) return false;
        // A window or a cup: nothing stands on it
        if (_carried![block].Any(i => !_gone[i])) Settle();
        return true;
    }

    private bool Wound(int block, double amount)
    {
        if (_blocks[block].Strength <= 0 || amount <= 0) return false;
        // While everything still hangs where it was hung
        if (_carriers == null) Tie();
        // Rubble being rebuilt can be shot apart too
        _strength[block] = Math.Max(0, _strength[block] - amount);
        if (_gone[block] || _strength[block] > 0)
        {
            Worn?.Invoke(block);
            return false;
        }
        Break(block);
        return true;
    }
}
