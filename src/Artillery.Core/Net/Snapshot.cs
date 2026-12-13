namespace Artillery.Core;

/// <summary>The server's view of one player, sent ~10 times a second. Holds spot indices, never base positions.</summary>
public sealed record PlayerSnapshot(
    int SpotIndex, double Hp, double WallHp, double Coins, bool Alive, bool IsBot, double RespawnTimer, double ReloadTimer, double ReadyTime,
    WeaponId Weapon, int Kills, int Deaths, double DamageDealt, int Crew, bool CrewHold, CrewOrder? Order,
    int Builders, int FortLevel, int BuildingLevel, double BuildProgress, double LastDamagedAt,
    int OwnedMask, int[] Upgrades)
{
    public static PlayerSnapshot Of(PlayerState p)
    {
        int owned = 0;
        foreach (var w in p.Owned) owned |= 1 << (int)w;
        return new PlayerSnapshot(p.SpotIndex, p.Hp, p.WallHp, p.Coins, p.Alive, p.IsBot, p.RespawnTimer, p.ReloadTimer, p.ReadyTime,
            p.Weapon, p.Kills, p.Deaths, p.DamageDealt, p.Crew, p.CrewHold, p.Order,
            p.Builders, p.FortLevel, p.BuildingLevel, p.BuildProgress, p.LastDamagedAt, owned, p.Upgrades.ToArray());
    }

    /// <summary>What the other players may know: no purse, stock or crew orders. Upgrades stay, the reload animation needs them.</summary>
    public PlayerSnapshot ForOthers() => this with { Coins = 0, Order = null, CrewHold = false, OwnedMask = 1 << (int)Weapon };

    internal void ApplyTo(PlayerState p)
    {
        p.SpotIndex = SpotIndex;
        p.Hp = Hp;
        p.WallHp = WallHp;
        p.Coins = Coins;
        p.Alive = Alive;
        p.IsBot = IsBot;
        p.RespawnTimer = RespawnTimer;
        p.ReloadTimer = ReloadTimer;
        p.ReadyTime = ReadyTime;
        p.Weapon = Weapon;
        p.Kills = Kills;
        p.Deaths = Deaths;
        p.DamageDealt = DamageDealt;
        p.Crew = Crew;
        p.CrewHold = CrewHold;
        p.Order = Order;
        p.Builders = Builders;
        p.FortLevel = FortLevel;
        p.BuildingLevel = BuildingLevel;
        p.BuildProgress = BuildProgress;
        p.LastDamagedAt = LastDamagedAt;
        p.Owned.Clear();
        for (int i = 0; i < Balance.Weapons.Length; i++)
            if ((OwnedMask & (1 << i)) != 0) p.Owned.Add((WeaponId)i);
        for (int i = 0; i < p.Upgrades.Length && i < Upgrades.Length; i++) p.Upgrades[i] = Upgrades[i];
    }
}

public sealed record MatchSnapshot(double Time, PlayerSnapshot[] Players);
