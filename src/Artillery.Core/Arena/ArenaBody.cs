namespace Artillery.Core;

/// <summary>What a person's keys and mouse say in one tick.</summary>
/// <param name="Forward">−1 to 1; <paramref name="Right"/> too.</param>
/// <param name="Yaw">Where they look: 0 = north (−Z), clockwise.</param>
public readonly record struct Steps(double Forward, double Right, double Yaw, bool Run = false, bool Jump = false, bool Crouch = false);

/// <summary>A person on foot in an <see cref="ArenaWorld"/>: walks, runs, crouches, jumps, climbs stairs. Deterministic.</summary>
public sealed class ArenaBody
{
    public Vec3 Feet { get; private set; }
    public Vec3 Velocity { get; private set; }
    public bool Grounded { get; private set; } = true;
    public bool Crouched { get; private set; }
    public double Height => Crouched ? Balance.CrouchHeight : Balance.BodyHeight;
    public double Eyes => Height - 0.15;

    public ArenaBody(Vec3 feet) => Feet = feet;

    /// <summary>As the server says it is.</summary>
    internal void Set(Vec3 feet, Vec3 velocity, bool grounded, bool crouched) => (Feet, Velocity, Grounded, Crouched) = (feet, velocity, grounded, crouched);

    /// <param name="shove">Speed at which people standing too close press this one away.</param>
    public void Tick(ArenaWorld world, Steps s, Vec3 shove = default)
    {
        const double dt = Balance.Dt;
        // Up again only where there is room for the head
        if (s.Crouch) Crouched = true;
        else if (Crouched && world.CeilingAt(Feet.X, Feet.Z, Balance.BodyRadius * 0.9, Feet.Y + Balance.CrouchHeight) >= Feet.Y + Balance.BodyHeight) Crouched = false;

        double sin = Math.Sin(s.Yaw), cos = Math.Cos(s.Yaw);
        double wx = sin * s.Forward + cos * s.Right, wz = -cos * s.Forward + sin * s.Right, w = Math.Sqrt(wx * wx + wz * wz);
        if (w > 1) (wx, wz) = (wx / w, wz / w);
        double speed = Crouched ? Balance.CrouchSpeed : s.Run && s.Forward > 0 ? Balance.RunSpeed : Balance.WalkSpeed;
        if (Grounded && world.OnLadder(Feet)) speed = Math.Min(speed, Balance.ClimbSpeed);
        double grip = (Grounded ? Balance.GroundGrip : Balance.AirGrip) * dt;
        double vx = Toward(Velocity.X, wx * speed, grip), vz = Toward(Velocity.Z, wz * speed, grip), vy = Velocity.Y;
        if (s.Jump && Grounded) (vy, Grounded) = (Balance.JumpSpeed, false);

        // Short steps, so that nobody runs through a thin wall
        double x = Feet.X, y = Feet.Y, z = Feet.Z;
        int parts = Math.Max(1, (int)Math.Ceiling(Math.Max(Math.Abs(vx) + Math.Abs(shove.X), Math.Abs(vz) + Math.Abs(shove.Z)) * dt / 0.1));
        for (int i = 0; i < parts; i++)
        {
            double mx = (vx + shove.X) * dt / parts, mz = (vz + shove.Z) * dt / parts;
            if (!Go(world, ref x, ref y, ref z, mx, mz) && !Go(world, ref x, ref y, ref z, mx, 0) && !Go(world, ref x, ref y, ref z, 0, mz)) break;
        }
        // Whoever runs into a wall does not keep the speed
        vx = Toward(vx, (x - Feet.X) / dt - shove.X, 1);
        vz = Toward(vz, (z - Feet.Z) / dt - shove.Z, 1);

        if (!Grounded || vy > 0)
        {
            vy -= Balance.BodyGravity * dt;
            double ny = y + vy * dt;
            if (vy > 0)
            {
                double ceiling = world.CeilingAt(x, z, Balance.BodyRadius * 0.9, y + Height - 0.05);
                if (ny + Height > ceiling) (ny, vy) = (Math.Max(y, ceiling - Height), 0);
            }
            else if (world.FloorAt(x, z, y + 0.05) is var floor && ny <= floor)
                (ny, vy, Grounded) = vy < -Balance.AwningNeeds && !Crouched && world.OnAwning(x, z, floor) ? (floor, Balance.AwningBounce, false) : (floor, 0, true);
            y = ny;
        }
        else
        {
            // Down the stairs the feet stay on them; off an edge they do not
            double floor = world.FloorAt(x, z, y + Balance.StepUp);
            if (floor >= y - Balance.StepUp) y = floor;
            else Grounded = false;
        }
        Feet = new Vec3(x, y, z);
        Velocity = new Vec3(vx, vy, vz);
    }

    private bool Go(ArenaWorld world, ref double x, ref double y, ref double z, double mx, double mz)
    {
        if (mx == 0 && mz == 0) return true;
        double nx = x + mx, nz = z + mz;
        double low = y + (Grounded ? Balance.StepUp : 0.05);
        if (!world.PushOut(ref nx, ref nz, Balance.BodyRadius, low, y + Height))
        {
            // Fallen into a gap too narrow to stand in: squeezes out sideways instead of staying there for ever
            double hx = x, hz = z;
            if (world.PushOut(ref hx, ref hz, Balance.BodyRadius, low, y + Height)) return false;
            (nx, nz) = (x + mx, z + mz);
            if (!world.PushOut(ref nx, ref nz, Balance.BodyRadius * 0.5, low, y + Height)) return false;
        }
        if (Grounded)
        {
            // A step up needs room for the head there
            double floor = world.FloorAt(nx, nz, y + Balance.StepUp);
            if (floor > y + 0.05 && world.CeilingAt(nx, nz, Balance.BodyRadius * 0.9, y + Height - 0.05) < floor + Height) return false;
            if (floor > y) y = floor;
        }
        (x, z) = (nx, nz);
        return true;
    }

    private static double Toward(double v, double to, double by) => v < to ? Math.Min(to, v + by) : Math.Max(to, v - by);
}
