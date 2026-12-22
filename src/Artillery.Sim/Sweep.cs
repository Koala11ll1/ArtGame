using Artillery.Core;

/// <summary>Plays the same seeds with every bot difficulty and prints medians: the table in docs/BALANCE.md.</summary>
internal static class Sweep
{
    private readonly record struct Result(double FirstLoss, double Length, int Kills, bool TimedOut, int BySquads, int Hired, int Wiped);

    public static void Run(string[] args)
    {
        int seeds = args.Length > 1 ? int.Parse(args[1]) : 8, bots = args.Length > 2 ? int.Parse(args[2]) : 6;
        var biome = args.Length > 3 && MapStyle.TryParseBiome(args[3], out var b) ? b : Biome.ForestHills;
        var skills = Enum.GetValues<BotSkill>();
        var results = new Result[skills.Length, seeds];
        Parallel.For(0, skills.Length * seeds, i => results[i / seeds, i % seeds] = Play((ulong)(i % seeds + 1), bots, biome, skills[i / seeds]));

        Console.WriteLine($"{seeds} seeds, {bots} bots, {biome}");
        Console.WriteLine("Skill    First loss (min)   Length   Out of time  Kills  By squads  Squads (wiped out)");
        for (int k = 0; k < skills.Length; k++)
        {
            var r = Enumerable.Range(0, seeds).Select(s => results[k, s]).ToList();
            Console.WriteLine($"{skills[k],-8} {Fmt(Median(r.Select(x => x.FirstLoss)))} ({Fmt(r.Min(x => x.FirstLoss))})      {Fmt(Median(r.Select(x => x.Length)))}    " +
                $"{r.Count(x => x.TimedOut),2}/{seeds,-2}        {Median(r.Select(x => (double)x.Kills)):0}     " +
                $"{100.0 * r.Sum(x => x.BySquads) / Math.Max(1, r.Sum(x => x.Kills)):0}%        {r.Average(x => x.Hired):0.0} ({100.0 * r.Sum(x => x.Wiped) / Math.Max(1, r.Sum(x => x.Hired)):0}%)");
        }
    }

    private static Result Play(ulong seed, int bots, Biome biome, BotSkill skill)
    {
        var slots = Enumerable.Range(0, bots).Select(i => new PlayerSlot($"Bot{i + 1}", true)).ToList();
        var m = new MatchState(seed, slots, new MapStyle(biome, DayTime.Night), skill);
        double first = Balance.MatchDuration;
        int kills = 0, bySquads = 0, wiped = 0, hired = 0;
        while (!m.IsOver)
        {
            m.Tick();
            foreach (var e in m.Events)
            {
                if (e is BaseDestroyed && kills++ == 0) first = m.Time;
                if (e is SquadVolley { HpLeft: <= 1e-9 }) bySquads++;
                if (e is SquadHurt { Left: 0 }) wiped++;
            }
            if (m.Squads.Count > 0) hired = Math.Max(hired, m.Squads.Max(q => q.Id));
            m.ClearEvents();
        }
        return new Result(first, m.Time, kills, m.Time >= Balance.MatchDuration - 1, bySquads, hired, wiped);
    }

    private static double Median(IEnumerable<double> values)
    {
        var v = values.Order().ToList();
        return (v[(v.Count - 1) / 2] + v[v.Count / 2]) / 2;
    }

    private static string Fmt(double t) => $"{(int)t / 60:00}:{(int)t % 60:00}";
}
