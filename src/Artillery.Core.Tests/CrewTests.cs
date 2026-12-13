using Artillery.Core;

public class CrewTests
{
    private static MatchState TwoPlayers() =>
        new(11, new[] { new PlayerSlot("A", false), new PlayerSlot("B", false) });

    private static List<ShotFired> RunSeconds(MatchState m, double seconds)
    {
        var shots = new List<ShotFired>();
        for (int i = 0; i < (int)Math.Round(seconds / Balance.Dt); i++)
        {
            m.Tick();
            shots.AddRange(m.Events.OfType<ShotFired>());
            m.ClearEvents();
        }
        return shots;
    }

    [Fact]
    public void CrewIsBoughtInLevelsUpToMax()
    {
        var m = TwoPlayers();
        Assert.Equal(ShopResult.NotEnoughCoins, m.BuyCrew(0));
        m.SetCoins(0, 5000);
        for (int k = 0; k < Balance.MaxCrew; k++) Assert.Equal(ShopResult.Ok, m.BuyCrew(0));
        Assert.Equal(ShopResult.MaxLevel, m.BuyCrew(0));
        Assert.Equal(Balance.MaxCrew, m.Player(0).Crew);
        Assert.Equal(5000 - Balance.CrewPrices.Sum(), m.Player(0).Coins, 6);
    }

    [Fact]
    public void WithoutCrewNothingFiresOnItsOwn()
    {
        var m = TwoPlayers();
        m.Fire(0, 1.0, 600);
        m.ClearEvents();
        Assert.Empty(RunSeconds(m, 20));
    }

    [Fact]
    public void CrewRepeatsLastAimAfterDelay()
    {
        var m = TwoPlayers();
        m.SetCoins(0, 400);
        m.BuyCrew(0);
        Assert.Empty(RunSeconds(m, 10)); // no order yet

        Assert.Equal(FireResult.Ok, m.Fire(0, 1.0, 600));
        m.ClearEvents();
        double reload = m.Player(0).Stats.Reload;
        var shots = RunSeconds(m, reload + Balance.CrewDelay[0] - 0.1);
        Assert.Empty(shots); // the player's window

        shots = RunSeconds(m, 0.2);
        var s = Assert.Single(shots);
        Assert.True(s.ByCrew);
        Assert.Equal(1.0, s.Azimuth, 9);
        Assert.Equal(Ballistics.PitchFor(600, s.Velocity), s.Pitch, 9);
    }

    [Fact]
    public void BiggerCrewFiresSooner()
    {
        int CrewShots(int crew)
        {
            var m = TwoPlayers();
            m.SetCoins(0, 5000);
            for (int k = 0; k < crew; k++) m.BuyCrew(0);
            m.Fire(0, 1.0, 600);
            m.ClearEvents();
            return RunSeconds(m, 60).Count;
        }
        int one = CrewShots(1), three = CrewShots(3);
        Assert.True(three > one, $"1 gunner {one} shots, 3 gunners {three}");
    }

    [Fact]
    public void PlayerShotUpdatesOrderAndHoldStopsCrew()
    {
        var m = TwoPlayers();
        m.SetCoins(0, 400);
        m.BuyCrew(0);
        m.Fire(0, 1.0, 600);
        RunSeconds(m, m.Player(0).Stats.Reload + 0.5);
        Assert.Equal(FireResult.Ok, m.Fire(0, 2.0, 700)); // inside the window the player wins
        Assert.Equal(new CrewOrder(2.0, 700), m.Player(0).Order);

        m.SetCrewHold(0, true);
        m.ClearEvents();
        Assert.Empty(RunSeconds(m, 30));
        m.SetCrewHold(0, false);
        Assert.NotEmpty(RunSeconds(m, 5));
    }

    [Fact]
    public void CrewWaitsWhenOrderIsBeyondCurrentWeaponRange()
    {
        var m = TwoPlayers();
        m.SetCoins(0, 5000);
        m.BuyCrew(0);
        m.BuyWeapon(0, WeaponId.Mortar120);
        Assert.Equal(FireResult.Ok, m.Fire(0, 1.0, 1500));
        m.EquipWeapon(0, WeaponId.Mortar82); // 1200 m range
        m.ClearEvents();
        Assert.Empty(RunSeconds(m, 20));
    }
}
