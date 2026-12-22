namespace Artillery.Core;

/// <summary>
/// The map of the siege: a great house on a high plinth, with four storeys to run through (cellars, main floor,
/// galleries, roof), round corner towers with spiral stairs, a walled garden and the besiegers' camp south of it.
/// Walls are made of panels about 3 m wide, so that they can be shot through and rebuilt. Origin = the middle of the house on the
/// ground; the front looks south (+Z). Always the same: it needs no seed.
/// </summary>
public sealed class Palace : SiegeMap
{
    public const double HalfX = 36, HalfZ = 26, OuterWall = 1.0, InnerWall = 0.8;
    public const double Cellar = 0, Main = Storey, Upper = Storey * 2, Roof = Storey * 3;
    public const double TowerX = 41.5, TowerZ = 20, TowerInner = 4.8, TowerOuter = 6, TowerTop = Roof + 6;
    /// <summary>The garden wall.</summary>
    public const double GardenX = 62, GardenNorth = -42, GardenSouth = 58, GardenWall = 4.5;
    /// <summary>The roof over the great hall: a solid with a walk around it.</summary>
    public const double RidgeX = 15.5, RidgeNorth = -22, RidgeSouth = 9.5;

    public Palace() : base(SiegeMapId.Palace)
    {
        Throne = new(0, Main, -17.5);
        Limits = new(-GardenX, GardenNorth, GardenX, EdgeSouth);
        FrontZ = HalfZ;
        FrontFrom = 5;
        MendTop = Roof;
        Heart = (new(-HalfX, Main - 3, -HalfZ), new(HalfX, Main + 3, HalfZ - 2));
        Posts = new Vec3[]
        {
            new(0, Main, 0), new(0, Main, 19), new(-10, Upper, 12), new(10, Upper, 12), new(-13, Upper, -4), new(13, Upper, -4),
            new(-20, Main, -14), new(20, Main, -18), new(-24, Main, 20), new(24, Main, 18), new(-24, Upper, 22), new(24, Upper, 22),
            new(-10, Roof, 23), new(10, Roof, 23), new(-9, Main, 6), new(9, Main, 6),
            new(-7, Main, -14), new(7, Main, -14), new(0, Main, -12),
        };
        Shell();
        CellarFloor();
        MainFloor();
        UpperFloor();
        RoofFloor();
        Towers();
        Garden();
        Camp(GardenSouth);
        Dangerous();
        Outpost = Camping(new(0, 0, 45), (5, 50), (8, 53), (6, 55), (8, 48), (4, 55), (25, 55), (15, 55));
        const double e = Math.PI / 2, s = Math.PI, w = -Math.PI / 2;
        Defence = new SpawnPoint[]
        {
            new(new(12, Cellar, 13), w), new(new(-12, Cellar, -23), s), new(new(-18.5, Main, -8.5), w), new(new(33, Main, -12.5), w), new(new(0, Main, -13), s),
            new(new(-19, Upper, -23), w), new(new(-19, Upper, 23), w), new(new(19, Upper, -23), e), new(new(19, Upper, 23), e), new(new(-26, Roof, 0), e), new(new(26, Roof, 0), w),
            new(new(-12, Cellar, 13), e), new(new(12, Cellar, -23), s), new(new(-28, Main, -12), e), new(new(28, Main, -20), w), new(new(-10, Main, -10), s), new(new(10, Main, -10), s),
            new(new(-28, Upper, -10), e), new(new(28, Upper, -10), w), new(new(-28, Upper, 15), e), new(new(28, Upper, 15), w), new(new(-22, Roof, -18), s), new(new(22, Roof, -18), s),
        };
        Cannons = Guns(new(new(-20.4, Roof, 24.4), s, SiegeSide.Defence), new(new(20.4, Roof, 24.4), s, SiegeSide.Defence), new(new(-15, 0, 32), s, SiegeSide.Defence), new(new(15, 0, 32), s, SiegeSide.Defence));
    }

    private static readonly Rect Inside = new(-HalfX + OuterWall / 2, -HalfZ + OuterWall / 2, HalfX - OuterWall / 2, HalfZ - OuterWall / 2);

