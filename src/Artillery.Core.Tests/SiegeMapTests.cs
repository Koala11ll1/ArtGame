using Artillery.Core;

/// <summary>What every map of the siege must be like.</summary>
public class SiegeMapTests
{
    private const double Grid = 0.5;

    /// <summary>Every place a walking person can get to from here (no jumps; dropping down counts only when asked).</summary>
    private static HashSet<(int, int, int)> Walk(SiegeMap P, Vec3 from, bool drops = false)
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

    private sealed record Walked(SiegeMap Map, HashSet<(int X, int Y, int Z)> Reached);
    private static readonly Lazy<Walked>[] All = Enum.GetValues<SiegeMapId>().Select(id => new Lazy<Walked>(() =>
    {
        // With every gate broken in, so that all of the map can be walked
        var p = SiegeMap.Create(id);
        for (int i = 0; i < p.Blocks.Count; i++)
            if (p.Blocks[i].Stuff == Stuff.Gate) p.Damage(i, 1e6);
        return new Walked(p, Walk(p, p.Defence[0].Feet));
    })).ToArray();
    public static TheoryData<SiegeMapId> Maps => new(Enum.GetValues<SiegeMapId>());

    [Theory, MemberData(nameof(Maps))]
    public void EverySpawnAndTheThroneAreJoinedOnFoot(SiegeMapId id)
    {
        var (P, Reached) = All[(int)id].Value;
        bool CanReach(Vec3 p) => Reached.Contains(((int)Math.Round(p.X / Grid), (int)Math.Round(p.Y / 0.6), (int)Math.Round(p.Z / Grid)));
        var bad = new List<string>();
        if (!CanReach(new(Math.Round(P.Outpost.At.X * 2) / 2, P.Outpost.At.Y, Math.Round(P.Outpost.At.Z * 2) / 2))) bad.Add("outpost");
        Assert.True(P.Outpost.Spawns.Count >= 12);
        // Every ladder leads somewhere
        foreach (var f in P.Flights.Where(f => f.Ladder))
        {
            double x = (f.X0 + f.X1) / 2, z = (f.Z0 + f.Z1) / 2;
            var (dx, dz) = f.Up switch { Climb.North => (0.0, -1.0), Climb.South => (0, 1), Climb.West => (-1, 0), _ => (1, 0) };
            double far = (dx != 0 ? f.X1 - f.X0 : f.Z1 - f.Z0) / 2 + 0.7;
            if (P.Blocks.Any(b => b.Stuff == Stuff.Glass && b.DistanceTo(new(x + dx * far, f.Y1 + 1, z + dz * far)) < 0.5)) continue; // a window
            if (!Reached.Any(r => Math.Abs(r.X * Grid - x - dx * far) < 0.6 && Math.Abs(r.Z * Grid - z - dz * far) < 0.6 && Math.Abs(r.Y * 0.6 - f.Y1) < 0.4)) bad.Add($"ladder to nowhere at {x} {z}");
            if (!Reached.Any(r => Math.Abs(r.X * Grid - x) < 0.6 && Math.Abs(r.Z * Grid - z) < 0.6 && Math.Abs(r.Y * 0.6 - (f.Y0 + f.Y1) / 2) < 0.8)) bad.Add($"nobody can climb the ladder at {x} {z}");
        }
        foreach (var b in P.Blocks.Where(b => b.Heavy || b.Stuff == Stuff.Powder))
            if (P.Blocks.Any(o => o != b && !o.Shell && b.Min.X < o.Max.X - 0.01 && b.Max.X > o.Min.X + 0.01 && b.Min.Y < o.Max.Y - 0.03 && b.Max.Y > o.Min.Y + 0.01 && b.Min.Z < o.Max.Z - 0.01 && b.Max.Z > o.Min.Z + 0.01)
                || P.Rounds.Any(r => Vec3.HorizontalDistance(b.Middle, new(r.X, 0, r.Z)) is var d && d < r.Outer + b.Size.X / 2 && d > r.Inner && b.Min.Y < r.Y1)) bad.Add($"{b.Stuff} stands in something: {b.Middle}");
        foreach (var s in P.Defence.Concat(P.Attack).Concat(P.Outpost.Spawns))
        {
            double x = s.Feet.X, z = s.Feet.Z;
            if (!P.PushOut(ref x, ref z, Balance.BodyRadius, s.Feet.Y + 0.05, s.Feet.Y + Balance.BodyHeight) || x != s.Feet.X || z != s.Feet.Z) bad.Add($"spawn stuck: {s.Feet}");
            if (!CanReach(s.Feet)) bad.Add($"spawn cut off: {s.Feet}");
        }
        if (!CanReach(P.Throne)) bad.Add("throne");
        foreach (var c in P.Cannons)
        {
            var behind = c.Foot - SiegeMatch.Direction(c.Yaw, 0) * 1.6;
            double x = behind.X, z = behind.Z;
            if (!P.PushOut(ref x, ref z, Balance.BodyRadius, c.Foot.Y + 0.05, c.Foot.Y + Balance.BodyHeight) || x != behind.X || z != behind.Z) bad.Add($"no room at cannon {c.Foot}");
            if (!CanReach(new(Math.Round(behind.X * 2) / 2, behind.Y, Math.Round(behind.Z * 2) / 2))) bad.Add($"no way to cannon {c.Foot}");
        }
        foreach (var post in P.Posts) if (!Reached.Any(r => Math.Abs(r.X * Grid - post.X) < 1.1 && Math.Abs(r.Z * Grid - post.Z) < 1.1 && Math.Abs(r.Y * 0.6 - post.Y) < 0.7)) bad.Add($"post {post}");
        Assert.True(bad.Count == 0, string.Join("\n", bad));
    }

