namespace Artillery.Core;

/// <summary>The maps of the siege.</summary>
public enum SiegeMapId : byte { Palace, Monastery, Kasbah, Stronghold, Town }

public enum Hole : byte { Door, Gate, Window }

/// <summary>A doorway or window in a wall: where the client draws the arch.</summary>
/// <param name="Along">True: the wall runs east–west.</param>
/// <param name="Foot">Middle of the opening's lower edge, on the wall's middle line.</param>
public readonly record struct Opening(Hole Kind, bool Along, Vec3 Foot, double Width, double Height, double Wall);

/// <param name="Key">Localized as room.{Key}.</param>
public sealed record Room(string Key, Vec3 Min, Vec3 Max)
{
    public bool Holds(Vec3 p) => p.X >= Min.X && p.X <= Max.X && p.Z >= Min.Z && p.Z <= Max.Z && p.Y >= Min.Y - 0.3 && p.Y < Max.Y - 0.3;
}

/// <summary>Where a person appears, looking along Yaw (0 = north, clockwise).</summary>
public readonly record struct SpawnPoint(Vec3 Feet, double Yaw);

/// <summary>A place on the besiegers' way: whoever of them falls comes back here while it is theirs.</summary>
/// <param name="At">The foot of its flag.</param>
public sealed record Outpost(Vec3 At, IReadOnlyList<SpawnPoint> Spawns);

/// <param name="Foot">The middle of the carriage.</param>
/// <param name="Yaw">Where it looks at rest.</param>
public readonly record struct Cannon(Vec3 Foot, double Yaw, SiegeSide Side);

public readonly record struct Rect(double X0, double Z0, double X1, double Z1);

/// <summary>A pitched roof over a rectangle. Only for the eye: what people can touch below it is a block.</summary>
public readonly record struct Gable(Rect Over, double Eave, double Height, bool RidgeAlongX);
/// <summary>The top of a round tower: a cone or a dome.</summary>
public readonly record struct Crown(double X, double Z, double Foot, double Radius, double Height, bool Dome);
public enum LampKind : byte { Glow, Chandelier, Torch, Campfire }
/// <param name="At">Where the light is; a campfire's foot, a chandelier's ring.</param>
/// <param name="Drop">How far a chandelier hangs under its ceiling.</param>
public readonly record struct Lamp(LampKind Kind, Vec3 At, double Range = 12, double Energy = 3, double Drop = 0);
/// <summary>A rug on a floor.</summary>
public readonly record struct Cloth(Rect Over, double Y, bool Blue);

/// <summary>
/// A map of the siege: a castle in the north, the besiegers' camp in the south, joined by walls that break and are rebuilt.
/// Walls are made of panels about 3 m wide. Origin = the ground in the middle of the castle, the front looks south (+Z), storeys are
/// <see cref="Storey"/> high everywhere. A map is always the same: it needs no seed.
/// </summary>
public abstract class SiegeMap : ArenaWorld
{
    public const double Storey = 5.5, Slab = 0.5;
    /// <summary>Everybody stays inside this.</summary>
    public const double EdgeX = 62, EdgeNorth = -43, EdgeSouth = 104;

    public static SiegeMap Create(SiegeMapId id) => id switch
    {
        SiegeMapId.Monastery => new Monastery(),
        SiegeMapId.Kasbah => new Kasbah(),
        SiegeMapId.Stronghold => new Stronghold(),
        SiegeMapId.Town => new Town(),
        _ => new Palace(),
    };

    /// <summary>The land around each map.</summary>
    public static Biome BiomeOf(SiegeMapId id) => id switch
    {
        SiegeMapId.Kasbah => Biome.Desert,
        SiegeMapId.Stronghold => Biome.Mountains,
        _ => Biome.ForestHills,
    };