    // ───────────── Storeys ─────────────

    /// <summary>Outer walls. The towers cover the long sides near the corners and have a door on every storey.</summary>
    private void Shell()
    {
        const double x = HalfX + OuterWall / 2, t = OuterWall;
        Gap[] Side(params Gap[] own) => own.Append(new Gap(-TowerZ, Hole.Door, 2.6, 0, 3)).Append(new Gap(TowerZ, Hole.Door, 2.6, 0, 3)).ToArray();
        Gap[] wings = new double[] { -32, -28, -24, -20, 20, 24, 28, 32 }.Select(Window).ToArray();
        double ends = HalfZ - t / 2;

        // Plinth
        Wall(true, HalfZ, -x, x, Cellar, Main, t);
        Wall(true, -HalfZ, -x, x, Cellar, Main, t, Door(0));
        Wall(false, -HalfX, -ends, ends, Cellar, Main, t, Side(Door(8) with { Shut = true }));
        Wall(false, HalfX, -ends, ends, Cellar, Main, t, Side(Door(8) with { Shut = true }));
        // Main floor; the great hall's north windows are two storeys high
        Wall(true, HalfZ, -x, x, Main, Upper, t, wings.Append(Window(-13)).Append(Window(13)).Append(new Gap(0, Hole.Gate, 5, 0, 4.4, true)).ToArray());
        Wall(true, -HalfZ, -x, -16, Main, Upper, t, wings[..4]);
        Wall(true, -HalfZ, 16, x, Main, Upper, t, wings[4..]);
        Wall(true, -HalfZ, -16, 16, Main, Roof, t, new Gap(-9, Hole.Window, 2.6, 2.6, 7.4), new Gap(0, Hole.Window, 3.6, 3.4, 6.8), new Gap(9, Hole.Window, 2.6, 2.6, 7.4));
        Wall(false, -HalfX, -ends, ends, Main, Upper, t, Side(Window(-10.5), Window(-2), Window(2.5), Window(6.5)));
        Wall(false, HalfX, -ends, ends, Main, Upper, t, Side(Window(-6.5), Window(-2), Window(2.5), Window(11.5)));
        // Upper floor
        Wall(true, HalfZ, -x, x, Upper, Roof, t, wings.Append(Window(-13)).Append(Window(-8)).Append(Window(13)).Append(Window(8))
            .Append(new Gap(0, Hole.Window, 5, 0.9, 4)).ToArray());
        Wall(true, -HalfZ, -x, -16, Upper, Roof, t, wings[..4]);
        Wall(true, -HalfZ, 16, x, Upper, Roof, t, wings[4..]);
        Wall(false, -HalfX, -ends, ends, Upper, Roof, t, Side(Window(-10.5), Window(-6), Window(3), Window(7), Window(11)));
        Wall(false, HalfX, -ends, ends, Upper, Roof, t, Side(Window(-10.5), Window(-6), Window(-1), Window(8), Window(12)));
    }

