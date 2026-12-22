namespace Artillery.Core;

/// <summary>
/// A walled town: streets between houses of two storeys, a market square and the town hall with the throne on the ground floor.
/// Covered bridges join the upper storeys over the streets all the way to the hall, so the houses are a road of their own.
/// </summary>
public sealed class Town : SiegeMap
{
    private const double Up = Storey, Roof = Storey * 2, X = 18, Back = -38, Front = -10, Outer = 54;

    public Town() : base(SiegeMapId.Town)
    {
        Throne = new(0, 0, -29.5);
        FrontZ = Front;
        MendTop = Roof;
        Heart = (new(-X, -1, Back), new(X, 4, Front));
        Hall();
        Streets();
        Camp(Outer);
        Dangerous();
        Outpost = Camping(new(0, 0, 11), (4, 13), (4, 18), (4, 23), (5, 27), (26, 12), (26, 17), (5, 1));
        Posts = new Vec3[]
        {
            new(0, 0, -6), new(-14, 0, -4), new(14, 0, -4), new(-8, Up, -12), new(8, Up, -12), new(-14, Up, -14), new(14, Up, -14), new(-14, Up, 13), new(14, Up, 13), new(-44, Up, 14), new(44, Up, 14),
            new(-44, Up, -24), new(44, Up, -24), new(-12, Up, 37), new(12, Up, 37), new(-13, 0, -20), new(13, 0, -20), new(-6, Roof, -12), new(6, Roof, -12),
            new(-5, 0, -25), new(5, 0, -25), new(0, 0, -21),
        };
        Defence = new SpawnPoint[]
        {
            
            new(new(-14, Roof, -30), South), new(new(14, Roof, -30), South), new(new(-44, 0, -20), South), new(new(44, 0, -20), South), new(new(-44, 0, -30), South), new(new(44, 0, -30), South), new(new(-40, Up, -20), South), new(new(40, Up, -20), South),
            new(new(-40, 0, 14), East), new(new(40, 0, 14), West), new(new(-12, 0, 20), South), new(new(12, 0, 20), South), new(new(-28, 0, -8), South), new(new(28, 0, -8), South), new(new(-40, Up, 10), South), new(new(40, Up, 10), South), new(new(-52, 0, -8), South), new(new(52, 0, -8), South),
        };
        Cannons = Guns(new(new(-12, Roof, Front - 1.6), South, SiegeSide.Defence), new(new(12, Roof, Front - 1.6), South, SiegeSide.Defence), new(new(-5, 0, -3), South, SiegeSide.Defence), new(new(5, 0, -3), South, SiegeSide.Defence));
    }

