namespace Artillery.Core;

/// <summary>
/// A desert kasbah: a wall with a gallery inside and a walk on top, a market among flat-roofed houses, and the emir's keep with the
/// throne upstairs. Bridges join the roofs from the wall to the keep, so there are two roads: the alleys and the roofs above them.
/// </summary>
public sealed class Kasbah : SiegeMap
{
    private const double Up = Storey, Roof = Storey * 2, X = 18, North_ = -38, Front = -6, Outer = 52, Inner = 46;

    public Kasbah() : base(SiegeMapId.Kasbah)
    {
        Throne = new(0, Up, -29);
        FrontZ = Front;
        MendTop = Roof;
        Heart = (new(-X, Up - 2, North_), new(X, Up + 3, Front));
        Keep();
        Curtain();
        Quarter();
        Camp(Outer);
        Dangerous();
        Outpost = Camping(new(0, 0, 25), (4, 26), (4, 31), (12, 27), (8, 36), (14, 37), (3, 36), (22, 36));
        Posts = new Vec3[]
        {
            new(0, 0, -14), new(0, 0, 10), new(-12, 0, 28), new(12, 0, 28), new(-37, Up, 29), new(37, Up, 27), new(-37, Up, 0), new(37, Up, -1), new(-37, Up, -27), new(37, Up, -29),
            new(-10, Up, 49), new(10, Up, 49), new(0, Up, -9), new(-15, Up, -30), new(15, Up, -30), new(6, Roof, -9), new(-6, 0, 48.5),
            new(-6, Up, -24), new(6, Up, -24), new(0, Up, -19),
        };
        Defence = new SpawnPoint[]
        {
            new(new(-8, 0, -30), South), new(new(8, 0, -30), South), new(new(0, 0, -27), South), new(new(-12, 0, -34), South), new(new(12, 0, -34), South), new(new(-8, Up, -20), South), new(new(8, Up, -20), South),
            new(new(0, Up, -14.5), South), new(new(-12, 0, -9.5), East), new(new(12, 0, -9.5), West), new(new(14, Roof, -30), South), new(new(-14, Roof, -30), South), new(new(-37, 0, -30), East), new(new(37, 0, -33), West),
            new(new(-32, 0, -2), East), new(new(32, 0, -4), West), new(new(-37, Up, 3), South), new(new(37, Up, 1), South), new(new(-24, 0, -14), South), new(new(24, 0, -14), South), new(new(-44, 0, 12), South), new(new(44, 0, 10), South),
        };
        Cannons = Guns(new(new(-1, Roof, -7.8), South, SiegeSide.Defence), new(new(11, Roof, -7.8), South, SiegeSide.Defence), new(new(-10, Up, 50.4), South, SiegeSide.Defence), new(new(10, Up, 50.4), South, SiegeSide.Defence));
    }