    private void CellarFloor()
    {
        const double y = Cellar, top = Main - Slab;
        // The paving is a hair above the ground outside
        Box(Stuff.Paving, Inside.X0, y - 0.3, Inside.Z0, Inside.X1, y + 0.02, Inside.Z1);
        Wall(false, -16, Inside.Z0, Inside.Z1, y, top, InnerWall, Door(-14), Door(18));
        Wall(false, 16, Inside.Z0, Inside.Z1, y, top, InnerWall, Door(-14), Door(18));
        Wall(true, 10, -15.6, 15.6, y, top, InnerWall, Door(0));
        Wall(true, 0, Inside.X0, -16.4, y, top, InnerWall, Door(-26));
        Wall(true, -2, 16.4, Inside.X1, y, top, InnerWall, Door(26));
        Name("crypt", y, -16, -26, 16, 10);
        Name("undercroft", y, -16, 10, 16, 26);
        Name("dungeon", y, -36, -26, -16, 0);
        Name("wine", y, -36, 0, -16, 26);
        Name("smithy", y, 16, -26, 36, -2);
        Name("stores", y, 16, -2, 36, 26);

        // Up to the armoury and to the dining hall
        Add(new Flight(-20, 1, -17, 9.5, y, Main, Climb.North, true));
        Add(new Flight(17, -1, 20, 7.5, y, Main, Climb.North, true));

        foreach (double x in new[] { -9.0, 9 })
            foreach (double z in new[] { -20.0, -12, -4, 4 })
                Put(Stuff.Column, x, y, z, 1.4, top, 1.4);
        foreach (double x in new[] { -5.0, 5 })
            foreach (double z in new[] { -16.0, -8, 0 })
                Put(Stuff.Tomb, x, y, z, 1.3, 1.1, 2.6);
        foreach (double x in new[] { -8.0, 8 }) Put(Stuff.Column, x, y, 18, 1.4, top, 1.4);
        foreach (var (x, z) in new[] { (-3.5, 24.0), (3.0, 24.2), (4.6, 24.2), (14.0, 24.0), (-13.8, 23.8) }) Put(Stuff.Crate, x, y, z, 1.4, 1.2, 1.4);

        // Cells along the north wall of the dungeon
        foreach (double x in new[] { -30.5, -25.5, -20.5 }) Box(Stuff.DarkStone, x - 0.25, y, -25.5, x + 0.25, top, -21);
        foreach (double x in new[] { -28.0, -23.0, -18.2 })
        {
            double half = x > -20 ? 2.05 : 2.25;
            Box(Stuff.Bars, x - half, y, -21.1, x - 0.7, top, -20.9);
            Box(Stuff.Bars, x + 0.7, y, -21.1, x + half, top, -20.9);
            Put(Stuff.Bench, x, y, -24.9, 1.8, 0.5, 0.8);
        }
        Put(Stuff.Table, -26, y, -9, 2.4, 1, 1.2);
        foreach (double x in new[] { -31.0, -21 }) Put(Stuff.Column, x, y, -10, 1.2, top, 1.2);

        // Barrels in rows
        foreach (double z in new[] { 13.0, 17.5, 23.6 })
            for (double x = -31.5; x <= -20; x += 1.9)
                if (Math.Abs(x + 26) > 1.5) Put(Stuff.Barrel, x, y, z, 1.5, 1.7, 1.5);

        Put(Stuff.Hearth, 26, y, -24.4, 4, 3.4, 2.2);
        Put(Stuff.Anvil, 26, y, -19, 1.2, 1, 0.7);
        Put(Stuff.Rack, 34.9, y, -9, 1, 2.2, 5);
        Put(Stuff.Table, 20.5, y, -8, 3, 1, 1.4);
        foreach (double x in new[] { 21.0, 31 }) Put(Stuff.Column, x, y, -14, 1.2, top, 1.2);

        foreach (var (x, z, s, h) in new[] { (23.5, 12.0, 1.6, 1.4), (25.2, 12.0, 1.5, 1.3), (24.4, 13.7, 1.5, 2.6), (30.0, 21.0, 1.8, 1.6), (30.0, 23.0, 1.8, 3.0),
                     (27.9, 22.5, 1.6, 1.3), (22.0, 23.8, 1.6, 1.4), (31.5, 13.5, 1.6, 1.4), (31.5, 1.5, 1.6, 2.6), (24.0, 3.0, 1.7, 1.5) })
            Put(Stuff.Crate, x, y, z, s, h, s);
    }

