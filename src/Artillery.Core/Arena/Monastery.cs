namespace Artillery.Core;

/// <summary>
/// A monastery round an open cloister: the abbey church with the throne in the north, two long wings, and a gatehouse with cannons on
/// its roof in the south. Whoever breaks in fights along the arcades and has two storeys of windows above them.
/// </summary>
public sealed class Monastery : SiegeMap
{
    private const double Up = Storey, Roof = Storey * 2, X = 34, Z = 38, In = 16, Church = -12, Gatehouse = 26;

    public Monastery() : base(SiegeMapId.Monastery)
    {
        Throne = new(0, 0, -29.5);
        FrontZ = Z;
        MendTop = Roof;
        Heart = (new(-X, -1, -Z), new(X, 4, Z - 8));
        Shell();
        Ground();
        Upper();
        Top();
        Precinct();
        Camp(56);
        Dangerous();
        Outpost = Camping(new(0, 0, 11.5), (4, 12), (4, 18.5), (14, 12), (14, 18), (9.5, 12), (10, 19), (14, 6));
        Posts = new Vec3[]
        {
            new(0, 0, 32), new(-14, 0, 6), new(14, 0, 6), new(0, 0, -9), new(-25, 0, 2), new(25, 0, 4), new(-14, Up, 8), new(14, Up, 8), new(0, Up, 24),
            new(-10, Up, 35), new(10, Up, 35), new(-29, Up, 34), new(29, Up, 34), new(0, Up, -14.5), new(-7, Roof, 35), new(7, Roof, 35),
            new(-6, 0, -26), new(6, 0, -26), new(0, 0, -22),
        };
        Defence = new SpawnPoint[]
        {
            new(new(-6, 0, -24), South), new(new(6, 0, -24), South), new(new(-11, 0, -18), South), new(new(11, 0, -18), South), new(new(-7, Up, -14), North), new(new(7, Up, -14), North), new(new(-22, 0, -24), South), new(new(-28, 0, -18), East), new(new(22, 0, -26), South), new(new(28, 0, -19), West),
            new(new(-20, 0, 0), East), new(new(-25, 0, 4), East), new(new(20, 0, -2), West), new(new(29, 0, -4), West), new(new(-20, Up, -20), South), new(new(-29, Up, -14), East),
            new(new(20, Up, -22), South), new(new(29, Up, -10), West), new(new(-24, Up, 3), East), new(new(20, Up, 4), West), new(new(-20, Up, 30), South), new(new(20, Up, 30), South),
            new(new(-22, 0, 22), South), new(new(22, 0, 24), South), new(new(-5, 0, 0), South), new(new(5, 0, 0), South), new(new(6, Up, 34), South),
        };
        Cannons = Guns(new(new(-8, Roof, 36.4), South, SiegeSide.Defence), new(new(8, Roof, 36.4), South, SiegeSide.Defence), new(new(-13, 0, 44), South, SiegeSide.Defence), new(new(13, 0, 44), South, SiegeSide.Defence));
    }

    private static readonly Rect House = new(-X, -Z, X, Z), Inside = new(-X + 0.5, -Z + 0.5, X - 0.5, Z - 0.5);

    private void Shell()
    {
        double[] lights = { -30, -25, -20, 20, 25, 30 };
        Walls(House, 0, Up, 1, [], [Gate(0)],
            [Door(-20) with { Shut = true }, Door(16) with { Shut = true }], [Door(-20) with { Shut = true }, Door(6) with { Shut = true }]);
        var nave = new[] { new Gap(-9, Hole.Window, 2.4, 0.8, 3.6), new Gap(0, Hole.Window, 3.2, 1.6, 3), new Gap(9, Hole.Window, 2.4, 0.8, 3.6) };
        double[] side = { -33, -27, -20, -13, -4, 3, 9, 19, 25, 31 };
        Walls(House, Up, Roof - Slab, 1, lights.Select(Window).Concat(nave).ToArray(), lights.Concat(new double[] { -11, -5, 0, 5, 11 }).Select(Window).ToArray(),
            side.Select(Window).ToArray(), side.Select(Window).ToArray());
    }