    public SiegeMapId Id { get; }
    private readonly List<Opening> _openings = new();
    private readonly List<Room> _rooms = new();
    public IReadOnlyList<Opening> Openings => _openings;
    public IReadOnlyList<Room> Rooms => _rooms;
    /// <summary>Where the defenders appear, and the besiegers in their camp.</summary>
    public IReadOnlyList<SpawnPoint> Defence { get; protected init; } = [];
    public IReadOnlyList<SpawnPoint> Attack { get; }
    /// <summary>The first two stand high behind the front, the next two are exposed, the last three are in the camp.</summary>
    public IReadOnlyList<Cannon> Cannons { get; protected init; } = [];
    public Outpost Outpost { get; protected init; } = new(Vec3.Zero, []);
    /// <summary>Whoever holds this place takes the castle.</summary>
    public Vec3 Throne { get; protected init; }

    // For the bots
    /// <summary>Places worth holding; the last three are next to the throne.</summary>
    public IReadOnlyList<Vec3> Posts { get; protected init; } = [];
    /// <summary>The line of the front of the house with the throne. The besiegers' cannons shoot at what is on it or before it.</summary>
    public double FrontZ { get; protected init; }
    /// <summary>The lowest part of the front worth a ball.</summary>
    public double FrontFrom { get; protected init; }
    /// <summary>Builders leave alone what is higher or farther out.</summary>
    public double MendTop { get; protected init; } = double.PositiveInfinity;
    private readonly double? _mendSouth;
    public double MendSouth { get => _mendSouth ?? FrontZ + 1; protected init => _mendSouth = value; }
    /// <summary>Where a place is now: when the floor under it is gone, it is on the next one below.</summary>
    public Vec3 Sunk(Vec3 p) => p with { Y = FloorAt(p.X, p.Z, p.Y + 0.3) };
    /// <summary>The throne comes down with its floor, and is taken where it lies.</summary>
    public Vec3 ThroneNow => Fresh().Throne;
    public Vec3 OutpostNow => Fresh().Outpost;
    private (int Version, Vec3 Throne, Vec3 Outpost) _now = (-1, default, default);
    private (int, Vec3 Throne, Vec3 Outpost) Fresh() => _now.Version == Version ? _now : _now = (Version, Sunk(Throne), Sunk(Outpost.At));
    /// <summary>A besieger in here is an alarm.</summary>
    public (Vec3 Min, Vec3 Max) Heart { get; protected init; }

    // For the eye only
    protected readonly List<Gable> _gables = new();
    protected readonly List<Crown> _crowns = new();
    protected readonly List<Lamp> _lamps = new();
    protected readonly List<Cloth> _cloths = new();
    public IReadOnlyList<Gable> Gables => _gables;
    public IReadOnlyList<Crown> Crowns => _crowns;
    public IReadOnlyList<Lamp> Lamps => _lamps;
    public IReadOnlyList<Cloth> Cloths => _cloths;

    public Room? RoomAt(Vec3 feet) => _rooms.Find(r => r.Holds(feet));

    protected SiegeMap(SiegeMapId id)
    {
        Id = id;
        Attack = new[] { 96.0, 99, 102 }.SelectMany(z => new[] { -34.0, -30, -22, -18, -14, -7, 7, 14, 18, 22, 30, 34 }.Select(x => new SpawnPoint(new(x, 0, z), 0))).ToArray();
    }

    /// <summary>The defenders' cannons and the three in the camp.</summary>
    protected static Cannon[] Guns(params Cannon[] own) => own.Concat(new Cannon[]
        { new(new(-24, 0, 88), 0, SiegeSide.Attack), new(new(0, 0, 90), 0, SiegeSide.Attack), new(new(24, 0, 88), 0, SiegeSide.Attack) }).ToArray();

    // ───────────── Building blocks ─────────────

