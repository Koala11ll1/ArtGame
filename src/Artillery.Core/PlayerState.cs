namespace Artillery.Core;

/// <summary>The aim the crew repeats: the player's last manual shot.</summary>
public readonly record struct CrewOrder(double Azimuth, double Distance);

public sealed class PlayerState
{
    public int Id { get; }
    public string Name { get; }
    public bool IsBot { get; }

    public int SpotIndex { get; internal set; }
    public double Hp { get; internal set; } = Balance.BaseHp;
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

    internal readonly HashSet<WeaponId> Owned = new() { WeaponId.Mortar82 };
    internal readonly int[] Upgrades = new int[4];

    public IReadOnlyCollection<WeaponId> OwnedWeapons => Owned;
    public IReadOnlyList<int> UpgradeLevels => Upgrades;

    public PlayerState(int id, string name, bool isBot)
    {
        Id = id;
        Name = name;
        IsBot = isBot;
    }

    public WeaponStats Stats => WeaponStats.Compute(Weapon, Upgrades);
    public bool CanFire => Alive && ReloadTimer <= 0;
    public double ReloadProgress => Stats.Reload <= 0 ? 1 : Math.Clamp(1 - ReloadTimer / Stats.Reload, 0, 1);
}
