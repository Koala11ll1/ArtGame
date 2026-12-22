using Artillery.Core;
using Net = NetTests.Net;

/// <summary>What the leader sets for a siege: how many bots, and how good.</summary>
public class SiegeSetupTests
{
    private static SetUpMatch SetUp(int defenders, int attackers, BotSkill skill = BotSkill.Normal) =>
        new(default, skill, GameMode.Siege, SiegeMapId.Palace, SiegeBotCount.Of(defenders, attackers));

    private static int Bots(SiegeMatch m, SiegeSide side) => m.Fighters.Count(f => f.IsBot && f.Side == side);

    [Fact]
    public void AsManyBotsAsAskedFor()
    {
        var people = new[] { new SiegeSeat("А", SiegeSide.Attack, 2, false), new SiegeSeat("Б", SiegeSide.Attack, 2, false) };
        var m = SiegeMatch.WithBots(1, people, bots: SiegeBotCount.Of(7, 3));
        Assert.Equal((7, 3), (Bots(m, SiegeSide.Defence), Bots(m, SiegeSide.Attack)));
        Assert.Equal(12, m.Fighters.Count);
        Assert.Equal(SiegeBotCount.Of(3, 7), SiegeBotCount.Of(7, 3).Swap());
        Assert.NotEmpty(SiegeBotCount.Of(7, 3).ToString()); // the lobby compares by it
        // People come first: a full side has no room for all twenty
        m = SiegeMatch.WithBots(1, people);
        Assert.Equal((20, 18), (Bots(m, SiegeSide.Defence), Bots(m, SiegeSide.Attack)));
        Assert.All(m.Fighters.GroupBy(f => (f.Side, f.Group)), g => Assert.Equal(Balance.GroupSize, g.Count()));
    }

    [Fact]
    public void TheLeaderSetsTheBotsAndASideMustNotBeEmpty()
    {
        var net = new Net();
        var a = net.Join(ServerSession.HostPeer, "A");
        var b = net.Join(21, "B");
        void Settle() { net.Pump(); for (int i = 0; i < 60; i++) net.Tick(); }
        b.SetReady(true);
        a.Send(SetUp(0, 0));
        Settle();
        Assert.Equal(StartProblem.NoOpponents, b.Lobby!.Problem()); // both defend
        a.Send(new StartRequest());
        Settle();
        Assert.Null(net.Server.Siege);
        b.Send(SetUp(20, 20)); // not the leader
        b.Send(new JoinGroup(SiegeSide.Attack, 1));
        Settle();
        Assert.Equal(StartProblem.None, a.Lobby!.Problem());
        a.Send(SetUp(4, 0, BotSkill.Hard));
        Settle();
        Assert.Equal((4, 0, BotSkill.Hard), (b.Lobby!.BotsOn(SiegeSide.Defence), b.Lobby.BotsOn(SiegeSide.Attack), b.Lobby.BotSkill));
        a.Send(new StartRequest());
        Settle();
        Assert.Equal((4, 0), (Bots(net.Server.Siege!, SiegeSide.Defence), Bots(net.Server.Siege!, SiegeSide.Attack)));
        Assert.Equal(6, b.Siege!.Fighters.Count);
    }

    [Fact]
    public void MoreBotsThanASideHoldsAreRefused()
    {
        var setUp = SetUp(3, 20);
        var bytes = NetCodec.Encode(setUp);
        Assert.Equal(setUp, NetCodec.Decode(bytes));
        bytes[^1] = 21;
        Assert.ThrowsAny<Exception>(() => NetCodec.Decode(bytes));
    }

    [Fact]
    public void BetterBotsHitSoonerAndMoreOften()
    {
        double Hurt(BotSkill skill)
        {
            double all = 0;
            for (ulong seed = 1; seed <= 6; seed++)
            {
                var m = SiegeMatch.WithBots(seed, new[] { new SiegeSeat("А", SiegeSide.Attack, 0, false) }, bots: SiegeBotCount.Of(1, 0), skill: skill);
                m.Hurt += (who, by, damage) => { if (who == 0 && by == 1) all += damage; };
                // Eye to eye on the open field, the target stands still
                var at = m.World.Attack[0].Feet;
                m.Fighters[0].Body = new ArenaBody(at + new Vec3(0, 0, -20));
                for (int i = 0; i < 150; i++)
                {
                    m.Fighters[1].Body = new ArenaBody(at);
                    m.Fighters[0].Health = Balance.BodyHealth;
                    m.Tick();
                }
            }
            return all;
        }
        double recruit = Hurt(BotSkill.Recruit), normal = Hurt(BotSkill.Normal), veteran = Hurt(BotSkill.Veteran);
        Assert.True(recruit < normal && normal < veteran, $"{recruit} {normal} {veteran}");
    }

    /// <summary>A few bots without a person still go for the throne.</summary>
    [Fact]
    public void AHandfulStillStormsTheCastle()
    {
        var m = SiegeMatch.WithBots(3, Array.Empty<SiegeSeat>(), bots: SiegeBotCount.Of(1, 3));
        while (m.Winner == null && !m.Fighters.Any(f => f.Alive && f.Side == SiegeSide.Attack && m.AtThrone(f))) m.Tick();
        Assert.NotEqual(SiegeSide.Defence, m.Winner);
    }
}