    private void Keep()
    {
        var house = new Rect(-X, North_, X, Front);
        var inside = Grown(house, -0.5);
        const double top = Up - Slab, top2 = Roof - Slab, line = -22, across = -12;
        Walls(house, 0, Up, 1, [], [Gate(0)], [Door(-30) with { Shut = true }], [Door(-30) with { Shut = true }]);
        Walls(house, Up, top2, 1, new double[] { -14, -7, 7, 14 }.Select(Window).ToArray(), new double[] { -15, -9.5, -4, 0, 4, 9.5, 15 }.Select(Window).ToArray(),
            [Door(-28) with { Shut = true }, Window(-34), Window(-19), Window(-9)], [Door(-29.5) with { Shut = true }, Window(-34.5), Window(-19), Window(-9)]);
        // Below: a passage, the guard, the treasury and a cistern
        Box(Stuff.Paving, inside.X0, -0.3, inside.Z0, inside.X1, 0.02, inside.Z1);
        Wall(true, line, inside.X0, inside.X1, 0, top, 0.8, Door(-10), Door(0), Door(10));
        foreach (double sx in new[] { -1.0, 1 }) Wall(false, sx * 6, line + 0.4, inside.Z1, 0, top, 0.8, Door(-11));
        Lit("passage", 0, -6, line, 6, Front);
        Lit("guard", 0, -X, line, -6, Front);
        Lit("treasury", 0, 6, line, X, Front);
        Lit("cistern", 0, -X, North_, X, line);
        foreach (double x in new[] { -12.0, -4, 4, 12 }) Put(Stuff.Column, x, 0, -27, 1.2, top, 1.2);
        foreach (double x in new[] { -8.0, 8 }) Put(Stuff.Column, x, 0, -33, 1.2, top, 1.2);
        Add(new RoundWall(0, -33, 2.4, 3, 0, 0.75, 0, []));
        Put(Stuff.Rack, -9, 0, -7.2, 5, 2.2, 1); Put(Stuff.Table, -10, 0, -16, 2.2, 1, 2.2);
        foreach (var (x, z, h) in new[] { (10.0, -8.0, 1.4), (11.6, -8.0, 2.6), (10.0, -17.0, 1.4), (8.0, -20.5, 1.3) }) Put(Stuff.Crate, x, 0, z, 1.5, h, 1.5);
        foreach (double z in new[] { -18.0, -9.5 }) foreach (double x in new[] { -4.6, 4.6 }) Put(Stuff.Barrel, x, 0, z, 1.2, 1.5, 1.2);
        foreach (double sx in new[] { -1.0, 1 }) Add(new Flight(Math.Min(sx * 14.3, sx * 17.5), -21.3, Math.Max(sx * 14.3, sx * 17.5), -12.8, 0, Up, Climb.North, true));

        // Above: the throne hall between two galleries, and an antechamber
        Rect west = new(-17.5, -21.3, -14.3, -12.8), east = new(14.3, -21.3, 17.5, -12.8), stair = new(-14, -9.6, -5.5, -6.6);
        Floor(Stuff.Paving, Up, inside, west, east);
        foreach (double sx in new[] { -1.0, 1 }) Wall(false, sx * 11, inside.Z0, across - 0.4, Up, top2, 0.8, Door(-32), Door(-17));
        Wall(true, across, inside.X0, inside.X1, Up, top2, 0.8, Door(-14.2), new Gap(0, Hole.Gate, 5, 0, 4), Door(14.2));
        Lit("hall", Up, -11, North_, 11, across, chandelier: true);
        Lit("harem", Up, -X, North_, -11, across);
        Lit("study", Up, 11, North_, X, across);
        Lit("antechamber", Up, -X, across, X, Front);
        foreach (double sx in new[] { -1.0, 1 })
        {
            RailZ(sx * 14.2, -21.3, -12.8, Up); RailX(-12.75, Math.Min(sx * 14.3, sx * 17.5), Math.Max(sx * 14.3, sx * 17.5), Up);
            foreach (double z in new[] { -33.0, -25, -16 }) Put(Stuff.Column, sx * 7.5, Up, z, 1, top2 - Up, 1);
            Put(Stuff.Bench, sx * 9.8, Up, -25, 0.7, 0.5, 5);
        }
        ThroneAt(0, Up, North_ + 0.5, across - 0.6);
        Put(Stuff.Bed, -14.4, Up, -36, 3.4, 0.8, 2); Put(Stuff.Shelf, 14.4, Up, -36.8, 5, 3, 0.9); Put(Stuff.Table, 13.4, Up, -26, 1.6, 1, 3);
        Add(new Flight(-14, -9.6, -5.5, -6.6, Up, Roof, Climb.West, true));

        Floor(Stuff.Paving, Roof, Grown(house, 0.5), stair);
        Name("roof", Roof, -X, North_, X, Front, 20);
        Rect around = Grown(house, 0.2);
        Parapet(true, around.Z0, around.X0 - 0.3, around.X1 + 0.3, Roof); Parapet(true, around.Z1, around.X0 - 0.3, around.X1 + 0.3, Roof);
        Parapet(false, around.X0, around.Z0 + 0.3, around.Z1 - 0.3, Roof); Parapet(false, around.X1, around.Z0 + 0.3, around.Z1 - 0.3, Roof);
        RailX(-9.7, -14, -5.4, Roof); RailZ(-5.4, -9.7, -6.6, Roof);
        Box(Stuff.Stone, -7.5, Roof, -31, 7.5, Roof + 2.4, -16);
        _crowns.Add(new Crown(0, -23.5, Roof + 2.4, 6.8, 7, true));
        Put(Stuff.Crate, 12, Roof, -20, 1.5, 1.3, 1.5); Put(Stuff.Crate, -12, Roof, -16, 1.5, 1.3, 1.5);
        foreach (double sx in new[] { -1.0, 1 })
            foreach (double z in new[] { North_ - 1.6, Front + 1.6 })
            {
                Add(new RoundWall(sx * 20, z, 0, 2.6, 0, Roof + 4, 0, []));
                _crowns.Add(new Crown(sx * 20, z, Roof + 4, 2.6, 2.9, true));
            }
    }

