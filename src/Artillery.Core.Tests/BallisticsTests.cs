using Artillery.Core;

public class BallisticsTests
{
    [Theory]
    [InlineData(1200, 300)] [InlineData(1200, 1100)]
    [InlineData(1650, 900)] [InlineData(2250, 2000)] [InlineData(2900, 1500)]
    public void AimHitsWithinTwoPercentWithoutWind(double range, double distance)
    {
        var flat = new FlatTerrain(0);
        double v = Ballistics.LaunchSpeed(range);
        double pitch = Ballistics.PitchFor(distance, v);
        foreach (double az in new[] { 0.0, 1.0, 2.5, 4.4 })
        {
            var hit = Ballistics.PredictImpact(Vec3.Zero, az, pitch, v, new Vec2(0, 0), flat);
            double d = hit.HorizontalLength;
            Assert.InRange(d, distance * 0.98, distance * 1.02);
            Assert.Equal(az, Ballistics.AzimuthTo(new Vec2(0, 0), new Vec2(hit.X, hit.Z)), 3);
        }
    }

    [Fact]
    public void PitchIsTheHighAngleSolution()
    {
        double v = Ballistics.LaunchSpeed(1200);
        Assert.True(Ballistics.PitchFor(600, v) > Math.PI / 4);
        Assert.Equal(Math.PI / 4, Ballistics.PitchFor(1200, v), 6);
    }

    [Fact]
    public void WindPushesTheShellDownwind()
    {
        var flat = new FlatTerrain(0);
        double v = Ballistics.LaunchSpeed(1200);
        double pitch = Ballistics.PitchFor(800, v);
        var calm = Ballistics.PredictImpact(Vec3.Zero, 0, pitch, v, new Vec2(0, 0), flat);
        var windy = Ballistics.PredictImpact(Vec3.Zero, 0, pitch, v, new Vec2(2, 0), flat);
        Assert.True(windy.X - calm.X > 20);
        // The analytic drift estimate used by bots and the UI is close to the simulation.
        var drift = Ballistics.WindDrift(800, v, new Vec2(2, 0));
        Assert.InRange(windy.X - calm.X, drift.X * 0.9, drift.X * 1.1);
    }

    [Fact]
    public void SolveAimHitsTargetWithWindOnRealTerrain()
    {
        var map = GameMap.Generate(9);
        var from = map.Spots[0].Position + new Vec3(0, Balance.MuzzleHeight, 0);
        var to = map.Spots.Skip(1).OrderBy(s => Vec3.HorizontalDistance(s.Position, from)).First().Position;
        double v = Ballistics.LaunchSpeed(2250);
        var wind = new Vec2(2.2, -1.4);
        var (az, d) = Ballistics.SolveAim(from, new Vec2(to.X, to.Z), v, 2250, wind, map.Terrain);
        var hit = Ballistics.PredictImpact(from, az, Ballistics.PitchFor(d, v), v, wind, map.Terrain);
        Assert.True(Vec3.HorizontalDistance(hit, to) < 3);
    }

    [Fact]
    public void SolveAimClampsTargetsBeyondRange()
    {
        double v = Ballistics.LaunchSpeed(1200);
        var (az, d) = Ballistics.SolveAim(Vec3.Zero, new Vec2(0, -3000), v, 1200, new Vec2(0, 0), new FlatTerrain());
        Assert.Equal(1200, d, 6);
        Assert.Equal(0, az, 6);
    }

    [Fact]
    public void SimulationIsDeterministic()
    {
        var map = GameMap.Generate(3);
        var a = Ballistics.PredictImpact(new Vec3(10, 50, 20), 1.3, 1.2, 300, new Vec2(1.1, -0.7), map.Terrain);
        var b = Ballistics.PredictImpact(new Vec3(10, 50, 20), 1.3, 1.2, 300, new Vec2(1.1, -0.7), map.Terrain);
        Assert.Equal(a, b);
    }

    [Fact]
    public void WindStaysInRangeAndChangesEveryPeriod()
    {
        for (double t = 0; t < 2000; t += 13)
            Assert.InRange(Wind.At(77, t).Length, Balance.WindMin, Balance.WindMax);
        Assert.Equal(Wind.At(77, 1), Wind.At(77, 39));
        Assert.NotEqual(Wind.At(77, 39), Wind.At(77, 41));
    }
}
