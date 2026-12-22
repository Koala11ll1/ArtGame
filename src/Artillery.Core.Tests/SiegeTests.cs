using Artillery.Core;
using Xunit.Abstractions;

public class SiegeTests(ITestOutputHelper log)
{
    private static SiegeMatch Two(SiegeSide first = SiegeSide.Defence) => new(1, new[] { ("A", first, false), ("B", first == SiegeSide.Attack ? SiegeSide.Defence : SiegeSide.Attack, false) });

    private static int BlockAt(ArenaWorld w, Vec3 p) => Enumerable.Range(0, w.Blocks.Count).First(i => w.Blocks[i].Repairable && w.Blocks[i].DistanceTo(p) == 0);

    private static void Put(Fighter f, Vec3 at, double yaw, double pitch = 0)
    {
        f.Body = new ArenaBody(at);
        f.Orders = new Orders(new Steps(0, 0, yaw), pitch);
    }

    private static void Run(SiegeMatch m, double seconds)
    {
        for (int i = 0; i < seconds * 60; i++) m.Tick();
    }

    [Fact]
    public void ABallOpensAWallAndAPersonWalksThrough()
    {
        var w = new Palace();
        int wall = BlockAt(w, new(5, 1, Palace.GardenSouth));
        var b = new ArenaBody(new(5, 0, 62));
        for (int i = 0; i < 120; i++) b.Tick(w, new Steps(1, 0, 0));
        Assert.True(b.Feet.Z > Palace.GardenSouth);
        Assert.NotNull(w.Ray(new(5, 1.6, 70), new(0, 0, -1), 20));
        Assert.True(w.Damage(wall, 1e4));
        Assert.Null(w.Ray(new(5, 1.6, 70), new(0, 0, -1), 20));
        for (int i = 0; i < 120; i++) b.Tick(w, new Steps(1, 0, 0));
        Assert.True(b.Feet.Z < Palace.GardenSouth - 1);
    }

    [Fact]
    public void WhatNothingHoldsFalls()
    {
        var w = new Palace();
        // Merlons stand on the parapet
        int merlon = Enumerable.Range(0, w.Blocks.Count).First(i => w.Blocks[i].Stuff == Stuff.Merlon && Math.Abs(w.Blocks[i].Middle.X) < 5); // away from the turrets
        var m = w.Blocks[merlon];
        foreach (int i in Enumerable.Range(0, w.Blocks.Count))
            if (w.Blocks[i].Repairable && w.Blocks[i].Stuff == Stuff.Stone && Math.Abs(w.Blocks[i].Max.Y - m.Min.Y) < 0.01 && w.Blocks[i].Touches(m)) w.Damage(i, 1e4);
        Assert.False(w.Stands(merlon));
        // The upper half of the garden wall hangs on its neighbours, but not over a long gap
        int top = BlockAt(w, new(30, 4, Palace.GardenSouth));
        foreach (double x in new[] { 24.0, 27, 30, 33, 36 }) w.Damage(BlockAt(w, new(x, 1, Palace.GardenSouth)), 1e4);
        Assert.False(w.Stands(top));
        // Nothing hangs in the air at the start
        w = new Palace();
        Assert.All(Enumerable.Range(0, w.Blocks.Count).Where(i => w.Blocks[i].Strength > 0), i => Assert.True(w.Held(i), $"{w.Blocks[i]}"));
    }