    private void Hall()
    {
        var house = new Rect(-X, Back, X, Front);
        var inside = Grown(house, -0.5);
        const double top = Up - Slab, top2 = Roof - Slab, tower = -24;
        Walls(house, 0, Up, 1, [], [Gate(0), Door(-14), Door(14)], [TowerDoor(tower)], [TowerDoor(tower)]);
        Walls(house, Up, top2, 1, new double[] { -14, -5, 0, 5, 14 }.Select(Window).ToArray(), new double[] { -15, -11, -6, -2.5, 2.5, 6, 11, 15 }.Select(Window).ToArray(),
            [TowerDoor(tower), Door(-33.5), Window(-14)], [TowerDoor(tower), Door(-33.5), Window(-14)]);
        Box(Stuff.Paving, inside.X0, -0.3, inside.Z0, inside.X1, 0.02, inside.Z1);
        foreach (double sx in new[] { -1.0, 1 })
        {
            Wall(false, sx * 10, inside.Z0, inside.Z1, 0, top, 0.8, Door(-32), Door(-16));
            Wall(false, sx * 10, inside.Z0, inside.Z1, Up, top2, 0.8, Door(-27), Door(-13.2));
        }
        Lit("hall", 0, -10, Back, 10, Front, Roof, chandelier: true);
        Lit("council", 0, -X, Back, -10, Front);
        Lit("archive", 0, 10, Back, X, Front);
        ThroneAt(0, 0.02, inside.Z0, Front - 0.8);
        foreach (double sx in new[] { -1.0, 1 }) foreach (double z in new[] { -34.0, -28, -22, -16.4 }) Put(Stuff.Column, sx * 6.6, 0, z, 1.1, z < -17 ? top2 : top, 1.1);
        foreach (double x in new[] { -3.6, 3.6 }) foreach (double z in new[] { -20.5, -18.3 }) Put(Stuff.Bench, x, 0, z, 3, 0.95, 0.7);
        Put(Stuff.Table, -14, 0, -27, 2, 1, 5); Put(Stuff.Bench, -12.2, 0, -27, 0.55, 0.5, 5); Put(Stuff.Hearth, -14, 0, -36.4, 3.4, 3.4, 1.8);
        foreach (double z in new[] { -28.5, -20.0 }) Put(Stuff.Shelf, 14, 0, z, 4.6, 3, 0.9);
        Put(Stuff.Table, 14, 0, -35.5, 3.4, 1, 1.4);

        Floor(Stuff.Planks, Up, inside, new Rect(-6, inside.Z0, 6, -16));
        RailX(-15.9, -6, 6, Up); foreach (double x in new[] { -6.0, 6 }) RailZ(x, inside.Z0, -16, Up);
        Lit("gallery", Up, -10, Back, 10, Front);
        Lit("study", Up, -X, Back, -10, Front);
        Lit("guard", Up, 10, Back, X, Front);
        Put(Stuff.Shelf, -13, Up, -18, 4, 3, 0.9); Put(Stuff.Table, -14.5, Up, -29, 1.8, 1, 3); Put(Stuff.Rack, 13, Up, -18, 4, 2.2, 0.9); Put(Stuff.Bed, 15.5, Up, -29, 2.6, 0.8, 1.4);

        Floor(Stuff.Paving, Roof, Grown(house, 0.5));
        Name("roof", Roof, -X, Back, X, Front, 20);
        const double e = X + 0.2, n = Back - 0.2, s = Front + 0.2;
        Parapet(true, s, -e - 0.3, e + 0.3, Roof); Parapet(true, n, -e - 0.3, e + 0.3, Roof);
        foreach (double side in new[] { -e, e }) { Parapet(false, side, n + 0.3, tower - 1.3, Roof); Parapet(false, side, tower + 1.3, s - 0.3, Roof); }
        Attic(new(-9, -35.5, 9, -15.5), Roof, 9, false, true);
        foreach (double x in new[] { -X - 5.5, X + 5.5 }) StairTower(x, tower, 0, 2, Roof + 8, Math.CopySign(X, x));
    }

    /// <summary>A house of two storeys with an inner stair along one wall.</summary>
    private void House(string below, string above, Rect r, Flight stair, Gap[][] low, Gap[][] high)
    {
        Walls(r, 0, Up, 0.8, low[0], low[1], low[2], low[3]);
        Walls(r, Up, Roof - Slab, 0.8, high[0], high[1], high[2], high[3]);
        Box(Stuff.Paving, r.X0 + 0.4, -0.3, r.Z0 + 0.4, r.X1 - 0.4, 0.02, r.Z1 - 0.4);
        Add(stair);
        var hole = new Rect(stair.X0, stair.Z0, stair.X1, stair.Z1);
        Floor(Stuff.Planks, Up, Grown(r, -0.4), hole);
        Floor(Stuff.Planks, Roof, Grown(r, 0.4));
        Attic(Grown(r, 1), Roof, Math.Min(r.X1 - r.X0, r.Z1 - r.Z0) * 0.42, r.X1 - r.X0 > r.Z1 - r.Z0, false);
        Lit(below, 0, r.X0, r.Z0, r.X1, r.Z1);
        Lit(above, Up, r.X0, r.Z0, r.X1, r.Z1);
        // A rail round the stairwell, open where the stair comes out
        double mx = (r.X0 + r.X1) / 2, mz = (r.Z0 + r.Z1) / 2, x = (hole.X0 + hole.X1) / 2, z = (hole.Z0 + hole.Z1) / 2;
        if (stair.Up is Climb.North or Climb.South) { RailZ(x < mx ? hole.X1 + 0.1 : hole.X0 - 0.1, hole.Z0, hole.Z1, Up); RailX(stair.Up == Climb.North ? hole.Z1 + 0.1 : hole.Z0 - 0.1, hole.X0, hole.X1, Up); }
        else { RailX(z < mz ? hole.Z1 + 0.1 : hole.Z0 - 0.1, hole.X0, hole.X1, Up); RailZ(stair.Up == Climb.West ? hole.X1 + 0.1 : hole.X0 - 0.1, hole.Z0, hole.Z1, Up); }
        // Something to hide behind
        Put(Stuff.Table, mx + 1, 0, mz - 1.5, 2.6, 1, 1.4); Put(Stuff.Crate, r.X0 + 6, 0, r.Z0 + 2.4, 1.5, 1.4, 1.5); Put(Stuff.Barrel, r.X1 - 1.6, 0, r.Z0 + 1.6, 1.3, 1.5, 1.3);
        Put(Stuff.Bed, r.X1 - 2.2, Up, r.Z0 + 1.8, 2.6, 0.8, 1.4); Put(Stuff.Shelf, mx + 1.5, Up, mz - 1, 3, 2.6, 0.8);
    }

