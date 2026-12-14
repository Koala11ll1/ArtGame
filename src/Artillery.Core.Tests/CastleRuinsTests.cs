using Xunit;

namespace Artillery.Core.Tests;

public class CastleRuinsTests
{
    private static void Hit(CastleRuins r, double dx, double dz, double damage) => r.Add(CastleRuins.Place(dx, dz, damage));

    [Theory]
    [InlineData(5, -27, CastlePart.North)]
    [InlineData(-10, 26, CastlePart.South)]
    [InlineData(-25, 7, CastlePart.West)]
    [InlineData(29, -3, CastlePart.East)]
    [InlineData(-30, -29, CastlePart.TowerNW)]
    [InlineData(21, -21, CastlePart.TowerNE)]
    [InlineData(-24, 31, CastlePart.TowerSW)]
    [InlineData(24, 24, CastlePart.TowerSE)]
    [InlineData(1, 29, CastlePart.Gate)]
    [InlineData(-10, -9, CastlePart.Keep)]
    [InlineData(9, -5, CastlePart.Hall)]
    public void TheNearestPartIsHit(double dx, double dz, CastlePart part)
    {
        var b = CastleRuins.Place(dx, dz, 77);
        Assert.Equal(part, b.Part);
        var r = new CastleRuins();
        r.Add(b);
        double top = CastleRuins.IsWall(part) ? r.WallTop(part, b.Along) : r.TopAt(b.X, b.Z);
        Assert.True(top < (CastleRuins.IsWall(part) ? 2.5 : 8), $"{top}");
        Assert.Equal(double.PositiveInfinity, r.TopAt(0, 0)); // the gun's pit is clear
    }

    [Fact]
    public void AWallFallsOnlyWhereItWasHit()
    {
        var r = new CastleRuins();
        Hit(r, 29, -3, 77);
        Assert.Equal(CastleRuins.WallHeight, r.WallTop(CastlePart.East, 5));
        Assert.Equal(CastleRuins.WallHeight, r.WallTop(CastlePart.West, -3));
        Assert.Equal(double.PositiveInfinity, r.TopAt(24, -24));
    }

    [Fact]
    public void BiggerHitsBreakMore()
    {
        var small = new CastleRuins();
        var big = new CastleRuins();
        Hit(small, 24, 24, 15);
        Hit(big, 24, 24, 300);
        Assert.True(big.TopAt(24, 24) < small.TopAt(24, 24) - 5);
        Assert.Equal(double.PositiveInfinity, small.TopAt(24, 20.5));
        Assert.True(big.WallTop(CastlePart.East, 20.4) < CastleRuins.WallHeight); // and the wall beside the tower
    }

    [Fact]
    public void BreachesFollowTheMissingIntegrity()
    {
        var r = new CastleRuins();
        Hit(r, 0, -25, 77);
        Hit(r, 25, 5, 100);
        Hit(r, 25, 5.5, 50); // the same hole
        Assert.Equal(2, r.All.Count);
        int version = r.Version;
        r.Sync(227);
        Assert.Equal(version, r.Version);
        r.Sync(150); // the first one is repaired
        Assert.Equal(CastlePart.East, Assert.Single(r.All).Part);
        r.Sync(0);
        Assert.Empty(r.All);
        r.Sync(200); // joined in the middle of a match
        Assert.Equal(200, r.Total, 6);
        Assert.Equal(3, r.All.Count);
    }
}
