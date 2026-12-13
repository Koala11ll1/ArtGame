namespace Artillery.Core;

/// <summary>What one shell did to one castle.</summary>
public readonly record struct CastleHit(double KeepDamage, double WallDamage, bool CrewKilled, bool BuilderKilled)
{
    public double Total => KeepDamage + WallDamage;
}

/// <summary>
/// Splits a shell's damage between the walls and the keep, and decides who of the people in the yard it kills.
/// Layout (metres from the base centre, axis-aligned): square curtain wall at <see cref="Balance.WallHalf"/>,
/// weapon pit with the crew at the centre, builders working along the inner face of the walls.
/// </summary>
public static class CastleDamage
{
    /// <param name="dx">Impact x minus base x.</param>
    /// <param name="dz">Impact z minus base z.</param>
    /// <param name="damage">Total damage from <see cref="DamageModel.At"/>.</param>
    /// <param name="wallHp">Wall integrity left before this shell.</param>
    /// <param name="keepHp">Keep integrity left before this shell.</param>
    /// <param name="buildersWorking">Builders are out in the yard (repairing or building), not sheltering.</param>
    public static CastleHit Resolve(double dx, double dz, double damage, double blastRadius,
        double wallHp, double keepHp, bool hasCrew, bool hasBuilders, bool buildersWorking)
    {
        double keep, wall;
        double square = Math.Max(Math.Abs(dx), Math.Abs(dz)); // distance in the castle's own (square) metric
        if (square < Balance.WallHalf - Balance.WallThickness)
        {
            // Landed in the yard: the wall does not cover the keep.
            keep = damage;
            wall = 0;
        }
        else
        {
            wall = Math.Min(wallHp, damage * Balance.WallAbsorb);
            keep = damage - wall; // whatever the broken wall could not stop goes through
        }
        keep = Math.Min(keep, keepHp);

        double r = Balance.CasualtyRadius(blastRadius);
        bool crew = hasCrew && Math.Sqrt(dx * dx + dz * dz) < r;
        bool builder = hasBuilders && buildersWorking && Math.Abs(square - Balance.BuilderLine) < r;
        return new CastleHit(keep, wall, crew, builder);
    }
}
