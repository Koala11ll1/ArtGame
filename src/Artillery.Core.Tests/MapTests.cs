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

    [Fact]
    public void EverySeedFindsRoomForAllSpots()
    {
        for (ulong seed = 1; seed <= 3000; seed++) Assert.Equal(Balance.SpotCount, GameMap.Generate(seed).Spots.Count);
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

    [Theory]
    [InlineData(Biome.ForestHills)] [InlineData(Biome.Desert)] [InlineData(Biome.Mountains)]
    public void GroundIsFlatAroundSpots(Biome biome)
    {
        var map = GameMap.Generate(5, new MapStyle(biome, DayTime.Night));
        foreach (var s in map.Spots)
            for (int a = 0; a < 8; a++)
            {
                double ang = a * Math.PI / 4;
                double h = map.Terrain.HeightAt(s.Position.X + Math.Cos(ang) * 40, s.Position.Z + Math.Sin(ang) * 40);
                Assert.Equal(s.Position.Y, h, 3);
            }
    }

    [Fact]
    public void BiomesChangeTheReliefButNotTheSpots()
    {
        var hills = GameMap.Generate(11);
        var desert = GameMap.Generate(11, new MapStyle(Biome.Desert, DayTime.Day));
        Assert.Equal(hills.Spots.Select(s => s.CircleCenter), desert.Spots.Select(s => s.CircleCenter));
        Assert.NotEqual(hills.Terrain.HeightAt(100, 200), desert.Terrain.HeightAt(100, 200));
        // Day or night never changes the ground.
        Assert.Equal(desert.Terrain.HeightAt(300, -400), GameMap.Generate(11, new MapStyle(Biome.Desert, DayTime.Night)).Terrain.HeightAt(300, -400));
    }

    [Theory]
    [InlineData(3UL)] [InlineData(77UL)] [InlineData(2024UL)]
    public void MountainBasesStandOnSummits(ulong seed)
    {
        var map = GameMap.Generate(seed, new MapStyle(Biome.Mountains, DayTime.Night));
        foreach (var s in map.Spots)
        {
            // Every base is well above the ground 300 m around it on average.
            double around = 0;
            for (int a = 0; a < 12; a++)
            {
                double ang = a * Math.PI / 6;
                around += map.Terrain.HeightAt(s.Position.X + Math.Cos(ang) * 320, s.Position.Z + Math.Sin(ang) * 320);
            }
            Assert.True(s.Position.Y - around / 12 > 60, $"spot {s.Index}: {s.Position.Y:F0} vs {around / 12:F0}");
        }
    }

    [Fact]
    public void DesertIsLowerAndCalmerThanMountains()
    {
        double Spread(GameMap m)
        {
            var hs = new List<double>();
            for (double x = -1100; x <= 1100; x += 100)
                for (double z = -1100; z <= 1100; z += 100)
                    hs.Add(m.Terrain.HeightAt(x, z));
            return hs.Max() - hs.Min();
        }
        Assert.True(Spread(GameMap.Generate(8, new MapStyle(Biome.Desert, DayTime.Night))) < Spread(GameMap.Generate(8, new MapStyle(Biome.Mountains, DayTime.Night))));
    }
}
