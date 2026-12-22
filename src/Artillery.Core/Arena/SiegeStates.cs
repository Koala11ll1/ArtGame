namespace Artillery.Core;

/// <summary>A place in the siege: every side has <see cref="Balance.GroupsPerSide"/> groups, and a group its own voice chat.</summary>
public sealed record SiegeSeat(string Name, SiegeSide Side, int Group, bool Bot);

/// <summary>A wall as it stands now.</summary>
public readonly record struct WallState(int Block, double Strength, bool Stands);

/// <summary>What everyone sees of a fighter.</summary>
public readonly record struct FighterState(Vec3 Feet, Vec3 Velocity, double Yaw, double Pitch, double Health, int Cannon,
    bool Grounded, bool Crouched, bool Mending, bool Reloading, int Kills, int Deaths)
{
    public bool Alive => Health > 0;
}

public readonly record struct GunState(double Yaw, double Pitch, double Reload, int Gunner);
public readonly record struct BallState(int Id, int By, Vec3 At, Vec3 Velocity);

/// <summary>The receiver's own fighter, exactly: their game works out from here what the server has not answered yet.</summary>
/// <param name="Order">The last of their orders that is already in.</param>
/// <param name="Facing">Where they looked when they last appeared.</param>
public readonly record struct OwnState(int Order, Vec3 Feet, Vec3 Velocity, bool Grounded, bool Crouched, int Rounds, double Reloading,
    double Cooldown, double Bloom, double RespawnIn, double Facing);

public readonly record struct SiegeShot(int Who, Vec3 From, Vec3 To, int Hit, bool Stopped);
public readonly record struct SiegeHurt(int Who, int By, double Damage);
public readonly record struct SiegeDeath(int Who, int By, bool Head);
