namespace Artillery.Core;

/// <summary>The server's view of one player, sent ~10 times a second. Holds spot indices, never base positions.</summary>
public sealed record PlayerSnapshot(
    int SpotIndex, double Hp, double WallHp, double Coins, bool Alive, bool IsBot, double RespawnTimer, double ReloadTimer, double ReadyTime,
    WeaponId Weapon, int Kills, int Deaths, double DamageDealt, int Crew, bool CrewHold, CrewOrder? Order,
    int Builders, int FortLevel, int BuildingLevel, double BuildProgress, double LastDamagedAt,
    int OwnedMask, int[] Upgrades, int LoadStage = 0, bool InCover = false, double Fire = 0, double MoveTimer = 0,
    int[]? Ammo = null, double RestockTimer = 0, bool Carrying = false, Vec2 Offset = default, int AirDefense = 0, int Guards = Balance.GuardCount)
{
    public static PlayerSnapshot Of(PlayerState p)
    {
        int owned = 0;
        foreach (var w in p.Owned) owned |= 1 << (int)w;
        return new PlayerSnapshot(p.SpotIndex, p.Hp, p.WallHp, p.Coins, p.Alive, p.IsBot, p.RespawnTimer, p.ReloadTimer, p.ReadyTime,
            p.Weapon, p.Kills, p.Deaths, p.DamageDealt, p.Crew, p.CrewHold, p.Order,
            p.Builders, p.FortLevel, p.BuildingLevel, p.BuildProgress, p.LastDamagedAt, owned, p.Upgrades.ToArray(),
            p.LoadStage, p.InCover, p.Fire, p.MoveTimer, p.Ammo.ToArray(), p.RestockTimer, p.Carrying, p.Offset, p.AirDefense, p.Guards);
    }

    /// <summary>What the other players may know: no purse, stock, ammunition or crew orders. Upgrades stay, the reload animation needs them.</summary>
    public PlayerSnapshot ForOthers() => this with { AirDefense = 0, Coins = 0, Order = null, CrewHold = false, OwnedMask = 1 << (int)Weapon, Ammo = null, RestockTimer = 0, Carrying = false };

    internal void ApplyTo(PlayerState p)
    {
        p.SpotIndex = SpotIndex;
        p.Offset = Offset;
        p.AirDefense = AirDefense;
        p.Guards = Guards;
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
        p.LoadStage = LoadStage;
        p.InCover = InCover;
        p.Fire = Fire;
        p.MoveTimer = MoveTimer;
        p.RestockTimer = RestockTimer;
        p.Carrying = Carrying;
        for (int i = 0; i < p.Ammo.Length; i++) p.Ammo[i] = Ammo != null && i < Ammo.Length ? Ammo[i] : Balance.Weapons[i].Rounds;
        p.Owned.Clear();
        for (int i = 0; i < Balance.Weapons.Length; i++)
            if ((OwnedMask & (1 << i)) != 0) p.Owned.Add((WeaponId)i);
        for (int i = 0; i < p.Upgrades.Length && i < Upgrades.Length; i++) p.Upgrades[i] = Upgrades[i];
    }
}

public sealed record MatchSnapshot(double Time, PlayerSnapshot[] Players, WaveInfo Wave = default, SquadSnapshot[]? Squads = null);
