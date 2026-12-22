using Artillery.Core;

public class PalaceTests
{
    private static readonly Palace P = Opened();

    /// <summary>With every gate broken in, so that all of the map can be walked.</summary>
    private static Palace Opened()
    {
        var p = new Palace();
        for (int i = 0; i < p.Blocks.Count; i++)
            if (p.Blocks[i].Stuff == Stuff.Gate) p.Damage(i, 1e6);
        return p;
    }
    private static ArenaBody Go(ArenaBody b, double seconds, Func<ArenaBody, Steps> keys)
    {
        for (int i = 0; i < seconds * 60; i++) b.Tick(P, keys(b));
        return b;
    }

    [Fact]
    public void TheGrandStairsAndTheFrontStepsAreClimbed()
    {
        var b = Go(new ArenaBody(new(-14, Palace.Main, 24.6)), 3, _ => new Steps(1, 0, 0));
        Assert.Equal(Palace.Upper, b.Feet.Y, 2);
        b = Go(new ArenaBody(new(0, 0, 45)), 4, _ => new Steps(1, 0, 0, Run: true)); // up the steps, through the gate
        Assert.Equal(Palace.Main, b.Feet.Y, 2);
        Assert.True(b.Feet.Z < 26);
    }

    [Fact]
    public void ASpiralStairLeadsToTheRoof()
    {
        // Round the pillar, always along the tread
        double cx = -Palace.TowerX, cz = Palace.TowerZ;
        var b = new ArenaBody(new(cx + 3, 0, cz));
        for (int i = 0; i < 60 * 30 && b.Feet.Y < Palace.Roof - 0.01; i++)
        {
            double dx = b.Feet.X - cx, dz = b.Feet.Z - cz, r = Math.Sqrt(dx * dx + dz * dz), a = Math.Atan2(dz, dx) + Math.PI / 2 + (r - 3) * 0.5;
            b.Tick(P, new Steps(1, 0, Math.Atan2(Math.Cos(a), -Math.Sin(a))));
        }
        Assert.Equal(Palace.Roof, b.Feet.Y, 1);
    }

    [Fact]
    public void WallsRailsAndCeilingsHold()
    {
        // Runs east in the crypt: the wall between it and the smithy stops them, sliding on works
        var b = Go(new ArenaBody(new(12, 0, 2)), 3, _ => new Steps(1, 0, Math.PI / 2, Run: true));
        Assert.Equal(15.6 - Balance.BodyRadius, b.Feet.X, 2);
        b = Go(b, 1, _ => new Steps(1, 0, Math.PI / 4, Run: true));
        Assert.True(b.Feet.Z < -1);
        // A jump clears a crate but not a storey
        double top = 0;
        Go(new ArenaBody(new(0, 0, 14)), 2, x => { top = Math.Max(top, x.Feet.Y); return new Steps(0, 0, 0, Jump: true); });
        Assert.InRange(top, 1.0, 1.4);
        // Crouching under a low place and not getting up into it
        var low = new ArenaWorld();
        low.Add(new Block(Stuff.Stone, new(-1, 1.3, -5), new(1, 2, -1)));
        b = new ArenaBody(new(0, 0, 0));
        for (int i = 0; i < 90; i++) b.Tick(low, new Steps(1, 0, 0));
        Assert.True(b.Feet.Z > -1);
        for (int i = 0; i < 90; i++) b.Tick(low, new Steps(1, 0, 0, Crouch: true));
        Assert.True(b.Feet.Z < -2);
        b.Tick(low, new Steps(0, 0, 0));
        Assert.True(b.Crouched);
    }
}
