using Artillery.Core;

public class MapTests
{
    [Fact]
    public void SameSeedGivesSameMap()
    {
        var a = GameMap.Generate(42);
        var b = GameMap.Generate(42);
        Assert.Equal(a.Spots, b.Spots);
        for (double x = -1300; x <= 1300; x += 137)
            for (double z = -1300; z <= 1300; z += 151)
                Assert.Equal(a.Terrain.HeightAt(x, z), b.Terrain.HeightAt(x, z));
    }

    [Fact]
    public void DifferentSeedsGiveDifferentMaps()
    {
        Assert.NotEqual(GameMap.Generate(1).Spots[0].Position, GameMap.Generate(2).Spots[0].Position);
    }

    [Theory]
    [InlineData(1UL)] [InlineData(7UL)] [InlineData(12345UL)] [InlineData(999999UL)]
    public void SpotsAreSpreadOutAndInsideTheMap(ulong seed)
    {
        var map = GameMap.Generate(seed);
        Assert.Equal(Balance.SpotCount, map.Spots.Count);
        foreach (var s in map.Spots)
        {
            Assert.InRange(s.Position.X, -Balance.MapHalf, Balance.MapHalf);
            Assert.InRange(s.Position.Z, -Balance.MapHalf, Balance.MapHalf);
            var offset = new Vec2(s.Position.X, s.Position.Z) - s.CircleCenter;
            Assert.True(offset.Length <= Balance.CircleMaxOffset + 1e-9);
            foreach (var o in map.Spots)
                if (o.Index != s.Index)
                    Assert.True(Vec3.HorizontalDistance(s.Position, o.Position) >= Balance.MinSpotDistance);
        }
    }

    [Fact]
    public void GroundIsFlatAroundSpots()
    {
        var map = GameMap.Generate(5);
        foreach (var s in map.Spots)
            for (int a = 0; a < 8; a++)
            {
                double ang = a * Math.PI / 4;
                double h = map.Terrain.HeightAt(s.Position.X + Math.Cos(ang) * 40, s.Position.Z + Math.Sin(ang) * 40);
                Assert.Equal(s.Position.Y, h, 3);
            }
    }
}