    private void MainFloor()
    {
        const double y = Main, top = Upper - Slab;
        Floor(Stuff.Paving, y, Inside, new Rect(-20, 1, -17, 9.5), new Rect(17, -1, 20, 7.5));
        Wall(false, -16, Inside.Z0, Inside.Z1, y, top, InnerWall, Door(-14), Door(-2), Door(12.2));
        Wall(false, 16, Inside.Z0, Inside.Z1, y, top, InnerWall, Door(-18), Door(-5), Door(12.2));
        Wall(true, 10, -15.6, 15.6, y, top, InnerWall, new Gap(0, Hole.Gate, 5, 0, 4.4));
        Wall(true, -6, Inside.X0, -16.4, y, top, InnerWall, Door(-26));
        Wall(true, 10, Inside.X0, -16.4, y, top, InnerWall, Door(-26));
        Wall(true, -10, 16.4, Inside.X1, y, top, InnerWall, Door(26));
        Wall(true, 8, 16.4, Inside.X1, y, top, InnerWall, Door(26));
        Name("hall", y, -16, -26, 16, 10);
        Name("entrance", y, -16, 10, 16, 26);
        Name("library", y, -36, -26, -16, -6);
        Name("armoury", y, -36, -6, -16, 10);
        Name("chapel", y, -36, 10, -16, 26);
        Name("guard", y, 16, -26, 36, -10);
        Name("dining", y, 16, -10, 36, 8);
        Name("kitchen", y, 16, 8, 36, 26);

        // Grand stairs to the balcony, one on each side; the doors under the landings stay free
        Add(new Flight(-15.6, 14, -12.4, 22.8, y, Upper, Climb.North, false));
        Add(new Flight(12.4, 14, 15.6, 22.8, y, Upper, Climb.North, false));
        foreach (double x in new[] { -6.0, 6 }) Put(Stuff.Armour, x, y, 11.2, 1.1, 2.3, 1.1);

        // Great hall
        foreach (double x in new[] { -11.0, 11 })
            foreach (double z in new[] { -19.5, -14.8, -10.2, -4.8, -0.2, 4.5 })
                Put(Stuff.Column, x, y, z, 1.2, Roof - Slab - y, 1.2);
        Box(Stuff.Steps, -5.5, y, -25.5, 5.5, y + 0.35, -20.6);
        Box(Stuff.Steps, -4, y + 0.35, -25.5, 4, y + 0.7, -21.8);
        Put(Stuff.Throne, 0, y + 0.7, -24.2, 1.7, 3, 1.4);
        foreach (double x in new[] { -5.5, 5.5 })
        {
            Put(Stuff.Table, x, y, -5.5, 1.7, 1, 13);
            Put(Stuff.Bench, x - 1.5, y, -5.5, 0.55, 0.5, 12);
            Put(Stuff.Bench, x + 1.5, y, -5.5, 0.55, 0.5, 12);
        }
        Put(Stuff.Hearth, -14.9, y, -8, 1.4, 3.4, 4);
        Put(Stuff.Hearth, 14.9, y, -11.5, 1.4, 3.4, 4);

        // Library
        foreach (double z in new[] { -17.0, -13.5, -10 }) Put(Stuff.Shelf, -27, y, z, 10, 3, 0.9);
        Put(Stuff.Shelf, -20.5, y, -6.9, 7, 3, 0.8);
        Put(Stuff.Table, -26, y, -22.3, 4, 1, 1.6);

        // Armoury
        RailX(9.6, -20.1, -16.4, y);
        RailZ(-20.1, 1, 9.6, y);
        Put(Stuff.Rack, -34.9, y, 0.5, 1, 2.3, 7);
        Put(Stuff.Rack, -31.5, y, 9, 5, 2.3, 1);
        Put(Stuff.Table, -27.5, y, 2, 1.6, 1, 4.5);
        Put(Stuff.Crate, -23, y, 7.5, 1.5, 1.3, 1.5);
        foreach (double x in new[] { -33.0, -21.5 }) Put(Stuff.Armour, x, y, -4.8, 1.1, 2.3, 1.1);

        // Chapel
        Box(Stuff.Steps, -30, y, 22.3, -22, y + 0.35, 25.5);
        Put(Stuff.Altar, -26, y + 0.35, 24.2, 3, 1.1, 1.2);
        foreach (double z in new[] { 14.0, 16.2, 18.4, 20.6 })
        {
            Put(Stuff.Bench, -29.5, y, z, 4.6, 0.95, 0.7);
            Put(Stuff.Bench, -22.3, y, z, 4.6, 0.95, 0.7);
        }

        // Guard room
        foreach (double x in new[] { 21.0, 24.5, 28 }) Put(Stuff.Bed, x, y, -24, 1.4, 0.8, 2.6);
        Put(Stuff.Rack, 32.5, y, -11, 5, 2.2, 1);
        Put(Stuff.Table, 23.5, y, -15.5, 2.4, 1, 2.4);
        Put(Stuff.Crate, 30, y, -17, 1.5, 1.3, 1.5);
        Put(Stuff.Crate, 31.6, y, -16.8, 1.4, 2.4, 1.4);

        // Dining hall
        RailX(7.6, 16.4, 20.1, y);
        RailZ(20.1, -1, 7.6, y);
        Put(Stuff.Table, 28, y, -1.2, 2, 1, 11);
        Put(Stuff.Bench, 26.3, y, -1.2, 0.55, 0.5, 10);
        Put(Stuff.Bench, 29.7, y, -1.2, 0.55, 0.5, 10);
        Put(Stuff.Hearth, 34.8, y, 5.2, 1.4, 3.4, 3);

        // Kitchen
        Put(Stuff.Hearth, 26, y, 24.6, 5, 3.4, 1.8);
        Put(Stuff.Counter, 24, y, 17, 5, 1, 1.4);
        Put(Stuff.Counter, 30.5, y, 17, 3.5, 1, 1.4);
        Put(Stuff.Counter, 34.8, y, 13.5, 1.2, 1, 5);
        Put(Stuff.Barrel, 21, y, 9.4, 1.3, 1.5, 1.3);
        Put(Stuff.Barrel, 22.6, y, 9.4, 1.3, 1.5, 1.3);
        Put(Stuff.Crate, 17.6, y, 18.5, 1.5, 1.3, 1.5);
    }