    private void Dangerous()
    {
        // Goods on the tackles of two upper storeys, over the main street
        foreach (double z in new[] { 39.0, 19 })
        {
            Box(Stuff.Beam, z > 30 ? -4 : -9, 9.5, z - 0.15, 0.3, 9.8, z + 0.15);
            Hang(Stuff.Load, 0, 6.2, z, 2.2, 1.8);
        }
        foreach (double sx in new[] { -1.0, 1 })
        {
            Ladder(sx * 14.1, 28, 0, Up, sx < 0 ? Climb.East : Climb.West);
            Powder(sx * 12, 0, 55.4); Powder(sx * 22, 0, 10); Powder(sx * 24, 0, 31); Powder(sx * 9.5, 0, -8.7); Powder(sx * 32.6, 0, 27);
        }
        // The tavern's cellar goods, and the apothecary's
        Powder(-50, 0, 36); Powder(-51.1, 0, 36); Powder(-18.6, 0, 11.4); Powder(39, 0, -30);
    }

    private void Streets()
    {
        Enclosure(58, -42, Outer, 5.5, 5.5);
        Wall(true, Outer, -44.8, 44.8, 0, 4.5, 1.2, Gate(-24), Gate(24), Gate(0, 4));
        Name("streets", 0, -58, -42, 58, Outer, 5);
        Gap[] W(params double[] at) => at.Select(Window).ToArray();
        Gap[] No = [];
        foreach (double sx in new[] { -1.0, 1 })
        {
            bool w = sx < 0;
            Rect Side(double near, double far, double z0, double z1) => new(Math.Min(sx * near, sx * far), z0, Math.Max(sx * near, sx * far), z1);
            // Walls in the order north, south, west, east; "in" is towards the middle of the town
            Gap[][] All(Gap[] north, Gap[] south, Gap[] inn, Gap[] outer) => [north, south, w ? outer : inn, w ? inn : outer];
            Flight Along(double near, double far, double z) => new(Math.Min(sx * near, sx * far), z, Math.Max(sx * near, sx * far), z + 3.3, 0, Up, w ? Climb.West : Climb.East, true);
            Flight Deep(double x, double z) => new(Math.Min(sx * x, sx * (x + 3.3)), z, Math.Max(sx * x, sx * (x + 3.3)), z + 8.5, 0, Up, Climb.North, true);

            // By the town wall
            House(w ? "tavern" : "bakery", "rooms", Side(30, 54, 32, 46), Along(37.5, 46, 42.3), All([Door(sx * 40)], [Door(sx * 34)], [Door(37)], No),
                All([Door(sx * 46.5), .. W(sx * 36, sx * 41)], W(sx * 34, sx * 40, sx * 46, sx * 51), W(35, 42), No));
            House(w ? "weavers" : "stores", "rooms", Side(3, 18, 32, 46), Along(7, 15.5, 42.3), All([Door(sx * 6.5)], No, [Door(38)], [Door(37)]),
                All([Door(sx * 12.5), .. W(sx * 6)], W(sx * 6, sx * 10.5, sx * 15), W(35, 40), W(35, 42)));
            // Round the square
            House(w ? "smithy" : "stable", "rooms", Side(34, 54, 6, 24), Deep(50.3, 11), All([Door(sx * 40)], [Door(sx * 40)], [Door(12)], No),
                All([Door(sx * 46.5), .. W(sx * 38)], [Door(sx * 46.5), .. W(sx * 38)], W(9, 14, 20), No));
            House(w ? "apothecary" : "shop", "rooms", Side(8, 20, 10, 24), Deep(16.3, 13), All([Door(sx * 12)], [Door(sx * 11)], [Door(17)], No),
                All(W(sx * 11, sx * 16), [Door(sx * 12.5)], W(13, 17, 21), W(12)));
            House(w ? "barracks" : "school", "rooms", Side(36, 54, -36, -14), Deep(50.3, -28), All(No, [Door(sx * 42)], [Door(-22)], No),
                All(No, [Door(sx * 46.5), .. W(sx * 40)], [Door(-33.5), .. W(-28, -22, -17)], No));

            // Bridges over the streets
            void Bridge(double x, double z0, double z1)
            {
                Box(Stuff.Planks, sx * x - 1.6, Up - Slab, z0, sx * x + 1.6, Up, z1);
                // Open where a ladder leads up from the street
                foreach (double side in new[] { -1.48, 1.48 }) Edge(false, sx * x + side, z0, z1, Up, false, x < 20 && side * sx > 0 ? [(27.1, 28.9)] : []);
                _gables.Add(new Gable(new(sx * x - 2, z0, sx * x + 2, z1), Up + 3.4, 1.6, false));
            }
            Bridge(46.5, 23.6, 32.4); Bridge(12.5, 23.6, 32.4); Bridge(46.5, -14.4, 6.4);
            Box(Stuff.Planks, Math.Min(sx * 17.5, sx * 36.4), Up - Slab, -35.1, Math.Max(sx * 17.5, sx * 36.4), Up, -31.9);
            foreach (double z in new[] { -34.98, -32.02 }) RailX(z, Math.Min(sx * 18.5, sx * 35.6), Math.Max(sx * 18.5, sx * 35.6), Up);
            _gables.Add(new Gable(new(Math.Min(sx * 18.5, sx * 35.6), -35.5, Math.Max(sx * 18.5, sx * 35.6), -31.5), Up + 3.4, 1.6, true));

            // Streets and the square
            foreach (var (x, z) in new[] { (27.0, 2.0), (15.0, 4.0) })
            {
                Put(Stuff.Counter, sx * x, 0, z, 4.5, 1, 1.3);
                Put(Stuff.Crate, sx * (x + 1), 0, z - 2.2, 1.4, 1.2, 1.4);
                Awning(sx * x - 2.8, z - 3.2, sx * x + 2.8, z + 1.4, 2.9);
            }
            Put(Stuff.Sandbags, sx * 24, 0, 40, 4, 1.2, 0.9); Put(Stuff.Sandbags, sx * 27, 0, 27, 4, 1.2, 0.9); Put(Stuff.Crate, sx * 29, 0, 20, 1.6, 1.4, 1.6); Put(Stuff.Crate, sx * 29, 0, 21.7, 1.6, 2.6, 1.6);
            Put(Stuff.Barrel, sx * 21.6, 0, 34, 1.4, 1.6, 1.4); Put(Stuff.Sandbags, sx * 26, 0, -10, 4, 1.2, 0.9); Put(Stuff.Hedge, sx * 9, 0, -5.5, 5, 1.2, 1.2);
            Tree(sx * 30, -4); Tree(sx * 22, 14, 6); Tree(sx * 56, 28, 6);
            Fire(sx * 20, 28.5); Fire(sx * 7, -8); Fire(sx * 33, 49.5);
            foreach (double x in new[] { 20.0, 28 }) { Add(new RoundWall(sx * x, Outer + 0.6, 0, 1.9, 0, 7.5, 0, [])); _crowns.Add(new Crown(sx * x, Outer + 0.6, 7.5, 1.9, 4, false)); }
        }
        Add(new RoundWall(0, 6, 2.6, 3.2, 0, 0.75, 0, []));
        Add(new RoundWall(0, 6, 0, 0.6, 0, 3.4, 0, []));
        Fire(-30, 96); Fire(12, 96);
    }
}
