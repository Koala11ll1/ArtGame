namespace Artillery.Core;

/// <summary>Double-precision vector used by the simulation (Godot types stay out of Core).</summary>
public readonly record struct Vec3(double X, double Y, double Z)
{
    public static readonly Vec3 Zero = new(0, 0, 0);

    public static Vec3 operator +(Vec3 a, Vec3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    public static Vec3 operator -(Vec3 a, Vec3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    public static Vec3 operator *(Vec3 a, double k) => new(a.X * k, a.Y * k, a.Z * k);
    public static Vec3 operator *(double k, Vec3 a) => a * k;

    public double Length => Math.Sqrt(X * X + Y * Y + Z * Z);
    public double HorizontalLength => Math.Sqrt(X * X + Z * Z);

    public static Vec3 Lerp(Vec3 a, Vec3 b, double t) => a + (b - a) * t;

    public static double HorizontalDistance(Vec3 a, Vec3 b)
    {
        double dx = a.X - b.X, dz = a.Z - b.Z;
        return Math.Sqrt(dx * dx + dz * dz);
    }

    public override string ToString() => $"({X:0.0}, {Y:0.0}, {Z:0.0})";
}

/// <summary>Horizontal vector (wind, map positions).</summary>
public readonly record struct Vec2(double X, double Z)
{
    public double Length => Math.Sqrt(X * X + Z * Z);
    public static Vec2 operator +(Vec2 a, Vec2 b) => new(a.X + b.X, a.Z + b.Z);
    public static Vec2 operator -(Vec2 a, Vec2 b) => new(a.X - b.X, a.Z - b.Z);
    public static Vec2 operator *(Vec2 a, double k) => new(a.X * k, a.Z * k);
    public override string ToString() => $"({X:0.00}, {Z:0.00})";
}