    private void UpperFloor()
    {
        const double y = Upper, top = Roof - Slab;
        // Open over the entrance and over the great hall, where a bridge crosses it
        Floor(Stuff.Planks, y, Inside, new Rect(-15.6, 14, 15.6, 25.5), new Rect(-10.5, -25.5, 10.5, -9.2), new Rect(-10.5, -5.8, 10.5, 5));
        Wall(false, -16, Inside.Z0, Inside.Z1, y, top, InnerWall, Door(-14), Door(2), Door(12.2));
        Wall(false, 16, Inside.Z0, Inside.Z1, y, top, InnerWall, Door(-18), Door(0), Door(12.2));
        Wall(true, 10, -15.6, 15.6, y, top, InnerWall, Door(-7), Door(7));
        Wall(true, -2, Inside.X0, -16.4, y, top, InnerWall, Door(-26));
        Wall(true, 4, 16.4, Inside.X1, y, top, InnerWall, Door(26));
        Name("gallery", y, -16, -26, 16, 10);
        Name("balcony", y, -16, 10, 16, 26);
        Name("study", y, -36, -26, -16, -2);
        Name("bedroom", y, -36, -2, -16, 26);
        Name("ballroom", y, 16, -26, 36, 4);
        Name("portraits", y, 16, 4, 36, 26);

        RailX(14, -12.4, 12.4, y);
        foreach (double x in new[] { -10.6, 10.6 })
        {
            RailZ(x, -25.5, -9.2, y);
            RailZ(x, -5.8, 5, y);
        }
        RailX(5.1, -10.6, 10.6, y);
        RailX(-9.3, -10.6, 10.6, y);
        RailX(-5.7, -10.6, 10.6, y);

        // Study
        Put(Stuff.Shelf, -26, y, -24.9, 10, 3, 0.9);
        Put(Stuff.Table, -26, y, -19, 3.4, 1, 1.6);
        foreach (double x in new[] { -31.5, -21 }) Put(Stuff.Shelf, x, y, -9, 0.9, 3, 7);
        // Royal bedroom
        Put(Stuff.Bed, -26, y, 22.8, 3.4, 1, 4.4);
        Put(Stuff.Shelf, -34.9, y, 13, 1, 3, 1.6);
        Put(Stuff.Hearth, -17.1, y, 7.5, 1.4, 3.4, 3.4);
        Put(Stuff.Table, -29, y, 7, 2.2, 1, 2.2);
        Put(Stuff.Shelf, -20.5, y, 24.9, 5, 2.6, 0.9);
        // Ballroom: pillars and an open floor
        foreach (double x in new[] { 21.0, 31 })
            foreach (double z in new[] { -21.0, -14, -7, 0 })
                Put(Stuff.Column, x, y, z, 1, top - y, 1);
        // Gallery of portraits: screens to hide behind
        foreach (double z in new[] { 10.5, 19.5 }) Put(Stuff.DarkStone, 26, y, z, 6, 3.2, 0.6);
        foreach (var (x, z) in new[] { (19.0, 16.0), (33.0, 15.0), (26.0, 15.0) }) Put(Stuff.Armour, x, y, z, 1.1, 2.3, 1.1);
        // Balcony and galleries
        foreach (double x in new[] { -13.4, 13.4 }) Put(Stuff.Armour, x, y, -24.2, 1.1, 2.3, 1.1);
    }

