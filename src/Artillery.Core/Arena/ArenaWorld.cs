namespace Artillery.Core;

/// <summary>What a solid is made of or looks like. The rules treat them all alike, but bullets may one day not.</summary>
public enum Stuff : byte
{
    Stone, DarkStone, Paving, Planks, Glass, Rail, Merlon, Column, Steps,
    Table, Bench, Shelf, Bed, Barrel, Crate, Hearth, Throne, Altar, Tomb, Anvil, Hedge, Armour, Rack, Chimney, Bars, Counter,
    Gate, Palisade, Sandbags, Trunk, Beam, Powder, Awning, Chandelier, Bell, Load,
    /// <summary>A part of a <see cref="Flight"/>, a <see cref="RoundWall"/> and a <see cref="Spiral"/>. The block says how much it takes and where
    /// it is; people and bullets meet the shape itself.</summary>
    Stair, Tower, Tread,
}

/// <summary>An axis-aligned block.</summary>
/// <param name="Strength">How much damage it takes; 0 = nothing breaks it.</param>
/// <param name="Repairable">Part of the building: builders can put it back.</param>
/// <param name="Frame">A floor, a pillar, a stair, a tower or an outer wall: it breaks too, but bots do not plan to walk through it.</param>
public readonly record struct Block(Stuff Stuff, Vec3 Min, Vec3 Max, double Strength = 0, bool Repairable = false, bool Frame = false)
{
    /// <summary>Only a part of a shape, see <see cref="PartOf"/>.</summary>
    public bool Shell => Stuff is Stuff.Stair or Stuff.Tower or Stuff.Tread;
    /// <summary>Bullets break it too, not only cannonballs.</summary>
    public bool Soft => Stuff is Stuff.Glass or Stuff.Table or Stuff.Bench or Stuff.Shelf or Stuff.Bed or Stuff.Barrel or Stuff.Crate or Stuff.Hedge or Stuff.Rack or Stuff.Counter or Stuff.Powder || Hangs;
    /// <summary>Held by ropes from above.</summary>
    public bool Hangs => Heavy || Stuff == Stuff.Awning;
    /// <summary>Kills whoever is under it when it comes down.</summary>
    public bool Heavy => Stuff is Stuff.Chandelier or Stuff.Bell or Stuff.Load;
    public double DistanceTo(Vec3 p)
    {
        double x = Math.Max(0, Math.Max(Min.X - p.X, p.X - Max.X)), y = Math.Max(0, Math.Max(Min.Y - p.Y, p.Y - Max.Y)), z = Math.Max(0, Math.Max(Min.Z - p.Z, p.Z - Max.Z));
        return Math.Sqrt(x * x + y * y + z * z);
    }
    /// <summary>Do the two share a face, an edge or some space?</summary>
    public bool Touches(Block o) => Min.X < o.Max.X + 0.02 && Max.X > o.Min.X - 0.02 && Min.Y < o.Max.Y + 0.02 && Max.Y > o.Min.Y - 0.02 && Min.Z < o.Max.Z + 0.02 && Max.Z > o.Min.Z - 0.02;
    /// <summary>How far along the ray it is hit, or infinity.</summary>
    public double Ray(Vec3 from, Vec3 dir)
    {
        double near = 0, far = double.PositiveInfinity;
        return Slab(from.X, dir.X, Min.X, Max.X, ref near, ref far) && Slab(from.Y, dir.Y, Min.Y, Max.Y, ref near, ref far) && Slab(from.Z, dir.Z, Min.Z, Max.Z, ref near, ref far)
            ? near : double.PositiveInfinity;
    }
    private static bool Slab(double o, double d, double min, double max, ref double near, ref double far)
    {
        if (Math.Abs(d) < 1e-12) return o >= min && o <= max;
        double a = (min - o) / d, b = (max - o) / d;
        if (a > b) (a, b) = (b, a);
        near = Math.Max(near, a);
        far = Math.Min(far, b);
        return near <= far;
    }
    public Vec3 Size => Max - Min;
    public Vec3 Middle => (Min + Max) * 0.5;
}

public enum Climb : byte { East, West, South, North }

