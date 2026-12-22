using Artillery.Core;

/// <summary>Powder, hanging things, ladders, awnings and the outpost.</summary>
public class SiegeDangerTests
{
    private static SiegeMatch Two(SiegeMapId map) => new(3, new[] { ("A", SiegeSide.Attack, false), ("D", SiegeSide.Defence, false), ("B", SiegeSide.Attack, false) }, map);

    private static void Run(SiegeMatch m, double seconds) { for (int i = 0; i < seconds * 60; i++) m.Tick(); }

    private static int Find(SiegeMatch m, Func<Block, bool> which) => Enumerable.Range(0, m.World.Blocks.Count).First(i => which(m.World.Blocks[i]));

    /// <summary>One burst at a block from this place.</summary>
    private static void ShootAt(SiegeMatch m, Fighter f, Vec3 from, int block)
    {
        f.Body = new ArenaBody(from);
        for (int i = 0; i < 90 && m.World.Stands(block); i++)
        {
            var to = m.World.Blocks[block].Middle - f.Eye;
            f.Orders = new Orders(new Steps(0, 0, Math.Atan2(to.X, -to.Z)), Math.Atan2(to.Y, to.HorizontalLength), Fire: true);
            m.Tick();
        }
        f.Orders = new Orders(new Steps(0, 0, 0));
        Assert.False(m.World.Stands(block));
    }

    [Fact]
    public void PowderAtAWallOpensItKillsEnemiesAndComesBack()
    {
        var m = Two(SiegeMapId.Palace);
        var (a, d, b) = (m.Fighters[0], m.Fighters[1], m.Fighters[2]);
        int keg = Find(m, x => x.Stuff == Stuff.Powder && x.Min.Z > 26 && x.Min.X > 0), other = Find(m, x => x.Stuff == Stuff.Powder && x.Min.Z > 26 && x.Min.X > m.World.Blocks[keg].Max.X - 0.01);
        d.Body = new ArenaBody(new(12, 0, 30));
        b.Body = new ArenaBody(new(13, 0, 30));
        int bursts = 0, walls = 0;
        m.Burst += _ => bursts++;
        m.World.Changed += (i, fell) => { if (fell && m.World.Blocks[i] is { Repairable: true, Stuff: Stuff.Stone }) walls++; };
        ShootAt(m, a, new(9, 0, 37), keg);
        Run(m, 1);
        Assert.False(d.Alive);
        Assert.True(b.Alive); // of the same side
        Assert.Equal(1, a.Kills);
        Assert.False(m.World.Stands(other)); // one sets off the next
        Assert.Equal(2, bursts);
        Assert.True(walls >= 2, $"{walls} panels");
        Run(m, Balance.DangerBack);
        Assert.True(m.World.Stands(keg));
    }

    [Fact]
    public void WhoStandsAtTheirOwnPowderGoesWithIt()
    {
        var m = Two(SiegeMapId.Palace);
        var a = m.Fighters[0];
        ShootAt(m, a, new(12, 0, 30.5), Find(m, x => x.Stuff == Stuff.Powder && x.Min.Z > 26 && x.Min.X > 0));
        Run(m, 0.5);
        Assert.False(a.Alive);
        Assert.Equal(0, a.Kills);
    }

    [Theory]
    [InlineData(SiegeMapId.Palace, Stuff.Chandelier)]
    [InlineData(SiegeMapId.Monastery, Stuff.Bell)]
    [InlineData(SiegeMapId.Kasbah, Stuff.Chandelier)]
    [InlineData(SiegeMapId.Stronghold, Stuff.Load)]
    [InlineData(SiegeMapId.Town, Stuff.Load)]
    public void WhatHangsFallsOnWhoeverIsUnderIt(SiegeMapId map, Stuff stuff)
    {
        var m = Two(map);
        var (a, d) = (m.Fighters[0], m.Fighters[1]);
        int bell = Find(m, x => x.Stuff == stuff);
        var b = m.World.Blocks[bell];
        double floor = m.Under(b);
        // A free place under its edge
        var under = new Vec3(b.Middle.X + b.Size.X / 2, floor, b.Middle.Z);
        a.Body = new ArenaBody(under);
        m.Fighters[2].Body = new ArenaBody(new(30, 0, 100));
        d.Body = new ArenaBody(under + new Vec3(0, 0, 6));
        Assert.True(m.WorthIt(bell, d));
        Assert.False(m.WorthIt(bell, a));
        ShootAt(m, d, d.Body.Feet, bell);
        Assert.True(a.Alive); // it takes a moment to come down
        Run(m, 1.2);
        Assert.False(a.Alive);
        Assert.True(d.Alive);
        Run(m, Balance.DangerBack + 1);
        Assert.True(m.World.Stands(bell));
    }

