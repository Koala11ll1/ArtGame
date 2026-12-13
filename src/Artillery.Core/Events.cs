namespace Artillery.Core;

/// <summary>Events produced by the authoritative match. The network layer maps them 1:1 onto RPCs.</summary>
public abstract record GameEvent;

public sealed record ShotFired(
    int ShotId, int ShooterId, int SpotIndex, WeaponId Weapon,
    double Azimuth, double Pitch, double Velocity, Vec2 Wind, ulong Seed, int ShellCount,
    double SpreadDeg, double SalvoInterval, bool ByCrew = false) : GameEvent;

public sealed record ShellImpact(int ShotId, int ShellIndex, int ShooterId, WeaponId Weapon, Vec3 Position, double BlastRadius) : GameEvent;

/// <summary>Damage is the total; HpLeft is the keep, WallHpLeft the walls.</summary>
public sealed record BaseDamaged(int TargetId, int AttackerId, double Damage, double HpLeft, double WallHpLeft) : GameEvent;

/// <summary>A shell killed people in the target's yard. Crew and Builders are the counts left.</summary>
public sealed record MenKilled(int TargetId, int AttackerId, int CrewKilled, int BuildersKilled, int Crew, int Builders) : GameEvent;

public sealed record BaseDestroyed(int TargetId, int AttackerId) : GameEvent;

/// <summary>The observer now knows the exact position of the target's base.</summary>
public sealed record BaseRevealed(int ObserverId, int TargetId, int SpotIndex, Vec3 Position) : GameEvent;

/// <summary>Builders restored integrity (sent in chunks, not every tick).</summary>
public sealed record BaseRepaired(int PlayerId, double Hp, double WallHp) : GameEvent;

public sealed record FortificationStarted(int PlayerId, int Level) : GameEvent;

public sealed record FortificationCompleted(int PlayerId, int Level, double MaxHp, double Hp, double WallHp) : GameEvent;

public sealed record CoinsChanged(int PlayerId, double Coins, double Delta) : GameEvent;

public sealed record PlayerRespawned(int PlayerId, int SpotIndex) : GameEvent;

public sealed record MatchEnded(int WinnerId) : GameEvent;

public enum FireResult { Ok, Dead, Reloading, OutOfRange, TooClose, MatchOver }

public enum ShopResult { Ok, NotEnoughCoins, AlreadyOwned, NotOwned, MaxLevel, UnknownItem, NoBuilders, Busy }

public enum BuilderActivity { None, Idle, Repairing, Building, Sheltering }

/// <summary>Deterministic per-shell deviation, reproducible on every client from the shot seed.</summary>
public static class ShotSpread
{
    public static (double azimuth, double pitch) ForShell(ulong seed, int shellIndex, double spreadDeg)
    {
        var rng = new Rng(Rng.Hash(seed, (ulong)shellIndex));
        double s = spreadDeg * Math.PI / 180.0;
        double az = Math.Clamp(rng.NextGaussian(), -2.5, 2.5) * s * 0.5;
        double pitch = Math.Clamp(rng.NextGaussian(), -2.5, 2.5) * s * 0.25;
        return (az, pitch);
    }

    public static ShellSim CreateShell(ShotFired shot, Vec3 origin, int shellIndex)
    {
        var (da, dp) = ForShell(shot.Seed, shellIndex, shot.SpreadDeg);
        var dir = Ballistics.Direction(shot.Azimuth + da, shot.Pitch + dp);
        return new ShellSim(origin, dir * shot.Velocity, shot.Wind);
    }
}