/// <summary>A straight flight of stairs that rises towards <paramref name="Up"/>. Feet follow the slope, not the single steps.</summary>
/// <param name="Filled">Solid down to its foot; otherwise people can walk under the high end.</param>
/// <param name="Ladder">Leans against a wall, steeper than stairs; people climb it slowly.</param>
public readonly record struct Flight(double X0, double Z0, double X1, double Z1, double Y0, double Y1, Climb Up, bool Filled, bool Ladder = false, bool Hewn = false)
{
    public const double Thickness = 0.5;
    public double HeightAt(double x, double z)
    {
        double t = Up switch
        {
            Climb.East => (x - X0) / (X1 - X0),
            Climb.West => (X1 - x) / (X1 - X0),
            Climb.South => (z - Z0) / (Z1 - Z0),
            _ => (Z1 - z) / (Z1 - Z0),
        };
        return Y0 + (Y1 - Y0) * Math.Clamp(t, 0, 1);
    }
}

/// <summary>A round wall (a tower, a well) with doorways.</summary>
/// <param name="DoorAngle">Direction of the doorways from the middle: 0 = east, a quarter turn = south.</param>
/// <param name="DoorSills">Floor height of each doorway.</param>
public sealed record RoundWall(double X, double Z, double Inner, double Outer, double Y0, double Y1, double DoorAngle, double[] DoorSills)
{
    public const double DoorHalf = 1.3, DoorHeight = 3.0;

    /// <summary>Is this body in one of the doorways (between the jambs, with its shoulders)?</summary>
    public bool InDoor(double dx, double dz, double radius, double low, double high)
    {
        double c = Math.Cos(DoorAngle), s = Math.Sin(DoorAngle);
        if (dx * c + dz * s <= 0 || Math.Abs(dz * c - dx * s) > DoorHalf - radius) return false;
        foreach (double sill in DoorSills)
            if (low >= sill - 0.6 && high <= sill + DoorHeight) return true;
        return false;
    }
}

/// <summary>Spiral stairs around a pillar; one turn climbs <paramref name="Pitch"/>. They end in a landing.</summary>
public readonly record struct Spiral(double X, double Z, double Inner, double Outer, double Y0, double Pitch, double Angle0, int Turns)
{
    public const double Thickness = 0.35, Landing = 0.17;
    public double Top => Y0 + Pitch * Turns;

    /// <summary>Part of a turn from the start to this direction, 0–1.</summary>
    public double Part(double dx, double dz)
    {
        double a = (Math.Atan2(dz, dx) - Angle0) / Math.Tau;
        return a - Math.Floor(a);
    }

    /// <summary>Tread heights above a point, lowest first.</summary>
    public IEnumerable<double> Treads(double dx, double dz)
    {
        double part = Part(dx, dz);
        for (int i = 0; i < Turns; i++) yield return Y0 + Pitch * (i + part);
        if (part <= Landing) yield return Top;
    }
}

/// <summary>
/// Solid geometry people walk in, made of a few simple shapes so that the server and every client move a person exactly
/// alike, without Godot's physics.
/// </summary>
public partial class ArenaWorld
{
    private const double Cell = 4;
    /// <summary>A person standing on an edge does not fall while this much of them is above it.</summary>
    private const double Foothold = 0.2;

    private readonly List<Block> _blocks = new();
    private readonly List<Flight> _flights = new();
    private readonly List<RoundWall> _rounds = new();
    private readonly List<Spiral> _spirals = new();
    private readonly Dictionary<(int, int), List<int>> _grid = new();

    public IReadOnlyList<Block> Blocks => _blocks;
    public IReadOnlyList<Flight> Flights => _flights;
    public IReadOnlyList<RoundWall> Rounds => _rounds;
    public IReadOnlyList<Spiral> Spirals => _spirals;

    public void Add(Block b) => Enter(b, _grid);