    [Fact]
    public void DefendersRebuildForStoneAndNotIntoPeople()
    {
        var m = Two();
        var (d, a) = (m.Fighters[0], m.Fighters[1]);
        var at = new Vec3(5, 1, Palace.GardenSouth);
        int wall = BlockAt(m.World, at);
        m.World.Damage(wall, 1e4);
        Put(d, new(5, 0, 55.5), Math.PI);
        d.Orders = d.Orders with { Mend = true };
        Put(a, new(5, 0, Palace.GardenSouth), 0); // the enemy stands in the hole
        double stone = m.Stone;
        Run(m, 6);
        Assert.False(m.World.Stands(wall));
        Put(a, new(5, 0, 80), 0);
        Run(m, 4);
        Assert.True(m.World.Stands(wall));
        Assert.Equal(m.World.Blocks[wall].Strength, m.World.StrengthOf(wall), 3);
        Assert.Equal(stone - m.World.Blocks[wall].Strength + Balance.StonePerSecond * 10, m.Stone, 0);
        // The besiegers cannot
        m.World.Damage(wall, 100);
        Put(a, new(5, 0, 60.5), 0);
        a.Orders = a.Orders with { Mend = true };
        Put(d, new(40, 0, 0), 0);
        Run(m, 1);
        Assert.Equal(m.World.Blocks[wall].Strength - 100, m.World.StrengthOf(wall), 3);
    }

    [Fact]
    public void RiflesHurtOnlyTheEnemyInSight()
    {
        var m = Two();
        var (d, a) = (m.Fighters[0], m.Fighters[1]);
        Put(d, new(0, 0, 80), Math.PI);
        Put(a, new(0, 0, 86.0), 0);
        d.Orders = d.Orders with { Fire = true, Pitch = -0.05 };
        Run(m, 1);
        Assert.False(a.Alive);
        Assert.Equal(1, d.Kills);
        Assert.InRange(d.Rounds, 15, Balance.Magazine - 5);
        Run(m, Balance.RespawnWave + Balance.RespawnMin);
        Assert.True(a.Alive);
        // A wall in between stops the bullets
        Put(d, new(5, 0, 55), Math.PI);
        Put(a, new(5, 0, 62), 0);
        d.Orders = d.Orders with { Fire = true };
        Run(m, 5);
        Assert.Equal(Balance.BodyHealth, a.Health);
    }

    [Fact]
    public void ACannonIsTakenAimedFiredAndLeft()
    {
        var m = Two(SiegeSide.Attack);
        var (a, d) = (m.Fighters[0], m.Fighters[1]);
        Put(d, new(-26, Palace.Roof, 0), 0);
        var gun = m.Cannons[5];
        Put(a, gun.At.Foot + new Vec3(0, 0, 1.6), 0);
        var gate = m.World.Blocks[BlockAt(m.World, new(-1, 1, Palace.GardenSouth))];
        a.Orders = a.Orders with { Use = true };
        m.Tick();
        Assert.Equal(a.Id, gun.Gunner);
        var to = gate.Middle - gun.Pivot;
        a.Orders = new Orders(new Steps(1, 0, Math.Atan2(to.X, -to.Z)), SiegeMatch.PitchFor(gun.Pivot, gate.Middle)!.Value, Fire: true);
        int bursts = 0;
        m.Burst += p => { bursts++; Assert.True(gate.DistanceTo(p) < 0.5, $"{p}"); };
        Run(m, 1);
        Assert.Equal(0, bursts);
        Run(m, Balance.CannonsReadyIn);
        Assert.Equal(1, bursts);
        Run(m, Balance.CannonReload);
        Assert.Equal(2, bursts);
        // The gate takes three balls
        int leaf = BlockAt(m.World, new(-1, 1, Palace.GardenSouth));
        Assert.True(m.World.Stands(leaf));
        Run(m, Balance.CannonReload);
        Assert.Equal(3, bursts);
        Assert.False(m.World.Stands(leaf));
        a.Orders = new Orders(default, Use: true);
        m.Tick();
        Assert.Equal(-1, gun.Gunner);
        // The defenders' cannon is not for them
        Put(a, m.Cannons[2].At.Foot + new Vec3(0, 0, -1.6), 0);
        a.Orders = a.Orders with { Use = true };
        m.Tick();
        Assert.Equal(-1, a.Cannon);
    }

