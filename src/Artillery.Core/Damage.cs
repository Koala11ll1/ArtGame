namespace Artillery.Core;

public static class DamageModel
{
    /// <summary>
    /// dmg × (1 − max(0, d − castleRadius) / blast), if d &lt; blast + castleRadius; otherwise 0.
    /// d is the horizontal distance from the impact to the base center.
    /// </summary>
    public static double At(double distance, double damage, double blastRadius)
    {
        if (distance >= blastRadius + Balance.CastleRadius) return 0;
        double falloff = Math.Max(0, distance - Balance.CastleRadius) / blastRadius;
        return damage * (1 - falloff);
    }
}