    private void Enter(Block b, Dictionary<(int, int), List<int>> grid)
    {
        if (b.Max.X - b.Min.X < 1e-6 || b.Max.Y - b.Min.Y < 1e-6 || b.Max.Z - b.Min.Z < 1e-6) return;
        for (int x = Key(b.Min.X - 1); x <= Key(b.Max.X + 1); x++)
            for (int z = Key(b.Min.Z - 1); z <= Key(b.Max.Z + 1); z++)
            {
                if (!grid.TryGetValue((x, z), out var list)) grid[(x, z)] = list = new List<int>();
                list.Add(_blocks.Count);
            }
        _blocks.Add(b);
        _strength.Add(b.Strength);
        _gone.Add(false);
    }

    // ───────────── Breaking and rebuilding ─────────────

    private readonly List<double> _strength = new();
    private readonly List<bool> _gone = new();
    /// <summary>Changes whenever a block falls or stands again.</summary>
    public int Version { get; private set; }
    /// <summary>A block fell (true) or stands again (false).</summary>
    public event Action<int, bool>? Changed;
    /// <summary>A standing block was hurt or mended.</summary>
    public event Action<int>? Worn;
    /// <summary>Nobody gets out of here, not even by jumping off a roof over the outer wall.</summary>
    public Rect? Limits { get; protected set; }
    /// <summary>For path finding: look at the world as if no wall or thing that can break were there, only its frame.</summary>
    internal bool Bare;

    public bool Stands(int block) => !_gone[block];
    public double StrengthOf(int block) => _strength[block];
    private bool Skip(int i) => _gone[i] || (Bare && _blocks[i] is { Strength: > 0, Frame: false });

    /// <summary>Replica: a block as the server says it is. Nothing else falls with it: the server names every one.</summary>
    internal void Set(WallState w)
    {
        if (w.Block < 0 || w.Block >= _blocks.Count) return;
        _strength[w.Block] = Math.Clamp(w.Strength, 0, _blocks[w.Block].Strength);
        if (_gone[w.Block] != w.Stands) { Worn?.Invoke(w.Block); return; }
        Flip(w.Block, !w.Stands);
    }

    public WallState StateOf(int block) => new(block, _strength[block], !_gone[block]);

    /// <summary>A block is as good as new again.</summary>
    internal void Restore(int block)
    {
        _strength[block] = _blocks[block].Strength;
        if (!_gone[block]) { Worn?.Invoke(block); return; }
        Flip(block, false);
    }

    /// <summary>Builders add strength; rubble stands again at half of the full strength.</summary>
    /// <param name="clear">Nobody is in the way.</param>
    public double Mend(int block, double amount, bool clear)
    {
        var b = _blocks[block];
        if (!b.Repairable || (_gone[block] && !Held(block))) return 0;
        double before = _strength[block], most = _gone[block] && !clear ? b.Strength * 0.49 : b.Strength;
        _strength[block] = Math.Max(before, Math.Min(most, before + amount));
        if (_gone[block] && _strength[block] >= b.Strength / 2)
        {
            Flip(block, false);
        }
        else Worn?.Invoke(block);
        return _strength[block] - before;
    }

    /// <summary>Blocks that may touch this one (with repeats removed).</summary>
    private HashSet<int> Around(Block b)
    {
        var found = new HashSet<int>();
        for (int x = Key(b.Min.X); x <= Key(b.Max.X); x++)
            for (int z = Key(b.Min.Z); z <= Key(b.Max.Z); z++)
            {
                if (_grid.TryGetValue((x, z), out var list)) found.UnionWith(list);
                if (_shellGrid.TryGetValue((x, z), out list)) found.UnionWith(list);
            }
        return found;
    }

    /// <summary>Breakable blocks within reach of a burst.</summary>
    public List<int> Within(Vec3 p, double radius) =>
        Around(new Block(Stuff.Stone, p - new Vec3(radius, radius, radius), p + new Vec3(radius, radius, radius)))
            .Where(i => _blocks[i].Strength > 0 && _blocks[i].DistanceTo(p) < radius).Order().ToList();