    [Fact]
    public void RoofCannonsReachTheCampOverTheirOwnParapet()
    {
        foreach (int i in new[] { 0, 1 })
            foreach (double x in new[] { -20.0, 0, 20 })
            {
                var m = Two();
                var d = m.Fighters[0];
                Put(m.Fighters[1], new(-40, 0, 100), 0);
                var gun = m.Cannons[i];
                Put(d, gun.At.Foot + new Vec3(0, 0, -1.6), Math.PI);
                d.Orders = d.Orders with { Use = true };
                m.Tick();
                var to = new Vec3(x, 0, 80);
                d.Orders = new Orders(new Steps(0, 0, Math.Atan2(to.X - gun.Pivot.X, -(to.Z - gun.Pivot.Z))), SiegeMatch.PitchFor(gun.Pivot, to)!.Value, Fire: true);
                Vec3? burst = null;
                m.Burst += p => burst ??= p;
                Run(m, Balance.CannonsReadyIn + 3);
                Assert.True(burst is { } b && Vec3.HorizontalDistance(b, to) < 3, $"gun {i} to {x}: {burst}");
            }
    }

    [Fact]
    public void TheThroneIsTakenOnlyWhenNoDefenderIsNear()
    {
        var m = Two();
        var (d, a) = (m.Fighters[0], m.Fighters[1]);
        Put(a, m.World.Throne, 0);
        Put(d, m.World.Throne + new Vec3(2, 0, 2), 0);
        Run(m, 3);
        Assert.True(m.Contested);
        Assert.Equal(0, m.Capture);
        Put(d, new(-26, Palace.Roof, 0), 0);
        Run(m, Balance.CaptureSeconds - 1);
        Assert.Null(m.Winner);
        Run(m, 1.5);
        Assert.Equal(SiegeSide.Attack, m.Winner);
    }

    [Fact]
    public void TheClockIsOnTheDefendersSide()
    {
        var m = Two();
        Run(m, Balance.SiegeSeconds + 1);
        Assert.Equal(SiegeSide.Defence, m.Winner);
    }

