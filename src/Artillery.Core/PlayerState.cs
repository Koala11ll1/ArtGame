namespace Artillery.Core;

/// <summary>The aim the crew repeats: the player's last manual shot.</summary>
public readonly record struct CrewOrder(double Azimuth, double Distance);

public sealed class PlayerState
{
    public int Id { get; }
    public string Name { get; }
    public bool IsBot { get; internal set; }
    public Team Team { get; }
    public PlayerLook Look { get; }

    public int SpotIndex { get; internal set; }
    /// <summary>Keep integrity; the base falls when it reaches zero.</summary>
    public double Hp { get; internal set; } = Balance.BaseHp;
    /// <summary>Curtain wall integrity; standing walls take most of the hits from outside.</summary>
    public double WallHp { get; internal set; } = Balance.BaseWallHp;
    public double Coins { get; internal set; } = Balance.StartCoins;
    public bool Alive { get; internal set; } = true;
    public double RespawnTimer { get; internal set; }
    public double ReloadTimer { get; internal set; }
    public WeaponId Weapon { get; internal set; } = WeaponId.Mortar82;
    public int Kills { get; internal set; }
    public int Deaths { get; internal set; }
    public double DamageDealt { get; internal set; }

    /// <summary>Hired gunners, 0..<see cref="Balance.MaxCrew"/>.</summary>
    public int Crew { get; internal set; }
    public CrewOrder? Order { get; internal set; }
    /// <summary>"Hold fire": the crew does not shoot on its own.</summary>
    public bool CrewHold { get; internal set; }
    /// <summary>Seconds since the weapon finished reloading.</summary>
    public double ReadyTime { get; internal set; }

    public int Builders { get; internal set; }
    public int FortLevel { get; internal set; }
    /// <summary>Fortification level under construction, 0 if none.</summary>
    public int BuildingLevel { get; internal set; }
    /// <summary>0..1 of the level under construction.</summary>
    public double BuildProgress { get; internal set; }
    public double LastDamagedAt { get; internal set; } = double.NegativeInfinity;
    public double MaxHp => Balance.MaxHp(FortLevel);
    public double MaxWallHp => Balance.MaxWallHp(FortLevel);
    public bool IsBuilding => BuildingLevel > 0;
    public bool NeedsRepair => Hp < MaxHp || WallHp < MaxWallHp;

    internal readonly HashSet<WeaponId> Owned = new() { WeaponId.Mortar82 };
    internal readonly int[] Upgrades = new int[4];

    public IReadOnlyCollection<WeaponId> OwnedWeapons => Owned;
    public IReadOnlyList<int> UpgradeLevels => Upgrades;

    public PlayerState(int id, string name, bool isBot, Team team = Team.None, PlayerLook look = default)
    {
        Id = id;
        Name = name;
        IsBot = isBot;
        Team = team;
        Look = look;
    }

    public WeaponStats Stats => WeaponStats.Compute(Weapon, Upgrades);
    public bool CanFire => Alive && ReloadTimer <= 0;
    public double ReloadProgress => Stats.Reload <= 0 ? 1 : Math.Clamp(1 - ReloadTimer / Stats.Reload, 0, 1);
}