    /// <summary>Breakable walls and things a body here would touch, standing or not.</summary>
    internal IEnumerable<int> InTheWay(double x, double z, double radius, double low, double high)
    {
        foreach (int i in Near(x, z))
        {
            var b = _blocks[i];
            if (b.Strength <= 0 || b.Frame || b.Max.Y <= low || b.Min.Y >= high) continue;
            double dx = Outside(x, b.Min.X, b.Max.X), dz = Outside(z, b.Min.Z, b.Max.Z);
            if (dx * dx + dz * dz < radius * radius) yield return i;
        }
    }

    /// <summary>Everything breakable that reaches into a box, standing or not, stairs and towers too.</summary>
    internal int[] Filling(Vec3 min, Vec3 max) => Around(new Block(Stuff.Stone, min, max))
        .Where(i => _blocks[i] is { Strength: > 0 } b && b.Min.X < max.X && b.Max.X > min.X && b.Min.Y < max.Y && b.Max.Y > min.Y && b.Min.Z < max.Z && b.Max.Z > min.Z).Order().ToArray();

    // ───────────── Bullets ─────────────

    /// <param name="Block">Index of the block hit, −1 = the ground.</param>
    public readonly record struct Hit(double Distance, int Block);

    /// <summary>The first solid thing along a ray (<paramref name="dir"/> of length 1).</summary>
    public Hit? Ray(Vec3 from, Vec3 dir, double range)
    {
        double best = range;
        int block = -2;
        if (dir.Y < 0 && from.Y / -dir.Y < best) (best, block) = (from.Y / -dir.Y, -1);
        // Cell by cell; each cell also lists what stands up to a metre beyond its edges
        int cx = Key(from.X), cz = Key(from.Z), sx = Math.Sign(dir.X), sz = Math.Sign(dir.Z);
        double tx = sx == 0 ? double.PositiveInfinity : ((cx + (sx > 0 ? 1 : 0)) * Cell - from.X) / dir.X, tz = sz == 0 ? double.PositiveInfinity : ((cz + (sz > 0 ? 1 : 0)) * Cell - from.Z) / dir.Z;
        double at = 0;
        while (at < best)
        {
            if (_grid.TryGetValue((cx, cz), out var list))
                foreach (int i in list)
                {
                    if (_gone[i]) continue;
                    double t = _blocks[i].Ray(from, dir);
                    if (t < best) (best, block) = (t, i);
                }
            if (tx < tz) { at = tx; cx += sx; tx += Cell / Math.Abs(dir.X); }
            else { at = tz; cz += sz; tz += Cell / Math.Abs(dir.Z); }
            if (double.IsInfinity(at)) break;
        }
        for (int n = 0; n < _rounds.Count; n++)
        {
            var r = _rounds[n];
            int first = _roundFirst[n], sectors = SectorsOf(r);
            March(new Vec3(r.X - r.Outer, r.Y0, r.Z - r.Outer), new Vec3(r.X + r.Outer, r.Y1, r.Z + r.Outer), p =>
            {
                double dx = p.X - r.X, dz = p.Z - r.Z, d = Math.Sqrt(dx * dx + dz * dz);
                if (d >= r.Outer || d < r.Inner || r.InDoor(dx, dz, 0, p.Y, p.Y)) return -1;
                int part = first + Row(r, p.Y) * sectors + Sector(r, dx, dz);
                return _gone[part] ? -1 : part;
            });
        }
        for (int n = 0; n < _spirals.Count; n++)
        {
            var s = _spirals[n];
            int i = n;
            March(new Vec3(s.X - s.Outer, s.Y0, s.Z - s.Outer), new Vec3(s.X + s.Outer, s.Top, s.Z + s.Outer), p =>
            {
                double dx = p.X - s.X, dz = p.Z - s.Z;
                if (dx * dx + dz * dz >= s.Outer * s.Outer) return -1;
                foreach (double h in Treads(i, dx, dz))
                    if (p.Y < h && p.Y > h - Spiral.Thickness) return _spiralFirst[i] + Math.Min(s.Turns * SpiralParts, (int)((h - s.Y0) / s.Pitch * SpiralParts + 1e-6));
                return -1;
            });
        }
        for (int n = 0; n < _flights.Count; n++)
        {
            var f = _flights[n];
            int i = n;
            March(new Vec3(f.X0, f.Y0, f.Z0), new Vec3(f.X1, f.Y1, f.Z1), p =>
            {
                double h = f.HeightAt(p.X, p.Z);
                if (p.Y >= h || (!f.Filled && p.Y <= h - Flight.Thickness)) return -1;
                int part = FlightPart(i, p.X, p.Z);
                return _gone[part] ? -1 : part;
            });
        }
        return block == -2 ? null : new Hit(best, block);

        void March(Vec3 min, Vec3 max, Func<Vec3, int> solid)
        {
            const double step = 0.1;
            var box = new Block(Stuff.Stone, min, max);
            for (double t = box.Ray(from, dir) + 1e-6; t < best; t += step)
            {
                var p = from + dir * t;
                if (box.DistanceTo(p) > 1e-3) return;
                if (solid(p) is >= 0 and var part) { (best, block) = (t, part); return; }
            }
        }
    }