    private void RoofFloor()
    {
        const double y = Roof;
        Floor(Stuff.Paving, y, new Rect(-HalfX - 0.5, -HalfZ - 0.5, HalfX + 0.5, HalfZ + 0.5));
        Name("roof", y, -37, -27, 37, 27, 20);
        Box(Stuff.Stone, -RidgeX, y, RidgeNorth, RidgeX, y + 2.4, RidgeSouth);
        // Battlements
        const double x = HalfX + 0.2, z = HalfZ + 0.2;
        Parapet(true, z, -x - 0.3, x + 0.3, y);
        Parapet(true, -z, -x - 0.3, x + 0.3, y);
        foreach (double side in new[] { -x, x })
        {
            Parapet(false, side, -TowerZ + 1.3, TowerZ - 1.3, y);
            Parapet(false, side, -z + 0.3, -TowerZ - 1.3, y);
            Parapet(false, side, TowerZ + 1.3, z - 0.3, y);
        }
        foreach (var (cx, cz) in new[] { (-29.0, -10.0), (-21.0, 8.0), (29.0, -10.0), (21.0, 8.0) }) Put(Stuff.Chimney, cx, y, cz, 2, 4.2, 1.4);
        foreach (var (cx, cz, h) in new[] { (-9.0, 16.0, 1.3), (-7.4, 16.2, 2.5), (9.0, 20.0, 1.3), (-30.0, 6.0, 1.3), (31.0, 9.0, 1.3), (25.0, -18.0, 1.3), (-24.0, -19.0, 1.3) })
            Put(Stuff.Crate, cx, y, cz, 1.5, h, 1.5);
    }

    private void Towers()
    {
        double[] sills = { Cellar, Main, Upper, Roof };
        foreach (double sx in new[] { -1.0, 1 })
            foreach (double sz in new[] { -1.0, 1 })
            {
                double x = sx * TowerX, z = sz * TowerZ, door = sx < 0 ? 0 : Math.PI;
                Add(new RoundWall(x, z, TowerInner, TowerOuter, 0, TowerTop, door, sills));
                Add(new RoundWall(x, z, 0, 1.2, 0, TowerTop, 0, Array.Empty<double>()));
                Add(new Spiral(x, z, 1.2, TowerInner, 0, Storey, door, 3));
                // The sill through both walls
                foreach (double y in sills)
                    if (y > 0) Box(Stuff.Paving, Math.Min(sx * 35.5, sx * 37), y - Slab, z - 1.3, Math.Max(sx * 35.5, sx * 37), y, z + 1.3);
                Box(Stuff.Planks, x - TowerInner, TowerTop - 0.4, z - TowerInner, x + TowerInner, TowerTop, z + TowerInner);
                Name("tower", 0, x - TowerOuter, z - TowerOuter, x + TowerOuter, z + TowerOuter, TowerTop);
            }
    }