    private void Ground()
    {
        const double y = 0, top = Up - Slab, n = -Z + 0.5, s = Z - 0.5;
        Box(Stuff.Paving, Inside.X0, -0.3, Inside.Z0, Inside.X1, 0.02, Inside.Z1);
        Wall(false, -In, n, s, y, top, 0.8, Door(-26), Door(-4), Door(19), Door(32));
        Wall(false, In, n, s, y, top, 0.8, Door(-22), Door(2), Door(18), Door(32));
        Wall(true, Church, -In + 0.4, In - 0.4, y, top, 0.8, Door(-10), new Gap(0, Hole.Gate, 5, 0, 4), Door(10));
        Wall(true, Gatehouse, -In + 0.4, In - 0.4, y, top, 0.8, new Gap(0, Hole.Gate, 5, 0, 4));
        foreach (var (line, a, b) in new[] { (-14.0, -X + 0.5, -In - 0.4), (10, -X + 0.5, -In - 0.4), (-14, In + 0.4, X - 0.5), (12, In + 0.4, X - 0.5) })
            Wall(true, line, a, b, y, top, 0.8, Door((a + b) / 2));
        Lit("church", y, -In, -Z, In, Church, Roof, chandelier: true);
        Name("cloister", y, -In, Church, In, Gatehouse);
        Lit("gatehouse", y, -In, Gatehouse, In, Z);
        Lit("scriptorium", y, -X, -Z, -In, -14);
        Lit("refectory", y, -X, -14, -In, 10);
        Lit("kitchen", y, -X, 10, -In, Z);
        Lit("chapter", y, In, -Z, X, -14);
        Lit("infirmary", y, In, -14, X, 12);
        Lit("stores", y, In, 12, X, Z);

        // Stairs at both ends of each wing
        Add(new Flight(-33.5, 26, -30.4, 34.5, y, Up, Climb.North, true));
        Add(new Flight(-33.5, -35, -30.4, -26.5, y, Up, Climb.South, true));
        Add(new Flight(30.4, 22, 33.5, 30.5, y, Up, Climb.North, true));
        Add(new Flight(30.4, -35, 33.5, -26.5, y, Up, Climb.South, true));

        // The church
        ThroneAt(0, y + 0.02, -Z + 0.5, Church - 0.6);
        foreach (double x in new[] { -9.0, 9 })
            foreach (double z in new[] { -34.2, -27, -21 }) Put(Stuff.Column, x, y, z, 1.3, Roof - Slab, 1.3);
        foreach (double x in new[] { -5.2, 5.2 })
            foreach (double z in new[] { -22.0, -19.5, -17 }) Put(Stuff.Bench, x, y, z, 4.6, 0.95, 0.7);
        foreach (double x in new[] { -13.5, 13.5 }) Put(Stuff.Tomb, x, y, -31, 1.3, 1.1, 2.6);
        // The cloister: an arcade round a garden
        foreach (double x in new[] { -12.0, 12 })
            for (double z = -8; z <= 22.1; z += 5) Put(Stuff.Column, x, y, z, 0.9, top, 0.9);
        foreach (double z in new[] { -8.0, 22 })
            foreach (double x in new[] { -7.2, -2.6, 2.6, 7.2 }) Put(Stuff.Column, x, y, z, 0.9, top, 0.9);
        foreach (double x in new[] { -12.0, 12 })
            foreach (double z in new[] { -5.5, 4.5, 9.5, 19.5 }) RailZ(x, z - 1.7, z + 1.7, y);
        Add(new RoundWall(0, 7, 1.7, 2.3, 0, 0.75, 0, []));
        Add(new RoundWall(0, 7, 0, 0.4, 0, 2.4, 0, []));
        foreach (double x in new[] { -6.5, 6.5 })
            foreach (double z in new[] { -2.5, 15.5 }) Put(Stuff.Hedge, x, 0, z, 6, 1.4, 1.3);
        Tree(-7, 7, 6); Tree(7, 7, 6);
        // Wings
        Put(Stuff.Table, -25, y, -30, 5, 1, 1.4); Put(Stuff.Table, -25, y, -24, 5, 1, 1.4);
        Put(Stuff.Shelf, -20, y, -36.8, 6, 3, 0.9); Put(Stuff.Shelf, -22, y, -18.5, 6, 3, 0.9);
        Put(Stuff.Table, -28.5, y, -2, 1.6, 1, 14); Put(Stuff.Table, -21.5, y, -4, 1.6, 1, 8);
        foreach (double x in new[] { -30.0, -27 }) Put(Stuff.Bench, x, y, -2, 0.55, 0.5, 13);
        Put(Stuff.Hearth, -25, y, 36.4, 4, 3.4, 1.8);
        Put(Stuff.Counter, -23, y, 24, 5, 1, 1.4); Put(Stuff.Counter, -23, y, 29, 5, 1, 1.4);
        foreach (double z in new[] { 12.0, 13.8 }) Put(Stuff.Barrel, -18, y, z, 1.4, 1.6, 1.4);
        Put(Stuff.Table, 25, y, -29, 5, 1, 2.4); foreach (double z in new[] { -31.0, -27 }) Put(Stuff.Bench, 25, y, z, 5, 0.5, 0.55);
        foreach (double z in new[] { -10.0, -6, -2, 10 }) Put(Stuff.Bed, 32.2, y, z, 2.6, 0.8, 1.4);
        foreach (double z in new[] { -8.0, 6, 9 }) Put(Stuff.Bed, 19, y, z, 2.6, 0.8, 1.4);
        foreach (var (x, z, h) in new[] { (20.0, 36.0, 1.4), (21.7, 36.0, 2.7), (25.0, 25.0, 1.4), (25.0, 26.6, 2.6), (22.0, 22.0, 1.3), (27.5, 34.0, 1.5), (18.0, 14.0, 1.4) }) Put(Stuff.Crate, x, y, z, 1.5, h, 1.5);
        // The gate passage
        foreach (double x in new[] { -7.0, 7 }) Put(Stuff.Column, x, y, 32, 1.3, top, 1.3);
        Put(Stuff.Crate, -12, y, 36, 1.5, 1.3, 1.5); Put(Stuff.Sandbags, 6, y, 28.5, 4, 1.2, 0.9); Put(Stuff.Sandbags, -6, y, 28.5, 4, 1.2, 0.9);
    }