    [Theory, MemberData(nameof(Maps))]
    public void EveryRoomCanBeWalkedAndIsMostlyOpen(SiegeMapId id)
    {
        var (P, Reached) = All[(int)id].Value;
        var bad = new List<string>();
        foreach (var r in P.Rooms)
        {
            var inside = Reached.Where(c => r.Holds(new(c.X * Grid, c.Y * 0.6, c.Z * Grid))).ToList();
            double area = inside.Select(c => (c.X, c.Z)).Distinct().Count() * Grid * Grid, whole = (r.Max.X - r.Min.X) * (r.Max.Z - r.Min.Z);
            if (area < whole * 0.2) bad.Add($"{r.Key} {r.Min}: {area:0} of {whole:0} m²");
        }
        Assert.True(bad.Count == 0, string.Join("\n", bad));
    }

    [Theory, MemberData(nameof(Maps))]
    public void NobodyWalksOffTheMap(SiegeMapId id)
    {
        var (P, Reached) = All[(int)id].Value;
        Assert.All(Walk(P, P.Defence[0].Feet, drops: true), c =>
        {
            Assert.InRange(c.Item1 * Grid, -SiegeMap.EdgeX, SiegeMap.EdgeX);
            Assert.InRange(c.Item3 * Grid, SiegeMap.EdgeNorth, SiegeMap.EdgeSouth);
        });
    }

    private static readonly string[] Outdoors = ["tower", "garden", "roof", "camp", "market", "streets", "lower_ward", "middle_ward", "upper_ward"];