    /// <param name="strength">0 = nothing breaks it; left out, as strong as such things are.</param>
    protected void Box(Stuff m, double x0, double y0, double z0, double x1, double y1, double z1, double strength = -1, bool wall = false)
    {
        if (strength < 0) strength = Balance.StrengthOf(m);
        else if (strength == 0) { Add(new Block(m, new(x0, y0, z0), new(x1, y1, z1))); return; }
        // Paving laid on the ground or on rock is the ground
        bool lining = m == Stuff.Paving && y1 - y0 < 0.4 && (y0 < 0.05 || Blocks.Any(r => r is { Stuff: Stuff.DarkStone, Strength: <= 0 } && r.Max.Y > y0 && r.Max.Y <= y1 && r.Min.X <= x0 && r.Max.X >= x1 && r.Min.Z <= z0 && r.Max.Z >= z1));
        if (strength > 0 || lining) { Add(new Block(m, new(x0, y0, z0), new(x1, y1, z1), strength, wall)); return; }
        // The frame, in panels
        static int Cuts(double size) => size > Balance.PanelSize * 1.25 ? (int)Math.Ceiling(size / Balance.PanelSize) : 1;
        bool whole = m is Stuff.Trunk or Stuff.Beam or Stuff.Hearth or Stuff.Chimney, repairable = m is Stuff.Stone or Stuff.DarkStone or Stuff.Paving or Stuff.Planks or Stuff.Column or Stuff.Steps;
        int nx = whole ? 1 : Cuts(x1 - x0), ny = whole ? 1 : Cuts(y1 - y0), nz = whole ? 1 : Cuts(z1 - z0);
        strength = Balance.FrameStrength(m, Math.Min(Math.Min(x1 - x0, y1 - y0), z1 - z0));
        for (int j = 0; j < ny; j++)
            for (int k = 0; k < nz; k++)
                for (int i = 0; i < nx; i++)
                    Add(new Block(m, new(x0 + (x1 - x0) * i / nx, y0 + (y1 - y0) * j / ny, z0 + (z1 - z0) * k / nz),
                        new(x0 + (x1 - x0) * (i + 1) / nx, y0 + (y1 - y0) * (j + 1) / ny, z0 + (z1 - z0) * (k + 1) / nz), strength, repairable, true));
    }

    /// <summary>Furniture: its middle on the floor, and its size.</summary>
    protected void Put(Stuff m, double x, double floor, double z, double sx, double height, double sz) =>
        Box(m, x - sx / 2, floor, z - sz / 2, x + sx / 2, floor + height, z + sz / 2);

    protected readonly record struct Gap(double At, Hole Kind, double Width, double Sill, double Height, bool Shut = false);
    protected static Gap Door(double at) => new(at, Hole.Door, 2.8, 0, 3.6);
    protected static Gap Window(double at) => new(at, Hole.Window, 1.5, 1.3, 3.0);

    /// <summary>A wall along X at <paramref name="line"/> (or along Z when not <paramref name="along"/>), with its doors and windows.</summary>
    protected void Wall(bool along, double line, double from, double to, double y0, double y1, double thick, params Gap[] gaps)
    {
        void One(double a, double b, double low, double high, Stuff m, double t, double strength, bool wall)
        {
            if (along) Box(m, a, low, line - t / 2, b, high, line + t / 2, strength, wall);
            else Box(m, line - t / 2, low, a, line + t / 2, high, b, strength, wall);
        }
        void Piece(double a, double b, double low, double high)
        {
            if (b - a < 1e-6 || high - low < 1e-6) return;
            int wide = (int)Math.Ceiling((b - a) / 3.2), rows = Math.Max(1, (int)Math.Round((high - low) / 2.6));
            for (int i = 0; i < wide; i++)
                for (int k = 0; k < rows; k++)
                    One(a + (b - a) * i / wide, a + (b - a) * (i + 1) / wide, low + (high - low) * k / rows, low + (high - low) * (k + 1) / rows,
                        Stuff.Stone, thick, Balance.WallStrength(thick), true);
        }
        double at = from;
        foreach (var g in gaps.OrderBy(g => g.At))
        {
            double a = g.At - g.Width / 2, b = g.At + g.Width / 2;
            Piece(at, a, y0, y1);
            Piece(a, b, y0, y0 + g.Sill);
            Piece(a, b, y0 + g.Sill + g.Height, y1);
            if (g.Kind == Hole.Window) One(a, b, y0 + g.Sill, y0 + g.Sill + g.Height, Stuff.Glass, 0.12, -1, false);
            if (g.Shut)
            {
                One(a, g.At, y0, y0 + g.Height, Stuff.Gate, 0.3, -1, true);
                One(g.At, b, y0, y0 + g.Height, Stuff.Gate, 0.3, -1, true);
            }
            _openings.Add(new Opening(g.Kind, along, along ? new(g.At, y0 + g.Sill, line) : new(line, y0 + g.Sill, g.At), g.Width, g.Height, thick));
            at = b;
        }
        Piece(at, to, y0, y1);
    }

