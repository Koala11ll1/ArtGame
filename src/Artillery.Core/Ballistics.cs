namespace Artillery.Core;

public static class Ballistics
{
    /// <summary>Launch speed that gives the weapon its maximum range on flat ground: v = √(range·G).</summary>
    public static double LaunchSpeed(double range) => Math.Sqrt(range * Balance.Gravity);

    /// <summary>High-angle solution θ = (π − asin(G·D / v²)) / 2 for flat ground, no wind.</summary>
    public static double PitchFor(double distance, double velocity)
    {
        double s = Math.Clamp(Balance.Gravity * distance / (velocity * velocity), 0, 1);
        return (Math.PI - Math.Asin(s)) / 2;
    }

    /// <summary>Azimuth 0 = north (−Z), clockwise: π/2 = east (+X).</summary>
    public static Vec3 Direction(double azimuth, double pitch)
    {
        double c = Math.Cos(pitch);
        return new Vec3(Math.Sin(azimuth) * c, Math.Sin(pitch), -Math.Cos(azimuth) * c);
    }

    public static double AzimuthTo(Vec2 from, Vec2 to)
    {
        double a = Math.Atan2(to.X - from.X, -(to.Z - from.Z));
        return a < 0 ? a + 2 * Math.PI : a;
    }

    /// <summary>Flight time on flat ground for the high-angle shot.</summary>
    public static double FlightTime(double distance, double velocity) =>
        2 * velocity * Math.Sin(PitchFor(distance, velocity)) / Balance.Gravity;

    /// <summary>Horizontal displacement caused by a constant wind acceleration over the flight: ½·w·T².</summary>
    public static Vec2 WindDrift(double distance, double velocity, Vec2 wind)
    {
        double t = FlightTime(distance, velocity);
        return wind * (0.5 * t * t);
    }

    /// <summary>
    /// Finds azimuth and nominal distance that land a shell on <paramref name="target"/> with the given wind
    /// and real terrain, by iterating the simulation. Used by tools and as the reference for aim assists.
    /// </summary>
    public static (double azimuth, double distance) SolveAim(Vec3 muzzle, Vec2 target, double velocity, double maxRange, Vec2 wind, ITerrain terrain, int iterations = 8)
    {
        var from = new Vec2(muzzle.X, muzzle.Z);
        var aim = target;
        for (int k = 0; k < iterations; k++)
        {
            double d = Math.Clamp((aim - from).Length, Balance.MinFireDistance, maxRange);
            var hit = PredictImpact(muzzle, AzimuthTo(from, aim), PitchFor(d, velocity), velocity, wind, terrain);
            aim += target - new Vec2(hit.X, hit.Z);
        }
        return (AzimuthTo(from, aim), Math.Clamp((aim - from).Length, Balance.MinFireDistance, maxRange));
    }

    /// <summary>Simulates a whole flight and returns the impact point (or the last point after the time limit).</summary>
    public static Vec3 PredictImpact(Vec3 origin, double azimuth, double pitch, double velocity, Vec2 wind, ITerrain terrain)
    {
        var sim = new ShellSim(origin, Direction(azimuth, pitch) * velocity, wind);
        while (!sim.Step(terrain)) { }
        return sim.Position;
    }
}

/// <summary>
/// Deterministic shell flight: fixed step <see cref="Balance.Dt"/>, gravity, wind as acceleration
/// (semi-implicit Euler). Server and clients run the same code from the same inputs.
/// </summary>
public sealed class ShellSim
{
    public Vec3 Position { get; private set; }
    public Vec3 Velocity { get; private set; }
    public Vec2 Wind { get; }
    public double Time { get; private set; }
    public bool Landed { get; private set; }

    public ShellSim(Vec3 origin, Vec3 velocity, Vec2 wind, double time = 0)
    {
        Time = time;
        Position = origin;
        Velocity = velocity;
        Wind = wind;
    }

    /// <summary>Advances one fixed step. Returns true when the shell hits the ground.</summary>
    public bool Step(ITerrain terrain)
    {
        if (Landed) return true;
        const double dt = Balance.Dt;
        var prev = Position;
        Velocity += new Vec3(Wind.X, -Balance.Gravity, Wind.Z) * dt;
        Position += Velocity * dt;
        Time += dt;

        double ground = terrain.HeightAt(Position.X, Position.Z);
        if (Position.Y <= ground && Velocity.Y < 0)
        {
            // Interpolate the crossing between the previous and the current step.
            double prevGap = prev.Y - terrain.HeightAt(prev.X, prev.Z);
            double gap = Position.Y - ground;
            double t = prevGap > 0 ? prevGap / (prevGap - gap) : 0;
            var hit = Vec3.Lerp(prev, Position, Math.Clamp(t, 0, 1));
            Position = new Vec3(hit.X, terrain.HeightAt(hit.X, hit.Z), hit.Z);
            Landed = true;
        }
        else if (Time >= Balance.MaxShellFlightTime)
        {
            Landed = true;
        }
        return Landed;
    }
}