    /// <summary>Nothing solid between the two points.</summary>
    public bool Sees(Vec3 a, Vec3 b)
    {
        double d = (b - a).Length;
        return d < 1e-6 || Ray(a, (b - a) * (1 / d), d) == null;
    }

    private static int Key(double v) => (int)Math.Floor(v / Cell);
    private static readonly List<int> None = new();
    private List<int> Near(double x, double z) => _grid.GetValueOrDefault((Key(x), Key(z)), None);

    private static double Outside(double v, double min, double max) => v < min ? v - min : v > max ? v - max : 0;

    /// <summary>The highest floor under a person that is not above <paramref name="limit"/>. The ground itself is 0.</summary>
    public double FloorAt(double x, double z, double limit)
    {
        double best = 0;
        foreach (int i in Near(x, z))
        {
            var b = _blocks[i];
            if (Skip(i)) continue;
            if (b.Max.Y > limit || b.Max.Y <= best) continue;
            double dx = Outside(x, b.Min.X, b.Max.X), dz = Outside(z, b.Min.Z, b.Max.Z);
            if (dx * dx + dz * dz < Foothold * Foothold) best = b.Max.Y;
        }
        for (int i = 0; i < _flights.Count; i++)
        {
            var f = _flights[i];
            if (x < f.X0 - Foothold || x > f.X1 + Foothold || z < f.Z0 - Foothold || z > f.Z1 + Foothold || NoStair(i, x, z)) continue;
            double h = f.HeightAt(x, z);
            if (h <= limit && h > best) best = h;
        }
        for (int i = 0; i < _spirals.Count; i++)
        {
            var s = _spirals[i];
            double dx = x - s.X, dz = z - s.Z, d2 = dx * dx + dz * dz;
            if (d2 > s.Outer * s.Outer) continue;
            foreach (double h in Treads(i, dx, dz))
                if (h <= limit && h > best) best = h;
        }
        // What is left of a round wall under a hole
        for (int i = 0; i < _rounds.Count; i++)
        {
            if (!Hurt(ShapeKind.Round, i)) continue;
            var r = _rounds[i];
            double dx = x - r.X, dz = z - r.Z, d = Math.Sqrt(dx * dx + dz * dz);
            if (d < r.Inner - Foothold || d > r.Outer + Foothold) continue;
            int rows = RowsOf(r), sector = Sector(r, dx, dz);
            for (int k = 0; k + 1 < rows; k++)
                if (r.Y0 + (r.Y1 - r.Y0) * (k + 1) / rows is var h && h <= limit && h > best && !_gone[RoundPart(i, sector, k)] && _gone[RoundPart(i, sector, k + 1)] && !r.InDoor(dx, dz, 0, h - 0.1, h - 0.1)) best = h;
        }
        return best;
    }

    public bool OnLadder(Vec3 feet)
    {
        for (int i = 0; i < _flights.Count; i++)
            if (_flights[i] is { Ladder: true } f && feet.X >= f.X0 && feet.X <= f.X1 && feet.Z >= f.Z0 && feet.Z <= f.Z1 && Math.Abs(f.HeightAt(feet.X, feet.Z) - feet.Y) < 0.5 && !NoStair(i, feet.X, feet.Z)) return true;
        return false;
    }