    /// <summary>A floor whose top is at <paramref name="top"/>, without the holes.</summary>
    protected void Floor(Stuff m, double top, Rect r, params Rect[] holes)
    {
        var zs = holes.SelectMany(h => new[] { h.Z0, h.Z1 }).Append(r.Z0).Append(r.Z1).Where(z => z >= r.Z0 && z <= r.Z1).Distinct().Order().ToList();
        for (int i = 0; i + 1 < zs.Count; i++)
        {
            double mid = (zs[i] + zs[i + 1]) / 2, at = r.X0;
            foreach (var h in holes.Where(h => h.Z0 < mid && h.Z1 > mid).OrderBy(h => h.X0))
            {
                Box(m, at, top - Slab, zs[i], h.X0, top, zs[i + 1]);
                at = h.X1;
            }
            Box(m, at, top - Slab, zs[i], r.X1, top, zs[i + 1]);
        }
    }

    protected void RailX(double z, double x0, double x1, double floor) => Box(Stuff.Rail, x0, floor, z - 0.12, x1, floor + 1, z + 0.12);
    protected void RailZ(double x, double z0, double z1, double floor) => Box(Stuff.Rail, x - 0.12, floor, z0, x + 0.12, floor + 1, z1);

    protected void Name(string key, double floor, double x0, double z0, double x1, double z1, double height = Storey) =>
        _rooms.Add(new Room(key, new(x0, floor, z0), new(x1, floor + height, z1)));

    protected void Parapet(bool along, double line, double from, double to, double y)
    {
        Wall(along, line, from, to, y, y + 0.85, 0.6);
        int n = (int)((to - from + 1) / 2.4);
        double start = (from + to) / 2 - (n - 1) * 1.2;
        for (int i = 0; i < n; i++)
        {
            double c = start + i * 2.4;
            if (along) Box(Stuff.Merlon, c - 0.7, y + 0.85, line - 0.3, c + 0.7, y + 2, line + 0.3, wall: true);
            else Box(Stuff.Merlon, line - 0.3, y + 0.85, c - 0.7, line + 0.3, y + 2, c + 0.7, wall: true);
        }
    }

    /// <summary>The besiegers' camp, from the castle's outer wall to the south end of the map.</summary>
    protected void Camp(double wall)
    {
        const double x = 45, z = 104, h = 3.6;
        Box(Stuff.Palisade, -x - 0.4, 0, wall + 0.6, -x, h, z);
        Box(Stuff.Palisade, x, 0, wall + 0.6, x + 0.4, h, z);
        Box(Stuff.Palisade, -x - 0.4, 0, z, x + 0.4, h, z + 0.4);
        Name("camp", 0, -x, wall, x, z, 4);
        foreach (double at in new[] { -24.0, 0, 24 })
        {
            double front = at == 0 ? 86.5 : 84.5;
            foreach (double side in new[] { -3.4, 3.4 }) Put(Stuff.Sandbags, at + side, 0, front, 3.6, 1.2, 0.9);
        }
        foreach (double at in new[] { -34.0, -12, 12, 34 }) Put(Stuff.Sandbags, at, 0, 74, 5, 1.2, 0.9);
        foreach (double at in new[] { -18.0, 6, 27 }) Put(Stuff.Sandbags, at, 0, 66, 4, 1.2, 0.9);
        foreach (double at in new[] { -38.0, -10.5, 18, 38 }) Put(Stuff.Crate, at, 0, 93, 1.6, 1.4, 1.6);
    }

    // ───────────── Bigger pieces ─────────────

    protected const double North = 0, East = Math.PI / 2, South = Math.PI, West = -Math.PI / 2;
    protected static Gap Gate(double at, double width = 5, double height = 3.8) => new(at, Hole.Gate, width, 0, height, true);

