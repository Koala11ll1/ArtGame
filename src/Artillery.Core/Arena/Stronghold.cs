namespace Artillery.Core;

/// <summary>
/// A mountain stronghold on three levels: a lower ward behind the outer wall, a middle ward on a terrace with a casemate inside it, and
/// the keep with the throne on the rock above. The besiegers climb all the way, by the front stairs, the side stairs or through the casemate.
/// </summary>
public sealed class Stronghold : SiegeMap
{
    private const double Middle = Storey, High = Storey * 2, Up = Storey * 3, Roof = Storey * 4;
    private const double Side = 52, Terrace = 18, Rock = -8, RockX = 34, X = 16, Back = -40, Front = -14, Outer = 52, TowerX = X + 5.5;

    public Stronghold() : base(SiegeMapId.Stronghold)
    {
        Throne = new(0, High, -31.5);
        FrontZ = Front;
        MendTop = Roof;
        MendSouth = Terrace;
        Heart = (new(-X, High - 2, Back), new(X, High + 3, Front));
        Terraces();
        MiddleWard();
        Keep();
        LowerWard();
        Camp(Outer);
        Dangerous();
        Outpost = Camping(new(0, Middle, 5.5), (4, 5), (4, 13), (13.5, 3), (13.5, 9), (16, 13), (24, 3), (24, 9));
        Posts = new Vec3[]
        {
            new(0, High, -11), new(-20, High, -11), new(20, High, -11), new(-28, High, -30), new(28, High, -30), new(-12, Up, -17), new(12, Up, -17), new(0, Up, -20),
            new(-20, Middle, 13), new(20, Middle, 13), new(0, Middle, 14), new(-30, Middle, 10), new(30, Middle, 10), new(-6, 0, 10), new(6, 0, 10), new(-5, Roof, -17), new(5, Roof, -17),
            new(-5, High, -27), new(5, High, -27), new(0, High, -24),
        };
        Defence = new SpawnPoint[]
        {
            new(new(-5, High, -20), South), new(new(5, High, -20), South), new(new(-12, High, -30), South), new(new(12, High, -30), South), new(new(-12, Up, -34), South), new(new(12, Up, -34), South),
            new(new(-5, Up, -32), South), new(new(3, Up, -18), South), new(new(-10, Roof, -34), South), new(new(10, Roof, -34), South), new(new(-29, High, -14), South), new(new(29, High, -14), South),
            new(new(-31, High, -38), South), new(new(31, High, -38), South), new(new(-44, Middle, -10), South), new(new(44, Middle, -10), South), new(new(-41, Middle, 4), East), new(new(41, Middle, 4), West),
            new(new(-5, 0, 4), South), new(new(5, 0, 4), South), new(new(-25, Middle, -4), South), new(new(25, Middle, -4), South),
        };
        Cannons = Guns(new(new(-10, Roof, Front - 1.6), South, SiegeSide.Defence), new(new(10, Roof, Front - 1.6), South, SiegeSide.Defence),
            new(new(-9.5, Middle, Terrace - 2.4), South, SiegeSide.Defence), new(new(9.5, Middle, Terrace - 2.4), South, SiegeSide.Defence));
    }

