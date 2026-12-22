using Artillery.Core;
using System.Collections.Concurrent;

/// <summary>Sieges of bots only, 20 against 20: who wins on every map, how long it takes, and what a tick costs.</summary>
internal static class Siege
{
    private sealed record Result(SiegeMapId Map, bool Won, double Length, double Idle, double PerTick);

    public static void Run(string[] args)
    {
        int matches = args.Length > 1 ? int.Parse(args[1]) : 6;
        SiegeMapId? only = args.Length > 2 && Enum.TryParse<SiegeMapId>(args[2], true, out var one) ? one : null;
        ulong first = args.Length > 3 ? ulong.Parse(args[3]) : 501;
        var jobs = from i in Enumerable.Range(0, matches) from map in Enum.GetValues<SiegeMapId>() where only == null || map == only select (Seed: first + (ulong)i, Map: map);
        var results = new ConcurrentBag<Result>();
        Parallel.ForEach(jobs, job =>
        {
            var m = SiegeMatch.WithBots(job.Seed, [], job.Map);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var was = m.Fighters.Select(f => f.Body.Feet).ToArray();
            int ticks = 0, seen = 0, idle = 0;
            while (m.Winner == null)
            {
                m.Tick();
                if (++ticks % 60 != 0) continue;
                foreach (var f in m.Fighters)
                {
                    if (f.Alive && f.Cannon < 0 && f.Side == SiegeSide.Attack)
                    {
                        seen++;
                        if ((f.Body.Feet - was[f.Id]).Length < 1) idle++;
                    }
                    was[f.Id] = f.Body.Feet;
                }
            }
            results.Add(new Result(job.Map, m.Winner == SiegeSide.Attack, ticks / 60.0, 100.0 * idle / Math.Max(1, seen), clock.Elapsed.TotalMilliseconds / ticks));
        });
        foreach (var g in results.GroupBy(r => r.Map).OrderBy(g => g.Key))
            Console.WriteLine($"{g.Key,-11} attackers won {g.Count(r => r.Won)}/{g.Count()}, {g.Average(r => r.Length):0} s, attackers standing still {g.Average(r => r.Idle):0}%, {g.Average(r => r.PerTick):0.00} ms/tick");
        Console.WriteLine($"Total: attackers won {results.Count(r => r.Won)}/{results.Count}");
    }
}
