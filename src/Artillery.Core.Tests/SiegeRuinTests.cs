using Artillery.Core;

/// <summary>Any part of a castle can be brought down, and what loses its hold falls.</summary>
public class SiegeRuinTests
{
    public static TheoryData<SiegeMapId> Maps => new(Enum.GetValues<SiegeMapId>());
    private static IEnumerable<int> All(SiegeMap w) => Enumerable.Range(0, w.Blocks.Count);

    /// <summary>Everything that stands on the ground or on the rock is knocked out.</summary>
    private static List<Block> Level(SiegeMap w)
    {
        var rock = w.Blocks.Where(b => b.Strength <= 0).ToList();
        foreach (int i in All(w))
            if (w.Blocks[i].Strength > 0 && (w.Blocks[i].Min.Y < 0.05 || rock.Any(r => r.Touches(w.Blocks[i])))) w.Damage(i, 1e6);
        return rock;
    }

    [Theory, MemberData(nameof(Maps))]
    public void OnlyTheGroundNeverBreaks(SiegeMapId id)
    {
        var w = SiegeMap.Create(id);
        // Paving on the ground, and the rock the stronghold stands on with the steps cut in it
        Assert.All(w.Blocks.Where(b => b.Strength <= 0), b => Assert.True(b.Stuff == Stuff.Paving && (b.Max.Y < 0.1 || id == SiegeMapId.Stronghold) || b.Stuff is Stuff.DarkStone or Stuff.Stair && id == SiegeMapId.Stronghold, $"{b}"));
        Assert.Equal(w.Flights.Sum(ArenaWorld.PartsOf) + w.Rounds.Sum(r => ArenaWorld.SectorsOf(r) * ArenaWorld.RowsOf(r)) + w.Spirals.Sum(s => s.Turns * ArenaWorld.PartsPerTurn + 1), w.Blocks.Count(b => b.Shell));
    }

    [Theory, MemberData(nameof(Maps))]
    public void WithoutItsFootTheWholeCastleComesDown(SiegeMapId id)
    {
        var w = SiegeMap.Create(id);
        var rock = Level(w);
        Assert.Empty(All(w).Where(i => w.Stands(i) && w.Blocks[i] is { Strength: > 0, Stuff: not Stuff.Awning }).Select(i => w.Blocks[i]));
        // One can walk over what is left
        Assert.True(w.Sees(w.Attack[0].Feet + new Vec3(0, 1.5, 0), new(w.Attack[0].Feet.X, 1.5, -40)) || id == SiegeMapId.Stronghold);
        // And it is built up again from the ground
        int foot = All(w).First(i => w.Blocks[i] is { Repairable: true } b && b.Min.Y < 0.05), high = All(w).First(i => w.Blocks[i] is { Repairable: true } b && b.Min.Y > 8 && !rock.Any(r => r.Touches(b)));
        Assert.Equal(0, w.Mend(high, 1e6, true));
        Assert.True(w.Mend(foot, 1e6, true) > 0);
        Assert.True(w.Stands(foot));
    }

    [Theory, MemberData(nameof(Maps))]
    public void OneHoleDoesNotBringDownTheHouse(SiegeMapId id)
    {
        var w = SiegeMap.Create(id);
        int worst = 0;
        // One ball after another into places all over the frame, each time into a whole castle
        foreach (int i in All(w).Where(i => w.Blocks[i] is { Frame: true, Strength: > 0 } or { Repairable: true }).Where((_, n) => n % 97 == 0).ToList())
        {
            int fell = 0;
            void Count(int _, bool gone) { if (gone) fell++; }
            w.Changed += Count;
            w.Damage(i, 1e6);
            w.Changed -= Count;
            worst = Math.Max(worst, fell);
            foreach (int o in All(w)) if (!w.Stands(o)) w.Set(new WallState(o, w.Blocks[o].Strength, true));
        }
        Assert.InRange(worst, 1, 40);
    }

