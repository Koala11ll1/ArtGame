using Artillery.Core;
using Xunit;

namespace Artillery.Core.Tests;

public class CastleDamageTests
{
    private static CastleHit Hit(double dx, double dz, double wall = Balance.BaseWallHp, double keep = Balance.BaseHp,
        bool crew = false, bool builders = false, bool working = false) =>
        CastleDamage.Resolve(dx, dz, 100, 28, wall, keep, crew, builders, working);

    [Fact]
    public void StandingWallsTakeMostOfAHitFromOutside()
    {
        var h = Hit(30, 0);
        Assert.Equal(100 * Balance.WallAbsorb, h.WallDamage, 6);
        Assert.Equal(100 * (1 - Balance.WallAbsorb), h.KeepDamage, 6);
    }

    [Fact]
    public void AShellInTheYardGoesStraightToTheKeep()
    {
        var h = Hit(5, -8);
        Assert.Equal(0, h.WallDamage);
        Assert.Equal(100, h.KeepDamage, 6);
    }

    [Fact]
    public void ABrokenWallLetsTheRestThrough()
    {
        var h = Hit(0, 40, wall: 20);
        Assert.Equal(20, h.WallDamage, 6);
        Assert.Equal(80, h.KeepDamage, 6);
        Assert.Equal(100, Hit(0, 40, wall: 0).KeepDamage, 6);
    }

    [Fact]
    public void FromOutsideABaseStillTakesThePrototypesThousand()
    {
        double wall = Balance.BaseWallHp, keep = Balance.BaseHp, dealt = 0;
        while (keep > 1e-9)
        {
            var h = CastleDamage.Resolve(35, 0, 10, 28, wall, keep, false, false, false);
            wall -= h.WallDamage;
            keep -= h.KeepDamage;
            dealt += h.Total;
        }
        Assert.Equal(1000, dealt, 6);
    }

    [Fact]
    public void ACloseShellKillsAGunnerAtThePit()
    {
        Assert.True(Hit(3, 4, crew: true).CrewKilled);
        Assert.False(Hit(3, 4, crew: false).CrewKilled);
        Assert.False(Hit(25, 0, crew: true).CrewKilled);
    }

    [Fact]
    public void OnlyWorkingBuildersDieAtTheWalls()
    {
        Assert.True(Hit(17, 3, builders: true, working: true).BuilderKilled);
        Assert.False(Hit(17, 3, builders: true, working: false).BuilderKilled); // sheltering in the hall
        Assert.False(Hit(0, 0, builders: true, working: true).BuilderKilled);
    }
}

public class CastleMatchTests
{
    [Fact]
    public void RepairFixesTheKeepFirstThenTheWalls()
    {
        var m = new MatchState(5, new[] { new PlayerSlot("a", false), new PlayerSlot("b", false) });
        var p = m.Player(0);
        p.Builders = 3;
        p.Hp = p.MaxHp - 5;
        p.WallHp = p.MaxWallHp - 100;
        for (int i = 0; i < 60; i++) m.Tick();
        Assert.Equal(p.MaxHp, p.Hp, 6);
        Assert.True(p.WallHp > p.MaxWallHp - 100 && p.WallHp < p.MaxWallHp);
        for (int i = 0; i < 60 * 20; i++) m.Tick();
        Assert.Equal(p.MaxWallHp, p.WallHp, 6);
        Assert.Equal(BuilderActivity.Idle, m.ActivityOf(0));
    }
}