    private void Terraces()
    {
        // The rock the wards stand on; the casemate is a hollow in the lower one
        const double cave = 13, back = -5;
        foreach (double sx in new[] { -1.0, 1 }) Box(Stuff.DarkStone, Math.Min(sx * cave, sx * Side), 0, -42, Math.Max(sx * cave, sx * Side), Middle, Terrace, strength: 0);
        Box(Stuff.DarkStone, -cave, 0, -42, cave, Middle, back, strength: 0);
        Rect west = new(-11, 1, -8, 9.5), east = new(8, 1, 11, 9.5);
        Floor(Stuff.Paving, Middle, new(-cave, back, cave, Terrace), west, east);
        Box(Stuff.Paving, -cave, -0.3, back, cave, 0.02, Terrace - 1);
        Wall(true, Terrace - 0.5, -cave, cave, 0, Middle - Slab, 1, Door(-6) with { Shut = true }, Door(6) with { Shut = true });
        Lit("casemate", 0, -cave, back, cave, Terrace);
        foreach (double x in new[] { -4.5, 4.5 }) foreach (double z in new[] { -1.0, 6, 12 }) Put(Stuff.Column, x, 0, z, 1.3, Middle - Slab, 1.3);
        foreach (var r in new[] { west, east })
        {
            Add(new Flight(r.X0, r.Z0, r.X1, r.Z1, 0, Middle, Climb.North, true));
            RailZ(r.X0 - 0.1, r.Z0, r.Z1, Middle); RailZ(r.X1 + 0.1, r.Z0, r.Z1, Middle); RailX(r.Z1 + 0.1, r.X0, r.X1, Middle);
        }
        foreach (var (x, z, h) in new[] { (0.0, -3.5, 1.4), (1.6, -3.5, 2.6), (-11.5, -3.0, 1.4), (11.5, -3.0, 1.4), (0.0, 9.0, 1.3) }) Put(Stuff.Crate, x, 0, z, 1.5, h, 1.5);
        foreach (double x in new[] { -11.8, 11.8 }) Put(Stuff.Barrel, x, 0, 13, 1.4, 1.6, 1.4);

        Box(Stuff.DarkStone, -RockX, Middle, -42, RockX, High, Rock, strength: 0);
        Add(new Flight(-3.5, Rock, 3.5, Rock + 9.5, Middle, High, Climb.North, true, Hewn: true));
        foreach (double sx in new[] { -1.0, 1 })
        {
            double a = Math.Min(sx * RockX, sx * (RockX + 3.5)), b = Math.Max(sx * RockX, sx * (RockX + 3.5));
            Add(new Flight(a, -30, b, -20.5, Middle, High, Climb.North, true, Hewn: true));
            Box(Stuff.DarkStone, a, Middle, -33.5, b, High, -30, strength: 0);
            RailX(-33.4, a, b, High); RailZ(sx * (RockX + 3.4), -33.5, -30, High);
        }
        // The upper ward
        Name("upper_ward", High, -RockX, -42, RockX, Rock, 20);
        Wall(true, Rock - 0.6, -7, 7, High, High + 4.4, 1, Gate(0));
        Edge(true, Rock - 0.4, -RockX, -7, High, true, (-22.9, -21.1)); Edge(true, Rock - 0.4, 7, RockX, High, true, (21.1, 22.9));
        foreach (double sx in new[] { -1.0, 1 }) Edge(false, sx * (RockX - 0.4), -41.4, Rock - 0.8, High, true, (-33.5, -29.6));
        foreach (double x in new[] { -11.0, 11 }) Put(Stuff.Sandbags, x, High, Rock - 3.6, 4, 1.2, 0.9);
        foreach (double x in new[] { -30.0, 30 }) { Put(Stuff.Crate, x, High, -12, 1.6, 1.4, 1.6); Put(Stuff.Crate, x, High, -36, 1.6, 2.6, 1.6); }
        foreach (double x in new[] { -4.5, 4.5 }) Fire(x, -10.6, High);
    }

    private void Dangerous()
    {
        foreach (double sx in new[] { -1.0, 1 })
        {
            // A cage of boulders on a gallows over each front stair
            const double top = Middle + 8.4;
            foreach (double x in new[] { -3.4, 3.4 }) Put(Stuff.Beam, sx * 20 + x, Middle, 15.8, 0.4, top - Middle, 0.4);
            Box(Stuff.Beam, sx * 20 - 3.8, top, 15.6, sx * 20 + 3.8, top + 0.4, 16);
            foreach (double x in new[] { -0.7, 0.7 }) Box(Stuff.Beam, sx * 20 + x - 0.15, top + 0.4, 14.5, sx * 20 + x + 0.15, top + 0.7, 23.4);
            // The rope is tied to a bar between the two
            Box(Stuff.Beam, sx * 20 - 0.55, top + 0.4, 21.85, sx * 20 + 0.55, top + 0.7, 22.15);
            Hang(Stuff.Load, sx * 20, Middle + 5, 22, 2.8, 2);
            Ladder(sx * 22, Rock, Middle, High, Climb.North);
            Powder(sx * 9.5, 0, 19); Powder(sx * 30, Middle, -7); Powder(sx * 13, High, -12.7); Powder(sx * 35, 0, 29); Powder(sx * 9, 0, 53.4); Powder(sx * 16, Middle, 5);
        }
        Powder(0, 0, 3);
    }