    /// <summary>Is the floor here, at this height, stretched cloth?</summary>
    public bool OnAwning(double x, double z, double floor)
    {
        foreach (int i in Near(x, z))
            if (_blocks[i] is { Stuff: Stuff.Awning } b && !_gone[i] && b.Max.Y == floor && Outside(x, b.Min.X, b.Max.X) == 0 && Outside(z, b.Min.Z, b.Max.Z) == 0) return true;
        return false;
    }

    /// <summary>The lowest ceiling above <paramref name="head"/>.</summary>
    public double CeilingAt(double x, double z, double radius, double head)
    {
        double best = double.PositiveInfinity;
        foreach (int i in Near(x, z))
        {
            var b = _blocks[i];
            if (Skip(i)) continue;
            if (b.Min.Y < head || b.Min.Y >= best) continue;
            double dx = Outside(x, b.Min.X, b.Max.X), dz = Outside(z, b.Min.Z, b.Max.Z);
            if (dx * dx + dz * dz < radius * radius) best = b.Min.Y;
        }
        for (int i = 0; i < _flights.Count; i++)
        {
            var f = _flights[i];
            if (f.Filled || x < f.X0 - radius || x > f.X1 + radius || z < f.Z0 - radius || z > f.Z1 + radius || NoStair(i, x, z)) continue;
            double h = f.HeightAt(x, z) - Flight.Thickness;
            if (h >= head && h < best) best = h;
        }
        for (int i = 0; i < _spirals.Count; i++)
        {
            var s = _spirals[i];
            double dx = x - s.X, dz = z - s.Z;
            if (dx * dx + dz * dz > s.Outer * s.Outer) continue;
            foreach (double h in Treads(i, dx, dz))
                if (h - Spiral.Thickness >= head && h - Spiral.Thickness < best) best = h - Spiral.Thickness;
        }
        // The lintels of the towers' doorways, and what is left above a hole
        for (int i = 0; i < _rounds.Count; i++)
        {
            var r = _rounds[i];
            bool hurt = Hurt(ShapeKind.Round, i);
            if (r.DoorSills.Length == 0 && !hurt) continue;
            double dx = x - r.X, dz = z - r.Z, d = Math.Sqrt(dx * dx + dz * dz), c = Math.Cos(r.DoorAngle), s = Math.Sin(r.DoorAngle);
            if (d > r.Outer + radius || d < r.Inner - radius) continue;
            int sector = Sector(r, dx, dz), rows = RowsOf(r);
            if (dx * c + dz * s > 0 && Math.Abs(dz * c - dx * s) <= RoundWall.DoorHalf)
                foreach (double sill in r.DoorSills)
                    if (sill + RoundWall.DoorHeight is var h && h >= head && h < best && h < r.Y1 && (!hurt || !_gone[RoundPart(i, sector, Row(r, h + 0.01))])) best = h;
            for (int k = 1; hurt && k < rows; k++)
                if (r.Y0 + (r.Y1 - r.Y0) * k / rows is var h && h >= head && h < best && _gone[RoundPart(i, sector, k - 1)] && !_gone[RoundPart(i, sector, k)] && !r.InDoor(dx, dz, 0, h + 0.1, h + 0.1)) best = h;
        }
        return best;
    }

