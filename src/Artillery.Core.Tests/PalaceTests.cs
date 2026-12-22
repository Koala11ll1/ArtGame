using Artillery.Core;

public class PalaceTests
{
    private static readonly Palace P = Opened();

    /// <summary>With every gate broken in, so that all of the map can be walked.</summary>
    private static Palace Opened()
    {
        var p = new Palace();
        for (int i = 0; i < p.Blocks.Count; i++)
            if (p.Blocks[i].Stuff == Stuff.Gate) p.Damage(i, 1e6);
        return p;
    }
    private const double Grid = 0.5;

    /// <summary>Every place a walking person can get to from here (no jumps; dropping down counts only when asked).</summary>
    private static HashSet<(int, int, int)> Walk(Vec3 from, bool drops = false)
    {
        var seen = new HashSet<(int, int, int)>();
        var todo = new Queue<Vec3>();
        void Visit(Vec3 p)
        {
            if (seen.Add(((int)Math.Round(p.X / Grid), (int)Math.Round(p.Y / 0.6), (int)Math.Round(p.Z / Grid)))) todo.Enqueue(p);
        }
        Visit(new(Math.Round(from.X / Grid) * Grid, from.Y, Math.Round(from.Z / Grid) * Grid));
        while (todo.Count > 0)
        {
            var p = todo.Dequeue();
            foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                // In short steps, like the body does
                double y = p.Y;
                bool ok = true;
                for (int i = 1; i <= 5 && ok; i++)
                {
                    double x = p.X + dx * Grid * i / 5, z = p.Z + dz * Grid * i / 5, px = x, pz = z;
                    ok = P.PushOut(ref px, ref pz, Balance.BodyRadius, y + Balance.StepUp, y + Balance.BodyHeight) && Math.Abs(px - x) + Math.Abs(pz - z) < 1e-9;
                    if (!ok) break;
                    double floor = P.FloorAt(x, z, y + Balance.StepUp);
                    ok = (drops || floor >= y - Balance.StepUp) && P.CeilingAt(x, z, 0.3, floor + 1) >= floor + Balance.BodyHeight;
                    y = floor;
                }
                if (ok) Visit(new(p.X + dx * Grid, y, p.Z + dz * Grid));
            }
        }
        return seen;
    }

    private static readonly HashSet<(int X, int Y, int Z)> Reached = Walk(P.Defence[0].Feet);
    private static bool CanReach(Vec3 p) => Reached.Contains(((int)Math.Round(p.X / Grid), (int)Math.Round(p.Y / 0.6), (int)Math.Round(p.Z / Grid)));

    [Fact]
    public void EverySpawnAndTheThroneAreJoinedOnFoot()
    {
        foreach (var s in P.Defence.Concat(P.Attack))
        {
            double x = s.Feet.X, z = s.Feet.Z;
            Assert.True(P.PushOut(ref x, ref z, Balance.BodyRadius, s.Feet.Y + 0.05, s.Feet.Y + Balance.BodyHeight) && x == s.Feet.X && z == s.Feet.Z, $"spawn stuck: {s.Feet}");
            Assert.True(CanReach(s.Feet), $"spawn cut off: {s.Feet}");
        }
        Assert.True(CanReach(Palace.Throne));
    }

    [Fact]
    public void EveryRoomCanBeWalkedAndIsMostlyOpen()
    {
        foreach (var r in P.Rooms)
        {
            var inside = Reached.Where(c => r.Holds(new(c.X * Grid, c.Y * 0.6, c.Z * Grid))).ToList();
            double area = inside.Select(c => (c.X, c.Z)).Distinct().Count() * Grid * Grid, whole = (r.Max.X - r.Min.X) * (r.Max.Z - r.Min.Z);
            Assert.True(area > whole * 0.2, $"{r.Key}: {area:0} of {whole:0} m²");
        }
    }

    [Fact]
    public void NobodyWalksOffTheMap()
    {
        Assert.All(Walk(P.Defence[0].Feet, drops: true), c =>
        {
            Assert.InRange(c.Item1 * Grid, -Palace.GardenX, Palace.GardenX);
            Assert.InRange(c.Item3 * Grid, Palace.GardenNorth, 104);
        });
    }

    /// <summary>A deathmatch room with one way in is a trap: closing any one doorway must not cut a room off.</summary>
    [Fact]
    public void EveryRoomHasTwoWaysIn()
    {
        foreach (var r in P.Rooms.Where(r => r.Key is not ("tower" or "garden" or "roof" or "camp")))
        {
            // Cells just outside the room that touch cells inside, joined into doorways
            var border = Reached.Where(c => !r.Holds(At(c)) && new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }
                .Any(d => Enumerable.Range(-1, 3).Any(h => Reached.Contains((c.X + d.Item1, c.Y + h, c.Z + d.Item2)) && r.Holds(At((c.X + d.Item1, c.Y + h, c.Z + d.Item2)))))).ToHashSet();
            int ways = 0;
            while (border.Count > 0)
            {
                ways++;
                var todo = new Queue<(int X, int Y, int Z)>(new[] { border.First() });
                border.Remove(todo.Peek());
                while (todo.Count > 0)
                {
                    var c = todo.Dequeue();
                    foreach (var o in border.Where(o => Math.Abs(o.X - c.X) <= 1 && Math.Abs(o.Y - c.Y) <= 1 && Math.Abs(o.Z - c.Z) <= 1).ToList())
                    {
                        border.Remove(o);
                        todo.Enqueue(o);
                    }
                }
            }
            Assert.True(ways >= 2, $"{r.Key}: {ways} way(s) in");
        }
        static Vec3 At((int X, int Y, int Z) c) => new(c.X * Grid, c.Y * 0.6, c.Z * Grid);
    }

    private static ArenaBody Go(ArenaBody b, double seconds, Func<ArenaBody, Steps> keys)
    {
        for (int i = 0; i < seconds * 60; i++) b.Tick(P, keys(b));
        return b;
    }

    [Fact]
    public void TheGrandStairsAndTheFrontStepsAreClimbed()
    {
        var b = Go(new ArenaBody(new(-14, Palace.Main, 24.6)), 3, _ => new Steps(1, 0, 0));
        Assert.Equal(Palace.Upper, b.Feet.Y, 2);
        b = Go(new ArenaBody(new(0, 0, 45)), 4, _ => new Steps(1, 0, 0, Run: true)); // up the steps, through the gate
        Assert.Equal(Palace.Main, b.Feet.Y, 2);
        Assert.True(b.Feet.Z < 26);
    }

    [Fact]
    public void ASpiralStairLeadsToTheRoof()
    {
        // Round the pillar, always along the tread
        double cx = -Palace.TowerX, cz = Palace.TowerZ;
        var b = new ArenaBody(new(cx + 3, 0, cz));
        for (int i = 0; i < 60 * 30 && b.Feet.Y < Palace.Roof - 0.01; i++)
        {
            double dx = b.Feet.X - cx, dz = b.Feet.Z - cz, r = Math.Sqrt(dx * dx + dz * dz), a = Math.Atan2(dz, dx) + Math.PI / 2 + (r - 3) * 0.5;
            b.Tick(P, new Steps(1, 0, Math.Atan2(Math.Cos(a), -Math.Sin(a))));
        }
        Assert.Equal(Palace.Roof, b.Feet.Y, 1);
    }

    [Fact]
    public void WallsRailsAndCeilingsHold()
    {
        // Runs east in the crypt: the wall between it and the smithy stops them, sliding on works
        var b = Go(new ArenaBody(new(12, 0, 2)), 3, _ => new Steps(1, 0, Math.PI / 2, Run: true));
        Assert.Equal(15.6 - Balance.BodyRadius, b.Feet.X, 2);
        b = Go(b, 1, _ => new Steps(1, 0, Math.PI / 4, Run: true));
        Assert.True(b.Feet.Z < -1);
        // A jump clears a crate but not a storey
        double top = 0;
        Go(new ArenaBody(new(0, 0, 14)), 2, x => { top = Math.Max(top, x.Feet.Y); return new Steps(0, 0, 0, Jump: true); });
        Assert.InRange(top, 1.0, 1.4);
        // Crouching under a low place and not getting up into it
        var low = new ArenaWorld();
        low.Add(new Block(Stuff.Stone, new(-1, 1.3, -5), new(1, 2, -1)));
        b = new ArenaBody(new(0, 0, 0));
        for (int i = 0; i < 90; i++) b.Tick(low, new Steps(1, 0, 0));
        Assert.True(b.Feet.Z > -1);
        for (int i = 0; i < 90; i++) b.Tick(low, new Steps(1, 0, 0, Crouch: true));
        Assert.True(b.Feet.Z < -2);
        b.Tick(low, new Steps(0, 0, 0));
        Assert.True(b.Crouched);
    }

    /// <summary>Ten people hammering random keys for a minute each: nobody ends up inside a wall or outside, twice the same.</summary>
    [Fact]
    public void RandomRunnersStayInTheOpenAndRepeat()
    {
        for (int who = 0; who < 10; who++)
        {
            var first = Run(who, check: true);
            Assert.Equal(first, Run(who, check: false));
        }

        static Vec3 Run(int who, bool check)
        {
            var rng = new Rng((ulong)who + 1);
            var b = new ArenaBody(P.Defence[who].Feet);
            var keys = new Steps();
            for (int i = 0; i < 3600; i++)
            {
                if (i % 40 == 0) keys = new Steps(rng.Range(-0.3, 1), rng.Range(-0.5, 0.5), rng.Range(0, 7), rng.Range(0, 1) < 0.6, rng.Range(0, 1) < 0.3, rng.Range(0, 1) < 0.1);
                b.Tick(P, keys);
                if (!check) continue;
                double x = b.Feet.X, z = b.Feet.Z;
                Assert.True(P.PushOut(ref x, ref z, Balance.BodyRadius - 0.02, b.Feet.Y + Balance.StepUp, b.Feet.Y + b.Height), $"runner {who} at {b.Feet}");
                Assert.True(Math.Abs(x - b.Feet.X) + Math.Abs(z - b.Feet.Z) < 0.01, $"runner {who} in a wall at {b.Feet}");
                Assert.True(b.Feet.Y >= 0 && b.Feet.Y < Palace.Roof + 5 && Math.Abs(x) < Palace.GardenX && z > Palace.GardenNorth && z < 104, $"runner {who} left: {b.Feet}");
            }
            return b.Feet;
        }
    }
}