    private void MiddleWard()
    {
        const double y = Middle;
        Name("middle_ward", y, -Side, -42, Side, Terrace, 5);
        foreach (double sx in new[] { -1.0, 1 })
        {
            // The front stairs and the gate over each
            Add(new Flight(sx * 20 - 2.5, Terrace, sx * 20 + 2.5, Terrace + 10, 0, y, Climb.North, true, Hewn: true));
            Wall(true, Terrace - 0.6, sx * 20 - 5.5, sx * 20 + 5.5, y, y + 4.4, 1, Gate(sx * 20, 4.6));
            // A house on each side
            double a = Math.Min(sx * 34, sx * 48), b = Math.Max(sx * 34, sx * 48);
            var r = new Rect(a, -3, b, 10);
            double inner = sx < 0 ? b : a;
            Gap[] towards = [Door(3.5)], away = [];
            Walls(r, y, y + Storey - Slab, 0.8, [Door(sx * 41), Window(sx * 37), Window(sx * 45)], [Door(sx * 38), Window(sx * 44)], sx < 0 ? away : towards, sx < 0 ? towards : away);
            Floor(Stuff.Planks, y + Storey, Grown(r, 0.4));
            Attic(Grown(r, 1), y + Storey, 5, false, false);
            Lit(sx < 0 ? "smithy" : "granary", y, r.X0, r.Z0, r.X1, r.Z1);
            Put(Stuff.Hearth, sx * 45, y, -1.6, 3, 3.2, 1.6); Put(Stuff.Anvil, sx * 42, y, 2, 1.2, 1, 0.7); Put(Stuff.Rack, sx * 47.1, y, 5, 0.9, 2.1, 4);
            Put(Stuff.Crate, sx * 40, y, 7, 1.5, 1.4, 1.5); Put(Stuff.Barrel, sx * 45, y, 8.5, 1.4, 1.6, 1.4);
            Put(Stuff.Sandbags, sx * 20, y, 11, 5, 1.2, 0.9); Put(Stuff.Crate, sx * 28, y, 5, 1.6, 1.4, 1.6); Put(Stuff.Crate, sx * 28, y, 6.7, 1.6, 2.6, 1.6);
            Put(Stuff.Crate, sx * 14, y, -3, 1.6, 1.4, 1.6); Put(Stuff.Barrel, sx * 41, y, -18, 1.4, 1.6, 1.4); Put(Stuff.Crate, sx * 43, y, -20, 1.6, 2.6, 1.6);
            Fire(sx * 26, -5, y); Fire(sx * 44, -26, y);
        }
        Edge(true, Terrace - 0.4, -Side + 0.6, Side - 0.6, y, true, (-25.5, -14.5), (14.5, 25.5));
    }

    private void Keep()
    {
        var house = new Rect(-X, Back, X, Front);
        var inside = Grown(house, -0.5);
        const double a = -34, b = -19, top = Up - Slab, top2 = Roof - Slab;
        Gap[] Sides(params Gap[] own) => own.Append(TowerDoor(a)).Append(TowerDoor(b)).ToArray();
        Walls(house, High, Up, 1, [], [Gate(0), Window(-12), Window(12)], Sides(Door(-27) with { Shut = true }), Sides(Door(-27) with { Shut = true }));
        Walls(house, Up, top2, 1, new double[] { -10, -4, 4, 10 }.Select(Window).ToArray(), new double[] { -12, -8, -4, 0, 4, 8, 12 }.Select(Window).ToArray(), Sides(Window(-28.5), Window(-25.5)), Sides(Window(-28.5), Window(-25.5)));
        Box(Stuff.Paving, inside.X0, High - 0.3, inside.Z0, inside.X1, High + 0.02, inside.Z1);
        foreach (double sx in new[] { -1.0, 1 }) Wall(false, sx * 8.5, inside.Z0, inside.Z1, High, top, 0.8, Door(-32), Door(-18));
        Lit("hall", High, -8.5, Back, 8.5, Front, chandelier: true);
        Lit("armoury", High, -X, Back, -8.5, Front);
        Lit("chapel", High, 8.5, Back, X, Front);
        ThroneAt(0, High + 0.02, inside.Z0, Front - 0.8);
        foreach (double sx in new[] { -1.0, 1 })
        {
            foreach (double z in new[] { -28.0, -23, -18 }) Put(Stuff.Column, sx * 5.6, High, z, 1, top - High, 1);
            Put(Stuff.Armour, sx * 7.2, High, -15.6, 1.1, 2.3, 1.1);
        }
        Put(Stuff.Rack, -12, High, -39, 5, 2.2, 1); Put(Stuff.Table, -12.2, High, -23.5, 1.6, 1, 4); Put(Stuff.Crate, -11, High, -15.5, 1.5, 1.4, 1.5);
        Put(Stuff.Altar, 12.2, High, -38.4, 3, 1.1, 1.2); foreach (double z in new[] { -35.5, -25.0, -22.5 }) Put(Stuff.Bench, 11.6, High, z, 3.6, 0.95, 0.7);

        Floor(Stuff.Planks, Up, inside);
        Wall(true, -27, inside.X0, inside.X1, Up, top2, 0.8, Door(-9), Door(9));
        Lit("bedroom", Up, -X, Back, X, -27);
        Lit("guard", Up, -X, -27, X, Front);
        Put(Stuff.Bed, 0, Up, -37.2, 3.4, 1, 4.4); Put(Stuff.Hearth, 0, Up, -28.4, 3.4, 3.2, 1.6); Put(Stuff.Shelf, -8, Up, -38.8, 4, 3, 0.9); Put(Stuff.Table, 7, Up, -34, 2.2, 1, 2.2);
        foreach (double x in new[] { -6.0, 0, 6 }) Put(Stuff.Column, x, Up, -20.5, 1, top2 - Up, 1);
        Put(Stuff.Rack, 0, Up, -26, 6, 2.2, 0.9); Put(Stuff.Table, -9, Up, -17, 3, 1, 1.4); Put(Stuff.Crate, 9, Up, -16.5, 1.5, 1.3, 1.5);

        Floor(Stuff.Paving, Roof, Grown(house, 0.5));
        Name("roof", Roof, -X, Back, X, Front, 20);
        const double e = X + 0.2, n = Back - 0.2, s = Front + 0.2;
        Parapet(true, s, -e - 0.3, e + 0.3, Roof); Parapet(true, n, -e - 0.3, e + 0.3, Roof);
        foreach (double side in new[] { -e, e }) { Parapet(false, side, a + 1.3, b - 1.3, Roof); Parapet(false, side, n + 0.3, a - 1.3, Roof); Parapet(false, side, b + 1.3, s - 0.3, Roof); }
        Attic(new(-7, -36, 7, -21), Roof, 7, false, true);
        Put(Stuff.Crate, -12, Roof, -26, 1.5, 1.3, 1.5); Put(Stuff.Crate, 12, Roof, -28, 1.5, 1.3, 1.5); Put(Stuff.Chimney, 10, Roof, -22, 1.6, 4.2, 1.4);
        foreach (double x in new[] { -TowerX, TowerX }) foreach (double z in new[] { a, b }) StairTower(x, z, High, 2, Roof + 6, Math.CopySign(X, x));
    }

