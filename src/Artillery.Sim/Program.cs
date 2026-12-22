using Artillery.Core;

// Console match: N bots play until someone reaches the kill limit or time runs out.
// Usage: dotnet run --project src/Artillery.Sim -- [seed] [bots] [forest|desert|mountains] [recruit|easy|normal|hard|veteran] [waves]
//        (with "waves" the bots defend together against the attacking waves)
//        dotnet run --project src/Artillery.Sim -c Release -- sweep [seeds] [bots] [biome]
//        (medians over many matches for every difficulty, all cores)
//        dotnet run --project src/Artillery.Sim -c Release -- siege [matches per map] [palace|monastery|kasbah|stronghold|town|all] [first seed]
if (args.Length > 0 && args[0] == "sweep") { Sweep.Run(args); return; }
if (args.Length > 0 && args[0] == "siege") { Siege.Run(args); return; }
ulong seed = args.Length > 0 ? ulong.Parse(args[0]) : 2024;
int bots = args.Length > 1 ? int.Parse(args[1]) : 6;
var biome = args.Length > 2 && MapStyle.TryParseBiome(args[2], out var b) ? b : Biome.ForestHills;
var skill = args.Length > 3 && Enum.TryParse<BotSkill>(args[3], true, out var k) ? k : BotSkill.Normal;

var slots = Enumerable.Range(0, bots).Select(i => new PlayerSlot($"Bot{i + 1}", true)).ToList();
var mode = args.Contains("waves") ? GameMode.Waves : GameMode.Battle;
if (mode == GameMode.Waves) slots = Waves.Slots(slots, ServerSession.BotNames);
var m = new MatchState(seed, slots, new MapStyle(biome, DayTime.Night), skill, mode);
Console.WriteLine($"Seed {seed}, {bots} bots, {biome}, {skill}");
int shots = 0, hits = 0; double dmg = 0; var miss = new List<double>();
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
            case ShotFired: shots++; break;
            case BaseDamaged bd: hits++; dmg += bd.Damage; break;
            case ShellImpact si:
                miss.Add(m.Players.Where(p => p.Id != si.ShooterId && p.Alive).Select(p => Vec3.HorizontalDistance(m.SpotOf(p).Position, si.Position)).DefaultIfEmpty(9999).Min());
                break;
            case BaseDestroyed d:
                Console.WriteLine($"[{Fmt(m.Time)}] {m.Player(d.AttackerId).Name} destroyed {m.Player(d.TargetId).Name}");
                break;
            case CoinsChanged c when c.Delta < 0 && !firstBuy.ContainsKey(c.PlayerId) && m.Player(c.PlayerId).Alive:
                firstBuy[c.PlayerId] = m.Time;
                break;
            case WaveStarted w: Console.WriteLine($"[{Fmt(m.Time)}] Wave {w.Wave}: {w.Attackers} attackers"); break;
            case WaveEnded w: Console.WriteLine($"[{Fmt(m.Time)}] Wave {w.Wave} over, reward {w.Reward}, spare castles {m.Wave.Lives}"); break;
            case MatchEnded end:
                Console.WriteLine($"[{Fmt(m.Time)}] Match over, winner: {m.Player(end.WinnerId).Name}");
                break;
        }
    }
    m.ClearEvents();
}

Console.WriteLine();
miss.Sort();
Console.WriteLine($"Shots {shots}, damage/shot {dmg / Math.Max(1, shots):0}, median miss {(miss.Count > 0 ? miss[miss.Count / 2] : 0):0} m, time {Fmt(m.Time)}");
Console.WriteLine("Name    Kills Deaths  Damage  Coins  Weapon          First buy");
foreach (var p in m.Players.OrderByDescending(p => p.Kills))
    Console.WriteLine($"{p.Name,-7} {p.Kills,5} {p.Deaths,6} {p.DamageDealt,7:0} {p.Coins,6:0}  {p.Weapon,-15} {(firstBuy.TryGetValue(p.Id, out var t) ? Fmt(t) : "-")}");

static string Fmt(double t) => $"{(int)t / 60:00}:{(int)t % 60:00}";