    [Fact]
    public void LaddersAreClimbedSlowlyUpAndDown()
    {
        foreach (var id in Enum.GetValues<SiegeMapId>())
        {
            var world = SiegeMap.Create(id);
            foreach (int i in Enumerable.Range(0, world.Blocks.Count)) if (world.Blocks[i].Stuff == Stuff.Glass) world.Damage(i, 10);
            Assert.Contains(world.Flights, f => f.Ladder);
            foreach (var f in world.Flights.Where(f => f.Ladder))
            {
                double x = (f.X0 + f.X1) / 2, z = (f.Z0 + f.Z1) / 2;
                var (dx, dz, yaw) = f.Up switch { Climb.North => (0, 1, 0.0), Climb.South => (0, -1, Math.PI), Climb.West => (1, 0, -Math.PI / 2), _ => (-1, 0, Math.PI / 2) };
                double half = (dx != 0 ? f.X1 - f.X0 : f.Z1 - f.Z0) / 2;
                var body = new ArenaBody(new(x + dx * (half + 0.8), f.Y0, z + dz * (half + 0.8)));
                int ticks = 0;
                while (body.Feet.Y < f.Y1 - 0.05 && ticks++ < 600) body.Tick(world, new Steps(1, 0, yaw, Run: true));
                Assert.True(body.Feet.Y >= f.Y1 - 0.05, $"{id}: stuck on the ladder at {body.Feet}");
                Assert.InRange(ticks / 60.0, (f.Y1 - f.Y0) / 5, (f.Y1 - f.Y0) / 2);
                while (body.Feet.Y > f.Y0 + 0.05 && ticks++ < 1200) body.Tick(world, new Steps(-1, 0, yaw));
                Assert.True(body.Feet.Y <= f.Y0 + 0.05, $"{id}: does not come down from {body.Feet}");
            }
        }
    }

    /// <summary>The way up of the kasbah: crates, awning, roof.</summary>
    [Fact]
    public void AnAwningThrowsPeopleUpToTheRoofs()
    {
        var world = SiegeMap.Create(SiegeMapId.Kasbah);
        var cloth = world.Blocks.First(b => b.Stuff == Stuff.Awning && b.Min.X > 10 && b.Min.Z > 25);
        var body = new ArenaBody(new(cloth.Middle.X, cloth.Max.Y + 1, cloth.Middle.Z));
        bool flung = false;
        double top = 0;
        for (int i = 0; i < 300 && !(body.Grounded && body.Feet.Y > 5); i++)
        {
            body.Tick(world, new Steps(flung ? 1 : 0, 0, Math.PI / 2, Run: true));
            flung |= body.Velocity.Y > 10;
            top = Math.Max(top, body.Feet.Y);
        }
        Assert.True(top > SiegeMap.Storey + 0.3, $"only {top:0.0} m");
        Assert.Equal(SiegeMap.Storey, body.Feet.Y, 2);
        // Crouching one lands on it softly
        body = new ArenaBody(new(cloth.Middle.X, cloth.Max.Y + 1, cloth.Middle.Z));
        body.Tick(world, new Steps(0, 0, 0, Crouch: true));
        for (int i = 0; i < 120; i++) body.Tick(world, new Steps(0, 0, 0, Crouch: true));
        Assert.Equal(cloth.Max.Y, body.Feet.Y, 6);
        // From the ground: the low crate, the high one, the cloth
        var low = world.Blocks.First(b => b.Stuff == Stuff.Crate && Math.Abs(b.Max.Y - 1) < 0.01 && b.Middle.X > 0 && (b.Middle - cloth.Middle).HorizontalLength < 6);
        body = new ArenaBody(new(low.Middle.X, 0, low.Max.Z + 0.6));
        double best = 0;
        for (int i = 0; i < 400; i++)
        {
            // Jump up to the low crate, from it to the high one, then to the right onto the cloth
            bool high = body.Feet.Y > 1.9 || best > 2.2;
            double ahead = high ? Math.PI / 2 : 0;
            bool there = high && best < 2.2 && body.Grounded && body.Velocity.HorizontalLength > 0.5;
            bool over = best > 2.2 && body.Feet.X > cloth.Middle.X; // enough, now up and down on the spot
            body.Tick(world, new Steps(there || over ? 0 : 0.8, 0, ahead, Jump: body.Grounded && !there));
            best = Math.Max(best, body.Feet.Y);
        }
        Assert.True(best > SiegeMap.Storey + 1, $"only {best:0.0} m, ended at {body.Feet}");
    }

    [Fact]
    public void WhoeverHoldsTheOutpostComesBackThere()
    {
        foreach (var id in Enum.GetValues<SiegeMapId>())
        {
            var m = Two(id);
            var (a, d, b) = (m.Fighters[0], m.Fighters[1], m.Fighters[2]);
            var changes = new List<SiegeSide>();
            m.OutpostChanged += changes.Add;
            a.Body = new ArenaBody(m.World.Outpost.At + new Vec3(1.5, 0, 0));
            Run(m, Balance.OutpostSeconds / 2);
            Assert.InRange(m.OutpostTaken, 0.45, 0.55);
            // A defender in it stops everything
            d.Body = new ArenaBody(m.World.Outpost.At + new Vec3(-1.5, 0, 0));
            Run(m, 2);
            Assert.InRange(m.OutpostTaken, 0.45, 0.55);
            d.Body = new ArenaBody(m.World.Defence[0].Feet);
            Run(m, Balance.OutpostSeconds / 2 + 1);
            Assert.Equal(new[] { SiegeSide.Attack }, changes);
            b.Health = 0;
            b.RespawnIn = 0.01;
            Run(m, 0.1);
            Assert.True(m.World.Outpost.Spawns.Any(s => (s.Feet - b.Body.Feet).Length < 1), $"{id}: {b.Body.Feet}");
            // Taken back
            a.Body = new ArenaBody(m.World.Attack[0].Feet);
            b.Body = new ArenaBody(m.World.Attack[3].Feet);
            d.Body = new ArenaBody(m.World.Outpost.At + new Vec3(-1.5, 0, 0));
            Run(m, Balance.OutpostSeconds + 1);
            Assert.Equal(new[] { SiegeSide.Attack, SiegeSide.Defence }, changes);
        }
    }
}