    private void Dangerous()
    {
        // The chandeliers of the hall and the entrance
        foreach (double z in new[] { -16.5, 0, 19 }) Hang(Stuff.Chandelier, 0, Roof - Slab - 5.3, z, 2.6, 0.7);
        foreach (double sx in new[] { -1.0, 1 })
        {
            // Under the plinth, and at the garden wall
            Powder(sx * 12, 0, 27.6); Powder(sx * 13.1, 0, 27.6); Powder(sx * 30, 0, 59.5);
            // Ladders to the last windows of the front, and steps down inside
            double x = sx * 32, sill = Main + 1.3;
            Ladder(x, HalfZ + OuterWall / 2, 0, sill, Climb.North);
            Box(Stuff.Steps, x - 0.75, Main, Inside.Z1 - 0.7, x + 0.75, sill - 0.43, Inside.Z1);
            Box(Stuff.Steps, x - 0.75, Main, Inside.Z1 - 1.4, x + 0.75, sill - 0.86, Inside.Z1 - 0.7);
        }
        Powder(-24.5, Main, -3); Powder(18, Main, 22); Powder(-10, Cellar, 24.6); Powder(31, Upper, 22);
    }

    private void Garden()
    {
        // Front steps and the turrets at the gate
        Box(Stuff.Stone, -7, 0, HalfZ + 0.5, 7, Main - 0.02, 30);
        Box(Stuff.Paving, -7, Main - 0.02, HalfZ + 0.5, 7, Main, 30);
        Add(new Flight(-5, 30, 5, 41, 0, Main, Climb.North, true));
        foreach (double x in new[] { -6.9, 6.9 })
        {
            Box(Stuff.Rail, x - 0.12, Main, 28.9, x + 0.12, Main + 1, 30);
            Box(Stuff.Rail, Math.Min(x, Math.CopySign(5, x)), Main, 29.88, Math.Max(x, Math.CopySign(5, x)), Main + 1, 30.12);
        }
        foreach (double x in new[] { -8.6, 8.6 }) Add(new RoundWall(x, 27, 0, 2.2, 0, Roof + 3.5, 0, Array.Empty<double>()));

        const double t = 1.2;
        // Behind these there is nothing, so nothing breaks them; the besiegers' side can be shot to pieces
        Box(Stuff.Stone, -GardenX - t / 2, 0, GardenNorth - t / 2, GardenX + t / 2, GardenWall, GardenNorth + t / 2);
        foreach (double sx in new[] { -1.0, 1 })
        {
            Box(Stuff.Stone, sx * GardenX - t / 2, 0, GardenNorth + t / 2, sx * GardenX + t / 2, GardenWall, GardenSouth + t / 2);
            Box(Stuff.Stone, Math.Min(sx * 44.8, sx * (GardenX - t / 2)), 0, GardenSouth - t / 2, Math.Max(sx * 44.8, sx * (GardenX - t / 2)), GardenWall, GardenSouth + t / 2);
        }
        Wall(true, GardenSouth, -44.8, 44.8, 0, GardenWall, t, new Gap(0, Hole.Gate, 5, 0, 3.8, true));
        Name("garden", 0, -GardenX, GardenNorth, GardenX, GardenSouth, 4);

        Add(new RoundWall(0, 49.5, 2.6, 3.2, 0, 0.75, 0, Array.Empty<double>()));
        Add(new RoundWall(0, 49.5, 0, 0.5, 0, 2.6, 0, Array.Empty<double>()));
        foreach (double sx in new[] { -1.0, 1 })
        {
            foreach (double z in new[] { 35.0, 41, 47, 53 }) Put(Stuff.Hedge, sx * 22, 0, z, 22, 1.5, 1.4);
            foreach (double x in new[] { 45.0, 55 }) Put(Stuff.Hedge, sx * x, 0, 44, 1.4, 1.5, 16);
            foreach (double z in new[] { -6.0, 4 }) Put(Stuff.Hedge, sx * 52, 0, z, 1.4, 1.5, 7);
            foreach (double x in new[] { 12.0, 30 }) Put(Stuff.Hedge, sx * x, 0, -35, 12, 1.5, 1.4);
            Put(Stuff.Crate, sx * 40, 0, 6, 1.6, 1.4, 1.6);
            Put(Stuff.Crate, sx * 40, 0, 9.5, 1.6, 2.7, 1.6);
        }
    }


}
