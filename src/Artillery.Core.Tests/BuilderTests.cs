using Artillery.Core;

public class BuilderTests
{
    private static MatchState TwoPlayers() =>
        new(11, new[] { new PlayerSlot("A", false), new PlayerSlot("B", false) });

    private static void RunSeconds(MatchState m, double seconds)
    {
        for (int i = 0; i < (int)Math.Round(seconds / Balance.Dt); i++) m.Tick();
    }

    private static MatchState WithBuilders(int builders, double coins = 0)
    {
        var m = TwoPlayers();
        m.SetCoins(0, Balance.BuilderPrices.Take(builders).Sum() + coins);
        for (int k = 0; k < builders; k++) Assert.Equal(ShopResult.Ok, m.BuyBuilder(0));
        return m;
    }

    [Fact]
    public void BuildersAreBoughtInLevelsUpToMax()
    {
        var m = WithBuilders(Balance.MaxBuilders);
        Assert.Equal(Balance.MaxBuilders, m.Player(0).Builders);
        m.SetCoins(0, 5000);
        Assert.Equal(ShopResult.MaxLevel, m.BuyBuilder(0));
    }

    [Fact]
    public void FortificationNeedsBuildersAndMoney()
    {
        var m = TwoPlayers();
        m.SetCoins(0, 5000);
        Assert.Equal(ShopResult.NoBuilders, m.StartFortification(0));
        var w = WithBuilders(1);
        Assert.Equal(ShopResult.NotEnoughCoins, w.StartFortification(0));
    }

    [Fact]
    public void FortificationTakesTimeAndRaisesIntegrity()
    {
        var m = WithBuilders(2, Balance.FortPrices[0]);
        Assert.Equal(ShopResult.Ok, m.StartFortification(0));
        Assert.Equal(0, m.Player(0).Coins, 6);
        Assert.Equal(ShopResult.Busy, m.StartFortification(0));
        Assert.Contains(m.Events, e => e is FortificationStarted { PlayerId: 0, Level: 1 });

        double time = Balance.FortWork[0] / 2; // two builders
        RunSeconds(m, time - 1);
        Assert.Equal(0, m.Player(0).FortLevel);
        Assert.Equal(BuilderActivity.Building, m.ActivityOf(0));
        RunSeconds(m, 1.1);
        var p = m.Player(0);
        Assert.Equal(1, p.FortLevel);
        Assert.False(p.IsBuilding);
        Assert.Equal(Balance.BaseHp * 1.25, p.MaxHp, 6);
        Assert.Equal(p.MaxHp, p.Hp, 6);
        Assert.Contains(m.Events, e => e is FortificationCompleted { PlayerId: 0, Level: 1 });
    }

    [Fact]
    public void BuildersRepairAfterShelterTimeUpToMax()
    {
        var m = WithBuilders(1);
        var p = m.Player(0);
        p.Hp = 500;
        p.LastDamagedAt = m.Time;
        RunSeconds(m, Balance.BuilderShelterTime - 0.5);
        Assert.Equal(500, p.Hp, 6);
        Assert.Equal(BuilderActivity.Sheltering, m.ActivityOf(0));

        RunSeconds(m, 10.5);
        Assert.Equal(500 + Balance.RepairRate[0] * 10, p.Hp, 0);
        Assert.Contains(m.Events, e => e is BaseRepaired { PlayerId: 0 });

        RunSeconds(m, 500);
        Assert.Equal(p.MaxHp, p.Hp, 6);
        Assert.Equal(BuilderActivity.Idle, m.ActivityOf(0));
    }

    [Fact]
    public void NoRepairWithoutBuilders()
    {
        var m = TwoPlayers();
        m.Player(0).Hp = 500;
        RunSeconds(m, 60);
        Assert.Equal(500, m.Player(0).Hp, 6);
        Assert.Equal(BuilderActivity.None, m.ActivityOf(0));
    }

    [Fact]
    public void MoreBuildersRepairFaster()
    {
        double Repaired(int builders)
        {
            var m = WithBuilders(builders);
            m.Player(0).Hp = 300;
            RunSeconds(m, 20);
            return m.Player(0).Hp - 300;
        }
        Assert.True(Repaired(3) > Repaired(2));
        Assert.True(Repaired(2) > Repaired(1));
    }
}