    private void LowerWard()
    {
        Enclosure(Side, -42, Outer, 10, High + 4.5);
        Wall(true, Outer, -44.8, 44.8, 0, 4.5, 1.2, Gate(0), Door(-36) with { Shut = true }, Door(36) with { Shut = true });
        Name("lower_ward", 0, -Side, Terrace, Side, Outer, 5);
        foreach (double sx in new[] { -1.0, 1 })
        {
            double a = Math.Min(sx * 32, sx * 47), b = Math.Max(sx * 32, sx * 47);
            var r = new Rect(a, 27, b, 40);
            Gap[] towards = [Door(33.5)], away = [];
            Walls(r, 0, Storey - Slab, 0.8, [Door(sx * 42), Window(sx * 36)], [Door(sx * 38), Window(sx * 44)], sx < 0 ? away : towards, sx < 0 ? towards : away);
            Floor(Stuff.Planks, Storey, Grown(r, 0.4));
            Attic(Grown(r, 1), Storey, 5, false, false);
            Box(Stuff.Paving, r.X0, -0.3, r.Z0, r.X1, 0.02, r.Z1);
            Lit(sx < 0 ? "barracks" : "stable", 0, r.X0, r.Z0, r.X1, r.Z1);
            foreach (double z in new[] { 30.0, 36.5 }) Put(sx < 0 ? Stuff.Bed : Stuff.Crate, sx * 45, 0, z, 2, sx < 0 ? 0.8 : 1.4, 1.5);
            Put(Stuff.Table, sx * 39.5, 0, 33.5, 3, 1, 1.4); Put(Stuff.Barrel, sx * 34, 0, 38, 1.4, 1.6, 1.4);
            Put(Stuff.Sandbags, sx * 9, 0, 40, 5, 1.2, 0.9); Put(Stuff.Sandbags, sx * 20, 0, 34, 4, 1.2, 0.9); Put(Stuff.Crate, sx * 5, 0, 27, 1.6, 1.4, 1.6); Put(Stuff.Crate, sx * 6.7, 0, 27, 1.6, 2.6, 1.6);
            Put(Stuff.Crate, sx * 27, 0, 44, 1.6, 1.4, 1.6);
            Tree(sx * 26, 24, 9); Tree(sx * 14, 46, 8); Tree(sx * 49, 45, 9);
            foreach (double x in new[] { 5.2, 47 }) { Add(new RoundWall(sx * x, Outer, 0, 2.4, 0, 8, 0, [])); _crowns.Add(new Crown(sx * x, Outer, 8, 2.4, 5, false)); }
            Fire(sx * 12, 21); Fire(sx * 28, 48);
        }
        Fire(-30, 96); Fire(12, 96);
    }
}