    /// <summary>Pushes an upright body (a cylinder from <paramref name="low"/> to <paramref name="high"/>) out of the walls.</summary>
    /// <returns>False when there is no room for it here.</returns>
    public bool PushOut(ref double x, ref double z, double radius, double low, double high)
    {
        for (int pass = 0; pass < 4; pass++)
        {
            bool moved = false;
            if (Limits is { } l)
            {
                x = Math.Clamp(x, l.X0 + radius, l.X1 - radius);
                z = Math.Clamp(z, l.Z0 + radius, l.Z1 - radius);
            }
            foreach (int i in Near(x, z))
            {
                var b = _blocks[i];
                if (Skip(i)) continue;
                if (b.Max.Y <= low || b.Min.Y >= high) continue;
                double dx = Outside(x, b.Min.X, b.Max.X), dz = Outside(z, b.Min.Z, b.Max.Z), d2 = dx * dx + dz * dz;
                if (d2 >= radius * radius) continue;
                if (d2 > 1e-12)
                {
                    double d = Math.Sqrt(d2), k = (radius - d) / d + 1e-6;
                    x += dx * k;
                    z += dz * k;
                }
                else
                {
                    // The middle is inside: out through the nearest side
                    double w = x - b.Min.X, e = b.Max.X - x, n = z - b.Min.Z, s = b.Max.Z - z, m = Math.Min(Math.Min(w, e), Math.Min(n, s));
                    if (m == w) x = b.Min.X - radius;
                    else if (m == e) x = b.Max.X + radius;
                    else if (m == n) z = b.Min.Z - radius;
                    else z = b.Max.Z + radius;
                }
                moved = true;
            }
            // The side of a stair: whoever comes down beside it slides off instead of getting caught
            for (int i = 0; i < _flights.Count; i++)
            {
                var f = _flights[i];
                double dx = Outside(x, f.X0, f.X1), dz = Outside(z, f.Z0, f.Z1), d2 = dx * dx + dz * dz;
                if (d2 < 1e-12 || d2 >= radius * radius || NoStair(i, x, z)) continue;
                double top = f.HeightAt(x, z);
                if (top <= low || (f.Filled ? f.Y0 : top - Flight.Thickness) >= high) continue;
                double d = Math.Sqrt(d2), k = (radius - d) / d + 1e-6;
                x += dx * k;
                z += dz * k;
                moved = true;
            }
            for (int i = 0; i < _rounds.Count; i++)
            {
                var r = _rounds[i];
                if (r.Y1 <= low || r.Y0 >= high) continue;
                double dx = x - r.X, dz = z - r.Z, d = Math.Sqrt(dx * dx + dz * dz);
                if (d >= r.Outer + radius || d <= r.Inner - radius || r.InDoor(dx, dz, radius, low, high)) continue;
                if (Hurt(ShapeKind.Round, i) && InBreach(i, ref x, ref z, radius, low, high, ref moved)) continue;
                // In a doorway but off its middle: the jamb pushes sideways
                double c = Math.Cos(r.DoorAngle), s = Math.Sin(r.DoorAngle), along = dx * c + dz * s, side = dz * c - dx * s;
                if (r.DoorSills.Length > 0 && along > 0 && Math.Abs(side) < RoundWall.DoorHalf
                    && r.InDoor(along * c, along * s, radius, low, high))
                {
                    side = Math.CopySign(RoundWall.DoorHalf - radius - 1e-6, side);
                    x = r.X + along * c - side * s;
                    z = r.Z + along * s + side * c;
                }
                else
                {
                    double to = r.Inner > radius && d < (r.Inner + r.Outer) / 2 ? r.Inner - radius - 1e-6 : r.Outer + radius + 1e-6;
                    if (d < 1e-9) (dx, d) = (1, 1);
                    x = r.X + dx / d * to;
                    z = r.Z + dz / d * to;
                }
                moved = true;
            }
            if (!moved) return !InStairs(x, z, radius, low, high);
        }
        return false;
    }

    /// <summary>Stairs from the side or from below are a wall.</summary>
    private bool InStairs(double x, double z, double radius, double low, double high)
    {
        for (int i = 0; i < _flights.Count; i++)
        {
            var f = _flights[i];
            double dx = Outside(x, f.X0, f.X1), dz = Outside(z, f.Z0, f.Z1);
            if (dx * dx + dz * dz >= radius * radius || NoStair(i, x, z)) continue;
            double top = f.HeightAt(x, z);
            if (top > low && (f.Filled ? f.Y0 : top - Flight.Thickness) < high) return true;
        }
        for (int i = 0; i < _spirals.Count; i++)
        {
            var s = _spirals[i];
            double dx = x - s.X, dz = z - s.Z;
            if (dx * dx + dz * dz >= s.Outer * s.Outer) continue;
            foreach (double h in Treads(i, dx, dz))
                if (h > low && h - Spiral.Thickness < high) return true;
        }
        return false;
    }
}