    /// <summary>Four walls; the lines are their middles, <paramref name="y1"/> is where they end.</summary>
    protected void Walls(Rect r, double y0, double y1, double t, Gap[] north, Gap[] south, Gap[] west, Gap[] east)
    {
        double h = t / 2;
        Wall(true, r.Z0, r.X0 - h, r.X1 + h, y0, y1, t, north);
        Wall(true, r.Z1, r.X0 - h, r.X1 + h, y0, y1, t, south);
        Wall(false, r.X0, r.Z0 + h, r.Z1 - h, y0, y1, t, west);
        Wall(false, r.X1, r.Z0 + h, r.Z1 - h, y0, y1, t, east);
    }

    protected static Rect Grown(Rect r, double by) => new(r.X0 - by, r.Z0 - by, r.X1 + by, r.Z1 + by);

    /// <summary>A rail or a line of battlements with openings in it.</summary>
    protected void Edge(bool along, double line, double from, double to, double y, bool battlements, params (double From, double To)[] open)
    {
        double at = from;
        foreach (var (a, b) in open.Append((to, to)).OrderBy(o => o.Item1))
        {
            if (a - at > 0.3)
            {
                if (battlements) Parapet(along, line, at, a, y);
                else if (along) RailX(line, at, a, y);
                else RailZ(line, at, a, y);
            }
            at = b;
        }
    }

    /// <summary>A pitched roof on a flat one; <paramref name="solid"/> when people can get to its foot.</summary>
    protected void Attic(Rect r, double y, double height, bool ridgeAlongX, bool solid)
    {
        if (solid) Box(Stuff.Stone, r.X0, y, r.Z0, r.X1, y + 2.4, r.Z1);
        _gables.Add(new Gable(r, solid ? y + 2.4 : y, height, ridgeAlongX));
    }

    /// <summary>A round tower with a spiral stair, standing against a wall whose outer face is towards <paramref name="wallX"/>.</summary>
    protected void StairTower(double x, double z, double y0, int turns, double top, double wallX)
    {
        const double inner = 4.8, outer = 6;
        double door = wallX > x ? 0 : Math.PI, side = Math.Sign(wallX - x);
        var sills = Enumerable.Range(0, turns + 1).Select(i => y0 + i * Storey).ToArray();
        Add(new RoundWall(x, z, inner, outer, y0, top, door, sills));
        Add(new RoundWall(x, z, 0, 1.2, y0, top, 0, []));
        Add(new Spiral(x, z, 1.2, inner, y0, Storey, door, turns));
        double from = x + side * 4.5, to = wallX + side * 1.0;
        foreach (double y in sills)
        {
            if (y > 0) Box(Stuff.Paving, Math.Min(from, to), y - Slab, z - 1.3, Math.Max(from, to), y, z + 1.3);
            _lamps.Add(new Lamp(LampKind.Glow, new(x, y + 3.4, z - 3), 8, 2.4));
        }
        Box(Stuff.Planks, x - inner, top - 0.4, z - inner, x + inner, top, z + inner);
        Name("tower", y0, x - outer, z - outer, x + outer, z + outer, top - y0);
        _crowns.Add(new Crown(x, z, top, outer, 13, false));
    }

    /// <summary>The doorway of a <see cref="StairTower"/> in the wall it stands against.</summary>
    protected static Gap TowerDoor(double at) => new(at, Hole.Door, 2.6, 0, 3);

    /// <summary>A named room and its light.</summary>
    protected void Lit(string key, double floor, double x0, double z0, double x1, double z1, double height = Storey, bool chandelier = false)
    {
        Name(key, floor, x0, z0, x1, z1, height);
        double w = x1 - x0, d = z1 - z0;
        int nx = Math.Max(1, (int)Math.Round(w / 15)), nz = Math.Max(1, (int)Math.Round(d / 15));
        for (int i = 0; i < nx; i++)
            for (int k = 0; k < nz; k++)
            {
                double drop = Math.Max(1.6, height * 0.35), y = floor + height - Slab - drop;
                _lamps.Add(new Lamp(chandelier ? LampKind.Chandelier : LampKind.Glow, new(x0 + w * (i + 0.5) / nx, y, z0 + d * (k + 0.5) / nz), 9 + height * 0.5, 2.6 + height * 0.14, drop));
                if (chandelier) Hang(Stuff.Chandelier, x0 + w * (i + 0.5) / nx, y - 0.1, z0 + d * (k + 0.5) / nz, 2.4, 0.6);
            }
    }