    private void Curtain()
    {
        const double end = 51.4;
        Enclosure(52, -42, Outer, 7, 7);
        Wall(true, Outer, -end, end, 0, Up - Slab, 1.2, Door(-34) with { Shut = true }, Gate(0), Door(34) with { Shut = true });
        Wall(true, Inner, -end, end, 0, Up - Slab, 0.8, Door(-41), Door(-17), new Gap(0, Hole.Gate, 5, 0, 3.8), Door(17), Door(41));
        Floor(Stuff.Paving, Up, new(-end, Inner - 0.4, end, Outer + 0.6));
        foreach (double x in new[] { -28.0, -9, 9, 28 }) Put(Stuff.Column, x, 0, 49, 1, Up - Slab, 1);
        foreach (double x in new[] { -24.0, 22 }) Put(Stuff.Crate, x, 0, 50.4, 1.5, 1.3, 1.5);
        Lit("casemate", 0, -end, Inner, end, Outer);
        Name("wallwalk", Up, -end, Inner - 0.4, end, Outer + 0.6);
        Edge(true, Outer + 0.3, -end, end, Up, true, (-22.9, -21.1), (21.1, 22.9));
        Edge(true, Inner - 0.25, -end, end, Up, false, (-41.5, -38.5), (-21.5, -18.5), (18.5, 21.5), (36.5, 39.5));
        foreach (double sx in new[] { -1.0, 1 })
        {
            double a = Math.Min(sx * 30, sx * 21.5), b = Math.Max(sx * 30, sx * 21.5);
            Add(new Flight(a, 42.5, b, 45.5, 0, Up, sx < 0 ? Climb.East : Climb.West, true));
            Box(Stuff.Paving, Math.Min(sx * 21.5, sx * 18.5), Up - Slab, 42.5, Math.Max(sx * 21.5, sx * 18.5), Up, Inner - 0.4);
            RailX(42.6, Math.Min(sx * 21.5, sx * 18.5), Math.Max(sx * 21.5, sx * 18.5), Up); RailZ(sx * 18.6, 42.6, Inner - 0.4, Up);
            foreach (double x in new[] { 5.0, 48 }) Add(new RoundWall(sx * x, Outer + 1.4, 0, 2, 0, Up + 4.5, 0, []));
            foreach (double x in new[] { 5.0, 48 }) _crowns.Add(new Crown(sx * x, Outer + 1.4, Up + 4.5, 2, 2.3, true));
        }
    }