    /// <summary>A deathmatch room with one way in is a trap: closing any one doorway must not cut a room off.</summary>
    [Theory, MemberData(nameof(Maps))]
    public void EveryRoomHasTwoWaysIn(SiegeMapId id)
    {
        var (P, Reached) = All[(int)id].Value;
        var bad = new List<string>();
        foreach (var r in P.Rooms.Where(r => !Outdoors.Contains(r.Key)))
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
            if (ways < 2) bad.Add($"{r.Key} {r.Min}: {ways} way(s) in");
        }
        Assert.True(bad.Count == 0, string.Join("\n", bad));
        static Vec3 At((int X, int Y, int Z) c) => new(c.X * Grid, c.Y * 0.6, c.Z * Grid);
    }

    /// <summary>Nothing hangs in the air at the start: it would fall with the first shot near it.</summary>
    [Theory, MemberData(nameof(Maps))]
    public void EveryWallHasAFootingAndEveryBlockFitsTheMessages(SiegeMapId id)
    {
        var p = SiegeMap.Create(id);
        var loose = Enumerable.Range(0, p.Blocks.Count).Where(i => p.Blocks[i].Strength > 0 && !p.Held(i)).Select(i => $"{p.Blocks[i].Stuff} at {p.Blocks[i].Middle}").ToList();
        Assert.True(loose.Count == 0, string.Join("\n", loose));
        Assert.True(p.Blocks.Count < ushort.MaxValue);
        Assert.Equal(id, p.Id);
        Assert.Equal(p.Blocks, SiegeMap.Create(id).Blocks);
    }

    /// <summary>The gates are what keeps the besiegers out: with them shut there is no walking to the throne.</summary>
    [Theory, MemberData(nameof(Maps))]
    public void TheCastleIsClosedAtTheStart(SiegeMapId id)
    {
        var p = SiegeMap.Create(id);
        // Ladders lead over outer walls, but not to the throne
        Assert.DoesNotContain(Walk(p, p.Attack[0].Feet), c => Math.Abs(c.Item2 * 0.6 - p.Throne.Y) < 1 && Vec3.HorizontalDistance(new(c.Item1 * Grid, 0, c.Item3 * Grid), p.Throne with { Y = 0 }) < Balance.CaptureRadius);
    }

    /// <summary>Forty people hammering random keys for a minute each: nobody gets caught in a wall or outside, twice the same.</summary>
    [Theory, MemberData(nameof(Maps))]
    public void RandomRunnersStayInTheOpenAndRepeat(SiegeMapId id)
    {
        var P = All[(int)id].Value.Map;
        var bad = new System.Collections.Concurrent.ConcurrentBag<string>();
        Parallel.For(0, 40, new ParallelOptions { MaxDegreeOfParallelism = 3 }, who => { try { Run(who, true); } catch (Exception e) { bad.Add(e.Message); } });
        Assert.True(bad.IsEmpty, string.Join("\n", bad));
        Assert.Equal(Run(3, false), Run(3, false));

        Vec3 Run(int who, bool check)
        {
            var rng = new Rng((ulong)who + 1);
            var b = new ArenaBody(P.Defence[who % P.Defence.Count].Feet);
            var keys = new Steps();
            int caught = 0;
            for (int i = 0; i < 3600; i++)
            {
                if (i % 40 == 0) keys = new Steps(rng.Range(-0.3, 1), rng.Range(-0.5, 0.5), rng.Range(0, 7), rng.Range(0, 1) < 0.6, rng.Range(0, 1) < 0.3, rng.Range(0, 1) < 0.1);
                b.Tick(P, keys);
                if (!check) continue;
                double x = b.Feet.X, z = b.Feet.Z;
                // Squeezed into a corner for a moment is fine, caught there is not
                bool free = P.PushOut(ref x, ref z, Balance.BodyRadius - 0.02, b.Feet.Y + Balance.StepUp, b.Feet.Y + b.Height) && Math.Abs(x - b.Feet.X) + Math.Abs(z - b.Feet.Z) < 0.01;
                caught = free ? 0 : caught + 1;
                Assert.True(caught < 120, $"runner {who} caught at {b.Feet}");
                Assert.True(b.Feet.Y >= 0 && b.Feet.Y < 28 && Math.Abs(x) < SiegeMap.EdgeX && z > SiegeMap.EdgeNorth && z < SiegeMap.EdgeSouth, $"runner {who} left: {b.Feet}");
            }
            return b.Feet;
        }
    }
}