    private void Upper()
    {
        const double y = Up, top = Roof - Slab, n = -Z + 0.5, s = Z - 0.5;
        Floor(Stuff.Planks, y, Inside, new Rect(-In + 0.4, n, In - 0.4, -16.5), new Rect(-12, -8, 12, 22), new Rect(-33.5, 26, -30.4, 34.5), new Rect(-33.5, -35, -30.4, -26.5),
            new Rect(30.4, 22, 33.5, 30.5), new Rect(30.4, -35, 33.5, -26.5));
        Wall(false, -In, n, s, y, top, 0.8, Window(-24), Window(-33), Door(-14.4), Door(1), Door(23.9), Door(33));
        Wall(false, In, n, s, y, top, 0.8, Window(-24), Window(-33), Door(-14.4), Door(1), Door(23.9), Door(33));
        Wall(true, Church, -In + 0.4, In - 0.4, y, top, 0.8, Door(-6), Door(6));
        Wall(true, Gatehouse, -In + 0.4, In - 0.4, y, top, 0.8, Door(8), Window(-8), Window(0));
        foreach (var (line, a, b) in new[] { (-9.0, -X + 0.5, -In - 0.4), (14, -X + 0.5, -In - 0.4), (-7, In + 0.4, X - 0.5), (13, In + 0.4, X - 0.5) })
            Wall(true, line, a, b, y, top, 0.8, Door((a + b) / 2));
        Name("loft", y, -In, -16.5, In, Church);
        Name("arcade", y, -In, Church, In, Gatehouse);
        Lit("chamber", y, -In, Gatehouse, In, Z);
        Lit("library", y, -X, -Z, -In, -9);
        Lit("dormitory", y, -X, -9, -In, 14);
        Lit("cells", y, -X, 14, -In, Z);
        Lit("vestry", y, In, -Z, X, -7);
        Lit("guests", y, In, -7, X, 13);
        Lit("abbot", y, In, 13, X, Z);
        RailX(-16.4, -In + 0.4, In - 0.4, y);
        Edge(false, -12, -8, 22, y, false, (3.1, 4.9)); Edge(false, 12, -8, 22, y, false, (9.1, 10.9));
        foreach (double z in new[] { -8.0, 22 }) RailX(z, -12, 12, y);
        foreach (double sx in new[] { -1.0, 1 })
        {
            double south = sx < 0 ? 26 : 22;
            RailZ(sx * 30.3, south, south + 8.5, y); RailX(south + 8.6, Math.Min(sx * 30.4, sx * 33.5), Math.Max(sx * 30.4, sx * 33.5), y);
            RailZ(sx * 30.3, -35, -26.5, y); RailX(-35.1, Math.Min(sx * 30.4, sx * 33.5), Math.Max(sx * 30.4, sx * 33.5), y);
        }
        Add(new Flight(-13, 27, -4.5, 30, y, Roof, Climb.West, true));
        foreach (double z in new[] { -22.5, -17.5 }) Put(Stuff.Shelf, -24, y, z, 9, 3, 0.9);
        Put(Stuff.Table, -22, y, -31, 4, 1, 1.6);
        foreach (double z in new[] { -6.5, -3, 0.5, 4, 7.5, 11 }) { Put(Stuff.Bed, -32.2, y, z, 2.6, 0.8, 1.4); if (Math.Abs(z - 1) > 2) Put(Stuff.Bed, -18.8, y, z, 2.6, 0.8, 1.4); }
        foreach (double z in new[] { 19.0, 28.0 }) Put(Stuff.DarkStone, -21.5, y, z, 6, 3.2, 0.6);
        Put(Stuff.Rack, 20.5, y, -36.4, 6, 2.2, 1); Put(Stuff.Table, 24, y, -20, 1.8, 1, 6);
        Put(Stuff.Bed, 32, y, 3, 3, 0.9, 1.6); Put(Stuff.Table, 25, y, 4, 2.4, 1, 2.4);
        Put(Stuff.Shelf, 22, y, 36.6, 7, 3, 0.9); Put(Stuff.Table, 23, y, 28, 3.6, 1, 1.8); Put(Stuff.Hearth, 25, y, 14.6, 3.4, 3.2, 1.6);
        Put(Stuff.Crate, 13.5, y, 28, 1.5, 1.3, 1.5); Put(Stuff.Rack, 4, y, 36.6, 5, 2.2, 1);
    }