    /// <summary>A house of one storey with a roof to walk on, and stairs up to it.</summary>
    private void House(string key, Rect r, Gap[] north, Gap[] south, Gap[] west, Gap[] east)
    {
        Walls(r, 0, Up - Slab, 0.8, north, south, west, east);
        Box(Stuff.Paving, r.X0, -0.3, r.Z0, r.X1, 0.02, r.Z1);
        double x = (r.X0 + r.X1) / 2, side = Math.Sign(x), low = x + side * -2.5, high = x + side * 6, z = r.Z1 - 3.4;
        // Along the south wall, up and away from the market
        var stair = new Rect(Math.Min(low, high), z, Math.Max(low, high), z + 3);
        Add(new Flight(stair.X0, stair.Z0, stair.X1, stair.Z1, 0, Up, side < 0 ? Climb.West : Climb.East, true));
        Floor(Stuff.Planks, Up, Grown(r, 0.4), stair);
        Lit(key, 0, r.X0, r.Z0, r.X1, r.Z1);
        Name("terrace", Up, r.X0, r.Z0, r.X1, r.Z1, 6);
        RailX(z - 0.1, stair.X0, stair.X1, Up); RailZ(low, z, z + 3, Up);
    }

    /// <summary>A stall's awning and the crates by which one gets on it: the quick way up to the roofs.</summary>
    private void Bouncy(double sx, double x, double z)
    {
        Awning(sx * x - 2.8, z - 3.2, sx * x + 2.8, z + 1.4, 2.9);
        Put(Stuff.Crate, sx * (x - 3.6), 0, z - 1, 1.4, 1.95, 1.4); Put(Stuff.Crate, sx * (x - 3.6), 0, z + 0.4, 1.4, 1, 1.4);
    }

    private void Dangerous()
    {
        foreach (double sx in new[] { -1.0, 1 })
        {
            Ladder(sx * 22, Outer + 0.6, 0, Up, Climb.North);
            Powder(sx * 14, 0, 53.2); Powder(sx * 16, 0, 50.7); Powder(sx * 9, 0, -4.8); Powder(sx * 25.5, 0, 12); Powder(sx * 26.8, 0, 35.5);
        }
        Powder(16, 0, -8); Powder(-13, Up, -9); Powder(0, 0, 44.8);
    }