    /// <summary>Whole matches of bots: both sides fight, walls fall and are rebuilt, the same seed plays out the same.</summary>
    [Fact]
    public void BotsPlayWholeSieges()
    {
        int rebuilt = 0, broken = 0;
        SiegeMatch Bots(ulong seed) => new(seed, Enumerable.Range(0, Balance.FightersPerSide * 2).Select(i => ($"bot {i}", i % 2 == 0 ? SiegeSide.Attack : SiegeSide.Defence, true)));
        SiegeMatch Play(ulong seed, List<string>? notes)
        {
            var m = Bots(seed);
            int fallen = 0, back = 0, balls = 0;
            double inside = -1;
            m.World.Changed += (_, broke) => { if (broke) fallen++; else back++; };
            m.CannonFired += _ => balls++;
            double worst = 0;
            while (m.Winner == null)
            {
                long t = System.Diagnostics.Stopwatch.GetTimestamp();
                m.Tick();
                worst = Math.Max(worst, System.Diagnostics.Stopwatch.GetElapsedTime(t).TotalMilliseconds);
                if (inside < 0 && m.Fighters.Any(f => f.Side == SiegeSide.Attack && f.Body.Feet.Y > 5 && f.Body.Feet.Z < 25)) inside = Balance.SiegeSeconds - m.TimeLeft;
            }
            lock (notes!) notes.Add($"{seed}: {m.Winner} after {Balance.SiegeSeconds - m.TimeLeft:0} s, inside at {inside:0} s, kills A {m.Fighters.Where(f => f.Side == SiegeSide.Attack).Sum(f => f.Kills)}"
                + $" D {m.Fighters.Where(f => f.Side == SiegeSide.Defence).Sum(f => f.Kills)}, balls {balls}, fallen {fallen}, rebuilt {back}, stone {m.Stone:0}, longest tick {worst:0.0} ms");
            Assert.True(fallen > 10 && balls > 5, $"{seed}: {fallen} {balls}");
            Interlocked.Add(ref rebuilt, back);
            if (inside > 0) Interlocked.Increment(ref broken);
            return m;
        }
        var notes = new List<string>();
        try
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            Parallel.ForEach(new ulong[] { 2, 5, 9, 13 }, seed => Play(seed, notes));
            Assert.True(rebuilt > 10 && broken == 4, $"rebuilt {rebuilt}, broken into {broken}");
            notes.Add($"{watch.ElapsedMilliseconds} ms");
            var (x, y) = (Bots(1), Bots(1));
            Run(x, 60);
            Run(y, 60);
            Assert.Equal(x.World.Version, y.World.Version);
            Assert.Equal(x.Fighters.Select(f => f.Body.Feet), y.Fighters.Select(f => f.Body.Feet));
        }
        finally { foreach (string n in notes) log.WriteLine(n); }
    }

    /// <summary>Bots are all over the castle: they do not walk in one heap, stand about or know only the way to the throne.</summary>
    [Fact]
    public void BotsSpreadOverTheCastle()
    {
        var notes = new System.Collections.Concurrent.ConcurrentBag<string>();
        Parallel.ForEach(new ulong[] { 3, 4, 8 }, seed =>
        {
            var m = SiegeMatch.WithBots(seed, []);
            var was = m.Fighters.Select(f => f.Body.Feet).ToArray();
            var rooms = new[] { new HashSet<string>(), new HashSet<string>() };
            var heap = new int[2];
            var idle = new int[2];
            var all = new int[2];
            for (int s = 0; s < 300 && m.Winner == null; s++)
            {
                Run(m, 1);
                foreach (var f in m.Fighters.Where(f => f.Alive && f.Cannon < 0))
                {
                    int side = (int)f.Side;
                    all[side]++;
                    if (m.Fighters.Any(o => o != f && o.Alive && o.Side == f.Side && (o.Body.Feet - f.Body.Feet).Length < 1.6)) heap[side]++;
                    if ((f.Body.Feet - was[f.Id]).Length < 1) idle[side]++;
                    if (m.World.RoomAt(f.Body.Feet) is { } r) rooms[side].Add(r.Key);
                    was[f.Id] = f.Body.Feet;
                }
            }
            for (int side = 0; side < 2; side++)
                if (heap[side] > all[side] * 0.45 || idle[side] > all[side] * 0.35 || rooms[side].Count < 8)
                    notes.Add($"{seed} {(SiegeSide)side}: {100 * heap[side] / all[side]}% in a heap, {100 * idle[side] / all[side]}% standing, {rooms[side].Count} rooms");
        });
        Assert.True(notes.IsEmpty, string.Join("; ", notes));
    }

    /// <summary>On every map the bots find their way to the throne, and walls fall and are mended.</summary>
    [Fact]
    public void BotsReachTheThroneOnEveryMap()
    {
        var notes = new System.Collections.Concurrent.ConcurrentBag<string>();
        Parallel.ForEach(Enum.GetValues<SiegeMapId>(), new ParallelOptions { MaxDegreeOfParallelism = 3 }, map =>
        {
            var m = new SiegeMatch(7, Enumerable.Range(0, Balance.FightersPerSide * 2).Select(i => ($"bot {i}", i % 2 == 0 ? SiegeSide.Attack : SiegeSide.Defence, true)), map);
            int fallen = 0;
            bool reached = false;
            m.World.Changed += (_, broke) => { if (broke) fallen++; };
            while (m.Winner == null && !(reached && fallen > 10))
            {
                m.Tick();
                reached |= m.Fighters.Any(f => f.Alive && f.Side == SiegeSide.Attack && m.AtThrone(f));
            }
            if (!reached || fallen <= 10) notes.Add($"{map}: at the throne {reached}, fallen {fallen}");
        });
        Assert.True(notes.IsEmpty, string.Join("; ", notes));
    }
}