    private void Top()
    {
        const double y = Roof;
        Floor(Stuff.Paving, y, Grown(House, 0.5), new Rect(-In + 0.4, Church + 0.4, In - 0.4, Gatehouse - 0.4), new Rect(-13, 27, -4.5, 30));
        Name("roof", y, -In, Gatehouse, In, Z + 0.5, 20);
        Attic(new(-X - 0.5, -Z - 0.5, -In + 0.4, Z + 0.5), y, 8, false, true);
        Attic(new(In - 0.4, -Z - 0.5, X + 0.5, Z + 0.5), y, 8, false, true);
        Attic(new(-In + 0.4, -Z - 0.5, In - 0.4, Church + 0.5), y, 11, false, true);
        Parapet(true, Z + 0.2, -In + 0.4, In - 0.4, y);
        RailX(Gatehouse - 0.2, -In + 0.4, In - 0.4, y);
        RailX(30.1, -13, -4.4, y); RailX(26.9, -13, -4.4, y); RailZ(-4.4, 27, 30, y);
        Put(Stuff.Crate, 0, y, 30, 1.5, 1.3, 1.5); Put(Stuff.Sandbags, 0, y, 35.5, 3, 1.2, 0.9);
        // The bell tower over the church, and two turrets at the gate
        Add(new RoundWall(0, -15.5, 0, 3, y + 2.4, y + 17, 0, []));
        _crowns.Add(new Crown(0, -15.5, y + 17, 3, 8, false));
        foreach (double x in new[] { -5.2, 5.2 })
        {
            Add(new RoundWall(x, Z + 1, 0, 1.6, 0, Roof + 3, 0, []));
            _crowns.Add(new Crown(x, Z + 1, Roof + 3, 1.6, 4.5, false));
        }
    }

    private void Dangerous()
    {
        // The great bell has come down from its tower to be mended, and hangs before the throne
        Hang(Stuff.Bell, 0, 6.2, -24, 2.4, 2.4);
        Ladder(-12, 4, 0, Up, Climb.West); Ladder(12, 10, 0, Up, Climb.East);
        foreach (double sx in new[] { -1.0, 1 }) { Powder(sx * 11.5, 0, 39.3); Powder(sx * 10, 0, 57.3); Powder(sx * 37, 0, -17.5); }
        Powder(26, 0, 31); Powder(27.1, 0, 31); Powder(-31, 0, 12); Powder(-24, Up, 36); Powder(22, Up, 20);
    }

    private void Precinct()
    {
        Enclosure(60, -42, 56, 5, 5);
        Wall(true, 56, -44.8, 44.8, 0, 4.5, 1.2, Gate(-22), Gate(22));
        Name("garden", 0, -60, -42, 60, 56, 4);
        foreach (double sx in new[] { -1.0, 1 })
        {
            Put(Stuff.Hedge, sx * 47, 0, -26, 1.4, 1.5, 14); Put(Stuff.Hedge, sx * 52, 0, 4, 10, 1.5, 1.4); Put(Stuff.Hedge, sx * 46, 0, 20, 1.4, 1.5, 12);
            Put(Stuff.Hedge, sx * 33, 0, 47, 14, 1.5, 1.4);
            Tree(sx * 41, -8); Tree(sx * 54, -14, 8); Tree(sx * 55, 34, 8); Tree(sx * 41, 34);
            Put(Stuff.Crate, sx * 37, 0, 10, 1.6, 1.4, 1.6); Put(Stuff.Crate, sx * 4.5, 0, 49, 1.6, 1.4, 1.6);
            Fire(sx * 9, 40.5); Fire(sx * 22, 51);
        }
        // The graveyard and the herb garden
        foreach (double x in new[] { 45.0, 49, 53 }) foreach (double z in new[] { 10.0, 15, 20, 25 }) if (x > 47 || z > 27) Put(Stuff.Tomb, x + 2, 0, z, 1, 0.9, 2);
        foreach (double z in new[] { 12.0, 17, 22, 27 }) Put(Stuff.Hedge, -53, 0, z, 7, 0.9, 1.6);
        Fire(-30, 96); Fire(12, 96);
    }
}