    private void Quarter()
    {
        Name("market", 0, -28, Front, 28, Inner);
        void Bridge(bool alongZ, Rect r)
        {
            Box(Stuff.Planks, r.X0, Up - Slab, r.Z0, r.X1, Up, r.Z1);
            if (alongZ) { RailZ(r.X0 + 0.12, r.Z0, r.Z1, Up); RailZ(r.X1 - 0.12, r.Z0, r.Z1, Up); }
            else { RailX(r.Z0 + 0.12, r.X0, r.X1, Up); RailX(r.Z1 - 0.12, r.X0, r.X1, Up); }
        }
        // West side, then the east one, which lies a little farther north
        foreach (double sx in new[] { -1.0, 1 })
        {
            double d = sx < 0 ? 0 : -2, a = Math.Min(sx * 28, sx * 46), b = Math.Max(sx * 28, sx * 46), mid = sx * 37;
            Rect one = new(a, 22 + d, b, 36 + d), two = new(a, -6 + d, b, 8 + d), three = new(a, -34 + d, b, -20 + d);
            Gap[] West_(double at) => sx < 0 ? [] : [Door(at)];
            Gap[] East_(double at) => sx < 0 ? [Door(at)] : [];
            House(sx < 0 ? "bakery" : "smithy", one, [Door(mid)], [], West_(26 + d), East_(26 + d));
            House(sx < 0 ? "weavers" : "stores", two, [Door(mid)], [], West_(-2 + d), East_(-2 + d));
            House(sx < 0 ? "stable" : "caravan", three, [], [Door(sx * 32)], West_(-30 + d), East_(-30 + d));
            double p = sx * 39, q = sx * 33;
            Bridge(true, new(sx * 40 - 1.5 + (sx > 0 ? -2 : 0), one.Z1 + 0.4, sx * 40 + 1.5 + (sx > 0 ? -2 : 0), Inner - 0.4));
            Bridge(true, new(p - 1.5, two.Z1 + 0.4, p + 1.5, one.Z0 - 0.4));
            Bridge(true, new(q - 1.5, three.Z1 + 0.4, q + 1.5, two.Z0 - 0.4));
            double z = sx < 0 ? -28 : -29.5;
            Bridge(false, new(Math.Min(sx * 18.5, sx * 27.6), z - 1.5, Math.Max(sx * 18.5, sx * 27.6), z + 1.5));
            double wall = sx * 40 + (sx > 0 ? -2 : 0);
            foreach (var (r, south, north, inner) in new[] { (one, (wall - 1.5, wall + 1.5), ((double, double)?)(p - 1.5, p + 1.5), ((double, double)?)null), (two, (p - 1.5, p + 1.5), (q - 1.5, q + 1.5), null), (three, (q - 1.5, q + 1.5), null, (z - 1.5, z + 1.5)) })
            {
                Edge(true, r.Z1 + 0.25, r.X0 - 0.4, r.X1 + 0.4, Up, false, south);
                Edge(true, r.Z0 - 0.25, r.X0 - 0.4, r.X1 + 0.4, Up, false, north is { } nn ? [nn] : []);
                double outside = sx < 0 ? r.X0 - 0.25 : r.X1 + 0.25, market = sx < 0 ? r.X1 + 0.25 : r.X0 - 0.25;
                Edge(false, outside, r.Z0 - 0.1, r.Z1 + 0.1, Up, false);
                Edge(false, market, r.Z0 - 0.1, r.Z1 + 0.1, Up, false, inner is { } i ? [i] : []);
                Put(Stuff.Crate, r.X0 + 3, Up, r.Z0 + 4, 1.5, 1.3, 1.5); Put(Stuff.Barrel, r.X1 - 3, Up, r.Z0 + 3, 1.3, 1.5, 1.3);
            }
            Put(Stuff.Hearth, sx * 43, 0, one.Z0 + 1.6, 3, 3, 1.6); Put(Stuff.Table, sx * 34, 0, one.Z0 + 6, 3.4, 1, 1.4);
            Put(Stuff.Table, sx * 41, 0, two.Z0 + 5, 1.6, 1, 4); Put(Stuff.Crate, sx * 44.5, 0, two.Z0 + 2, 1.5, 1.4, 1.5); Put(Stuff.Rack, sx * 32, 0, two.Z0 + 1.2, 4, 2, 0.8);
            Put(Stuff.Crate, sx * 44, 0, three.Z0 + 2, 1.6, 2.6, 1.6); Put(Stuff.Barrel, sx * 41, 0, three.Z0 + 1.6, 1.4, 1.6, 1.4); Put(Stuff.Counter, sx * 36, 0, three.Z0 + 5, 4, 1, 1.2);
            // The market
            foreach (var (x, z2) in new[] { (23.0, 32.0), (9.0, 22.0), (23.0, 6.0) })
            {
                Put(Stuff.Counter, sx * x, 0, z2, 4.5, 1, 1.3);
                Put(Stuff.Crate, sx * (x + 1), 0, z2 - 2.2, 1.4, 1.2, 1.4);
                Bouncy(sx, x, z2);
            }
            Tree(sx * 5.5, 14, 8); Tree(sx * 23, 24, 9); Tree(sx * 11, 38, 8); Tree(sx * 24, 2, 9); Tree(sx * 49, 14, 8);
            Put(Stuff.Sandbags, sx * 7, 0, 40, 4, 1.2, 0.9); Put(Stuff.Sandbags, sx * 5, 0, 2, 4, 1.2, 0.9);
            Fire(sx * 5, -2); Fire(sx * 14, 41); Fire(sx * 26, 19);
        }
        Add(new RoundWall(0, 20, 2.2, 2.8, 0, 0.75, 0, []));
        Fire(-30, 96); Fire(12, 96);
    }
}
