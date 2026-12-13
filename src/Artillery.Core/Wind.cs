namespace Artillery.Core;

/// <summary>Wind is a horizontal acceleration that changes every <see cref="Balance.WindPeriod"/> seconds.</summary>
public static class Wind
{
    public static Vec2 At(ulong seed, double time)
    {
        long period = (long)Math.Floor(Math.Max(0, time) / Balance.WindPeriod);
        var rng = new Rng(Rng.Hash(seed ^ 0x57494E44UL, (ulong)period));
        double strength = rng.Range(Balance.WindMin, Balance.WindMax);
        double angle = rng.NextDouble() * 2 * Math.PI;
        return new Vec2(Math.Sin(angle) * strength, -Math.Cos(angle) * strength);
    }

    /// <summary>Seconds until the wind changes.</summary>
    public static double TimeToChange(double time) =>
        Balance.WindPeriod - (Math.Max(0, time) % Balance.WindPeriod);
}
