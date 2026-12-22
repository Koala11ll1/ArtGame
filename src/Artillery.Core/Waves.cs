namespace Artillery.Core;

/// <summary>Battle = everyone (or every team) against the others. Waves = all people together against growing bot attacks.
/// Siege = the castle stormed in first person (<see cref="SiegeMatch"/>, not a <see cref="MatchState"/>).</summary>
public enum GameMode : byte { Battle, Waves, Siege }

/// <param name="Number">1..<see cref="Balance.WaveCount"/>, 0 before the first one.</param>
/// <param name="Lives">Castles the defenders can still lose and get back.</param>
/// <param name="Break">Seconds until the next wave, 0 while one is on.</param>
/// <param name="Left">Seconds until the attackers withdraw.</param>
public readonly record struct WaveInfo(int Number, int Lives, double Break, double Left);

public static class Waves
{
    public const Team Defenders = Team.Blue, Attackers = Team.Red;

    /// <summary>The defenders plus as many attackers as the last wave needs.</summary>
    public static List<PlayerSlot> Slots(IEnumerable<PlayerSlot> people, IEnumerable<string> botNames)
    {
        var slots = people.Select(p => p with { Team = Defenders }).ToList();
        int bots = Math.Min(Balance.WaveSize(Balance.WaveCount, slots.Count), Balance.MaxPlayers - slots.Count);
        var names = botNames.Where(n => slots.All(s => s.Name != n)).Take(Math.Max(1, bots));
        slots.AddRange(names.Select(n => new PlayerSlot(n, true, Attackers)).ToList());
        return slots;
    }

    /// <summary>Starts two levels below the chosen skill and ends one above it.</summary>
    public static BotSkill Skill(BotSkill chosen, int wave) =>
        (BotSkill)Math.Clamp((int)chosen - 2 + (wave - 1) * 3 / (Balance.WaveCount - 1), 0, (int)BotSkill.Veteran);

    public static WeaponId Weapon(int wave, int attacker) => wave switch
    {
        <= 2 => WeaponId.Mortar82,
        <= 4 => WeaponId.Mortar120,
        <= 6 => WeaponId.Howitzer152,
        _ => attacker % 2 == 0 ? WeaponId.Howitzer152 : WeaponId.RocketLauncher,
    };
}
