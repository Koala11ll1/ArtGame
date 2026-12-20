using Xunit;

namespace Artillery.Core.Tests;

public class AchievementsTests
{
    private static MatchState Match() => new(1, new[] { new PlayerSlot("me", false), new PlayerSlot("bot", true) });

    [Fact]
    public void UnlocksOnceWhenTheGoalIsReached()
    {
        var m = Match();
        var a = new Achievements();
        for (int i = 1; i < 10; i++)
            Assert.DoesNotContain(a.Feed(new BaseDestroyed(1, 0), m, 0), x => x.Id == "kills_10");
        Assert.Contains(a.Feed(new BaseDestroyed(1, 0), m, 0), x => x.Id == "kills_10");
        Assert.Empty(a.Feed(new BaseDestroyed(1, 0), m, 0));
        Assert.Equal(11, a.Of("kills_10"));
    }

    [Fact]
    public void OtherPeoplesDeedsDoNotCount()
    {
        var m = Match();
        var a = new Achievements();
        Assert.Empty(a.Feed(new BaseDamaged(0, 1, 300, 700, 0), m, 0));
        Assert.Empty(a.Feed(new BaseDestroyed(0, 1), m, 0));
        Assert.Empty(a.Feed(new MatchEnded(1), m, 0));
        Assert.Empty(a.Progress);
    }

    [Fact]
    public void WinningWithoutLosingTheCastleIsUnbroken()
    {
        var m = Match();
        var lost = new Achievements();
        lost.Feed(new BaseDestroyed(0, 1), m, 0);
        Assert.DoesNotContain(lost.Feed(new MatchEnded(0), m, 0), x => x.Id == "unbroken");
        Assert.Contains(new Achievements().Feed(new MatchEnded(0), m, 0), x => x.Id == "unbroken");
    }

    [Fact]
    public void AHitFarFromHomeIsALongShot()
    {
        var m = Match();
        var a = new Achievements();
        var home = m.SpotOf(m.Player(0)).Position;
        a.Feed(new ShellImpact(1, 0, 0, WeaponId.Howitzer152, new Vec3(home.X + 1900, 0, home.Z), 55), m, 0);
        Assert.Contains(a.Feed(new BaseDamaged(1, 0, 100, 900, 0), m, 0), x => x.Id == "long_shot");
    }
}