    [Fact]
    public void TheThroneFallsWithItsFloorAndIsTakenBelow()
    {
        var m = new SiegeMatch(1, new[] { ("d", SiegeSide.Defence, false), ("a", SiegeSide.Attack, false) });
        var (d, a) = (m.Fighters[0], m.Fighters[1]);
        var top = m.World.Throne;
        d.Body = new ArenaBody(top);
        a.Body = new ArenaBody(new(0, 0, 90));
        m.Tick();
        Assert.True(m.AtThrone(d));
        m.World.Blast(top, 1e6, 0.5);
        for (int i = 0; i < 120; i++) m.Tick();
        Assert.True(m.World.ThroneNow.Y < 0.1);
        Assert.True(d.Body.Feet.Y < 0.1 && d.Body.Grounded, $"{d.Body.Feet}");
        Assert.True(m.AtThrone(d));
        // Whoever stands above it does not hold it any more
        d.Body = new ArenaBody(top + new Vec3(6, 0, 0));
        a.Body = new ArenaBody(top with { Y = 0.1 });
        for (int i = 0; i < 60; i++) m.Tick();
        Assert.False(m.AtThrone(d));
        Assert.True(m.Capture > 0);
    }

    [Theory, MemberData(nameof(Maps))]
    public void PathsLeadOverTheGroundUnderTheWalls(SiegeMapId id)
    {
        // What the host works out ahead in the lobby is the same thing the battle uses
        SiegePaths.Prepare(id);
        var (paths, w) = (SiegePaths.Of(id), SiegeMap.Create(id));
        Assert.Same(paths, SiegePaths.Of(id));
        Level(w);
        var way = paths.To(w, paths.Near(w.ThroneNow), false);
        Assert.All(w.Attack, s => Assert.True(paths.Near(s.Feet, way) >= 0, $"{s.Feet}"));
    }

    [Fact]
    public void PillarsCarryTheCeiling()
    {
        var w = new Palace();
        int Ceiling() => All(w).Count(i => w.Stands(i) && w.Blocks[i] is { Stuff: Stuff.Paving, Frame: true } b && Math.Abs(b.Max.Y - Palace.Roof) < 0.01 && Math.Abs(b.Middle.X) < 14 && b.Middle.Z is > -24 and < 8);
        int before = Ceiling();
        foreach (int i in All(w).Where(i => w.Blocks[i] is { Stuff: Stuff.Column } b && Math.Abs(b.Middle.X) is > 10 and < 12 && b.Min.Y >= Palace.Main && b.Min.Y < Palace.Main + 1).ToList()) w.Damage(i, 1e6);
        Assert.True(Ceiling() < before, $"{Ceiling()} of {before}");
        // A chandelier falls with what it hangs from
        w = new Palace();
        int lamp = All(w).First(i => w.Blocks[i].Stuff == Stuff.Chandelier);
        w.Blast(w.Blocks[lamp].Middle with { Y = Palace.Roof - 0.2 }, 1e6, 0.6);
        Assert.False(w.Stands(lamp));
    }

    [Fact]
    public void ACannonFallsWithTheRoofAndItsGunnerLetsGo()
    {
        var m = new SiegeMatch(1, new[] { ("d", SiegeSide.Defence, false), ("a", SiegeSide.Attack, false) });
        var (d, gun) = (m.Fighters[0], m.Cannons[0]);
        var foot = gun.At.Foot;
        d.Body = new ArenaBody(foot + new Vec3(0, 0, -1.6));
        d.Orders = d.Orders with { Use = true };
        m.Tick();
        Assert.Equal(d.Id, gun.Gunner);
        m.World.Blast(foot, 1e6, 0.5);
        m.Tick();
        Assert.Equal(-1, gun.Gunner);
        // On the shelf in the bedroom below
        Assert.InRange(gun.At.Foot.Y, Palace.Upper, Palace.Roof - 2);
    }