    /// <summary>The throne on its steps against the north wall, and a carpet up to it.</summary>
    protected void ThroneAt(double x, double floor, double wall, double carpetTo)
    {
        Box(Stuff.Steps, x - 5.5, floor, wall, x + 5.5, floor + 0.35, wall + 4.9);
        Box(Stuff.Steps, x - 4, floor + 0.35, wall, x + 4, floor + 0.7, wall + 3.7);
        Put(Stuff.Throne, x, floor + 0.7, wall + 1.3, 1.7, 3, 1.4);
        _cloths.Add(new Cloth(new(x - 1.6, wall + 4.9, x + 1.6, carpetTo), floor, false));
        _cloths.Add(new Cloth(new(x - 3, wall + 0.3, x + 3, wall + 3.7), floor + 0.7, false));
    }

    /// <summary>Walls round the sides and the back. Nobody gets farther than they stand, even when they are gone.</summary>
    protected void Enclosure(double x, double north, double south, double height, double northHeight)
    {
        const double t = 1.2;
        Limits = new(-x, north, x, EdgeSouth);
        Box(Stuff.Stone, -x - t / 2, 0, north - t / 2, x + t / 2, northHeight, north + t / 2);
        foreach (double sx in new[] { -1.0, 1 }) Box(Stuff.Stone, sx * x - t / 2, 0, north + t / 2, sx * x + t / 2, height, south + t / 2);
        // The camp's palisade ends at 45
        if (x > 46) foreach (double sx in new[] { -1.0, 1 }) Box(Stuff.Stone, Math.Min(sx * 44.8, sx * (x - t / 2)), 0, south - t / 2, Math.Max(sx * 44.8, sx * (x - t / 2)), Math.Min(height, 5.5), south + t / 2);
    }

    /// <summary>Barrels of powder. Next to a wall they open it, for whoever thinks of it first.</summary>
    protected void Powder(double x, double floor, double z) => Put(Stuff.Powder, x, floor, z, 1, 1.2, 1);
    /// <summary>Something heavy in the air; its lower edge at <paramref name="y"/>.</summary>
    protected void Hang(Stuff m, double x, double y, double z, double wide, double high) => Put(m, x, y, z, wide, high, wide);
    /// <summary>Cloth over a stall: throws up whoever lands on it.</summary>
    protected void Awning(double x0, double z0, double x1, double z1, double y) => Box(Stuff.Awning, x0, y - 0.1, z0, x1, y, z1);

    /// <summary>A ladder whose head is at (<paramref name="x"/>, <paramref name="z"/>) and height <paramref name="top"/>; it climbs towards <paramref name="up"/>.</summary>
    protected void Ladder(double x, double z, double foot, double top, Climb up)
    {
        const double half = 0.7;
        // Any steeper and the edge at its head would stop people before they are up
        double run = (top - foot) / 1.25;
        Add(up switch
        {
            Climb.North => new Flight(x - half, z, x + half, z + run, foot, top, up, false, true),
            Climb.South => new Flight(x - half, z - run, x + half, z, foot, top, up, false, true),
            Climb.West => new Flight(x, z - half, x + run, z + half, foot, top, up, false, true),
            _ => new Flight(x - run, z - half, x, z + half, foot, top, up, false, true),
        });
    }

    /// <summary>The same places on the left and on the right, looking north.</summary>
    protected static Outpost Camping(Vec3 flag, params (double X, double Z)[] at) =>
        new(flag, at.SelectMany(p => new[] { p.X, -p.X }.Select(x => new SpawnPoint(new(x, flag.Y, p.Z), North))).ToArray());

    protected void Tree(double x, double z, double height = 7) => Put(Stuff.Trunk, x, 0, z, 0.7, height, 0.7);
    protected void Fire(double x, double z, double y = 0) => _lamps.Add(new Lamp(LampKind.Campfire, new(x, y, z)));
    protected void Torch(double x, double y, double z, double range = 10, double energy = 2.6) => _lamps.Add(new Lamp(LampKind.Torch, new(x, y, z), range, energy));
}
