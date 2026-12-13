using Artillery.Core;

// Console match: N bots play until someone reaches the kill limit or time runs out.
// Usage: dotnet run --project src/Artillery.Sim -- [seed] [bots] [forest|desert|mountains]
ulong seed = args.Length > 0 ? ulong.Parse(args[0]) : 2024;
int bots = args.Length > 1 ? int.Parse(args[1]) : 6;
var biome = args.Length > 2 && MapStyle.TryParseBiome(args[2], out var b) ? b : Biome.ForestHills;

var slots = Enumerable.Range(0, bots).Select(i => new PlayerSlot($"Bot{i + 1}", true)).ToList();
var m = new MatchState(seed, slots, new MapStyle(biome, DayTime.Night));
Console.WriteLine($"Seed {seed}, {bots} bots, {biome}");
foreach (var p in m.Players)
    Console.WriteLine($"  {p.Name,-6} spot {p.SpotIndex} at {m.SpotOf(p).Position}");

var firstBuy = new Dictionary<int, double>();
while (!m.IsOver)
{
    m.Tick();
    foreach (var e in m.Events)
    {
        switch (e)
        {
            case BaseDestroyed d:
                Console.WriteLine($"[{Fmt(m.Time)}] {m.Player(d.AttackerId).Name} destroyed {m.Player(d.TargetId).Name}");
                break;
            case CoinsChanged c when c.Delta < 0 && !firstBuy.ContainsKey(c.PlayerId) && m.Player(c.PlayerId).Alive:
                firstBuy[c.PlayerId] = m.Time;
                break;
            case MatchEnded end:
                Console.WriteLine($"[{Fmt(m.Time)}] Match over, winner: {m.Player(end.WinnerId).Name}");
                break;
        }
    }
    m.ClearEvents();
}

Console.WriteLine();
Console.WriteLine("Name    Kills Deaths  Damage  Coins  Weapon          First buy");
foreach (var p in m.Players.OrderByDescending(p => p.Kills))
    Console.WriteLine($"{p.Name,-7} {p.Kills,5} {p.Deaths,6} {p.DamageDealt,7:0} {p.Coins,6:0}  {p.Weapon,-15} {(firstBuy.TryGetValue(p.Id, out var t) ? Fmt(t) : "-")}");

static string Fmt(double t) => $"{(int)t / 60:00}:{(int)t % 60:00}";