    [Fact]
    public void ABreachInATowerIsAWayInAndAShotAwayStairIsAGap()
    {
        var w = new Palace();
        int tower = Enumerable.Range(0, w.Rounds.Count).First(i => w.Rounds[i].DoorSills.Length > 0 && w.Rounds[i].X < 0 && w.Rounds[i].Z > 0);
        var r = w.Rounds[tower];
        // From the west, away from the door
        var from = new Vec3(r.X - 9, 0, r.Z);
        Vec3 Walk() { var b = new ArenaBody(from); for (int i = 0; i < 120; i++) b.Tick(w, new Steps(1, 0, Math.PI / 2)); return b.Feet; }
        Assert.True(Walk().X < r.X - r.Outer);
        Assert.NotNull(w.Ray(from + new Vec3(0, 1.2, 0), new(1, 0, 0), 5));
        foreach (int i in All(w).Where(i => w.ShapeOf(i) is { Kind: ShapeKind.Round } p && p.Shape == tower && w.Blocks[i].DistanceTo(new(r.X - 5.4, 1.2, r.Z)) < 0.01).ToList()) w.Damage(i, 1e6);
        Assert.Null(w.Ray(from + new Vec3(0, 1.2, 0), new(1, 0, 0), 5));
        Assert.True(Walk().X > r.X - r.Inner, $"{Walk()}");

        var f = w.Flights.First(f => !f.Ladder && f.Y1 == Palace.Main && f.X0 > 0);
        int stair = w.Flights.ToList().IndexOf(f);
        double x = (f.X0 + f.X1) / 2, z = (f.Z0 + f.Z1) / 2;
        Assert.True(w.FloorAt(x, z, 4) > 2);
        w.Damage(All(w).First(i => w.ShapeOf(i) is { Kind: ShapeKind.Flight, Sub: 1 } p && p.Shape == stair), 1e6);
        Assert.True(w.FloorAt(x, z, 4) < 0.1);
    }

    [Theory, MemberData(nameof(Maps))]
    public void BotsTakeTheThroneInTheRuins(SiegeMapId id)
    {
        // Against one who only stands there: who wins a battle in the open is another matter
        var m = new SiegeMatch(5, Enumerable.Range(0, 13).Select(i => ($"b{i}", i == 0 ? SiegeSide.Defence : SiegeSide.Attack, i > 0)).ToArray(), map: id);
        Level(m.World);
        for (int t = 0; t < 60 * 150 && m.Winner == null; t++) m.Tick();
        Assert.Equal(SiegeSide.Attack, m.Winner);
    }

    /// <summary>People run about while the castle is shot to pieces round them: nobody ends up inside a wall or off the map.</summary>
    [Theory, MemberData(nameof(Maps))]
    public void RunnersInARuinStayFree(SiegeMapId id)
    {
        var w = SiegeMap.Create(id);
        var rng = new Rng(11);
        var people = w.Defence.Concat(w.Attack).Select(s => (Body: new ArenaBody(s.Feet), Yaw: s.Yaw)).ToArray();
        for (int t = 0; t < 1500; t++)
        {
            if (t % 5 == 0)
            {
                var b = w.Blocks[rng.NextInt(w.Blocks.Count)];
                w.Blast(b.Middle + new Vec3(rng.Range(-1, 1), rng.Range(-1, 1), rng.Range(-1, 1)), 900, 4.5);
            }
            for (int i = 0; i < people.Length; i++)
            {
                if ((t + i * 7) % 40 == 0) people[i].Yaw = rng.Range(0, Math.Tau);
                people[i].Body.Tick(w, new Steps(1, 0, people[i].Yaw, true, (t + i) % 50 == 0));
            }
        }
        foreach (var (b, _) in people)
        {
            Assert.InRange(b.Feet.X, -SiegeMap.EdgeX, SiegeMap.EdgeX);
            Assert.InRange(b.Feet.Z, SiegeMap.EdgeNorth, SiegeMap.EdgeSouth);
            Assert.InRange(b.Feet.Y, 0, 40);
            Assert.DoesNotContain(All(w), i => w.Stands(i) && w.Blocks[i] is { Shell: false } k && k.DistanceTo(b.Feet + new Vec3(0, 0.9, 0)) < 0.05);
        }
        Assert.True(All(w).Count(i => !w.Stands(i)) > 200);
    }
}
