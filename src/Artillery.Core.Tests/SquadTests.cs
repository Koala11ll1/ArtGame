using Artillery.Core;

public class SquadTests
{
    private static MatchState Match(ulong seed = 11, params Team[] teams)
    {
        if (teams.Length == 0) teams = [Team.None, Team.None];
        var m = new MatchState(seed, teams.Select((t, i) => new PlayerSlot($"P{i}", false, t)).ToList());
        foreach (var p in m.Players) m.SetCoins(p.Id, 5000);
        return m;
    }

    private static Squad Hire(MatchState m, SquadKind kind = SquadKind.Assault, int from = 0, int to = 1)
    {
        Assert.Equal(HireResult.Ok, m.HireSquad(from, kind, m.Player(to).SpotIndex));
        return m.Squads[^1];
    }

    private static List<GameEvent> RunUntil(MatchState m, Func<bool> done, double seconds)
    {
        var log = new List<GameEvent>();
        for (double t = 0; t < seconds && !done(); t += Balance.Dt)
        {
            m.ClearEvents();
            m.Tick();
            log.AddRange(m.Events);
        }
        Assert.True(done(), $"not done in {seconds} s");
        return log;
    }

    [Theory]
    [InlineData(Biome.ForestHills)] [InlineData(Biome.Desert)] [InlineData(Biome.Mountains)]
    public void ThereIsAWayBetweenAllCircles(Biome biome)
    {
        var map = GameMap.Generate(7, new MapStyle(biome, DayTime.Night));
        foreach (var a in map.Spots)
            foreach (var b in map.Spots)
            {
                if (a == b) continue;
                var path = map.Paths.Between(a.Index, b.Index);
                Assert.Equal(a.CircleCenter, path[0]);
                Assert.Equal(b.CircleCenter, path[^1]);
                Assert.True(PathGrid.Length(path) <= 1.6 * (a.CircleCenter - b.CircleCenter).Length, $"{a.Index}→{b.Index}");
                Assert.All(path, p => Assert.True(Math.Abs(p.X) <= Balance.MapHalf && Math.Abs(p.Z) <= Balance.MapHalf));
            }
    }

    [Fact]
    public void HiringIsChecked()
    {
        var m = Match(11, Team.Blue, Team.Red, Team.Blue);
        int enemy = m.Player(1).SpotIndex;
        m.SetCoins(0, 599);
        Assert.Equal(HireResult.NotEnoughCoins, m.HireSquad(0, SquadKind.Assault, enemy));
        m.SetCoins(0, 5000);
        Assert.Equal(HireResult.NoTarget, m.HireSquad(0, SquadKind.Assault, m.Player(0).SpotIndex));
        Assert.Equal(HireResult.NoTarget, m.HireSquad(0, SquadKind.Assault, m.Player(2).SpotIndex));
        Assert.Equal(HireResult.NoTarget, m.HireSquad(0, SquadKind.Assault, -5));
        Assert.Equal(HireResult.NoTarget, m.HireSquad(0, SquadKind.Assault, 999));
        Assert.Equal(HireResult.Ok, m.HireSquad(0, SquadKind.Assault, enemy));
        Assert.Equal(4400, m.Player(0).Coins, 6);
        Assert.Equal(HireResult.Ok, m.HireSquad(0, SquadKind.Scouts, enemy));
        Assert.Equal(HireResult.Limit, m.HireSquad(0, SquadKind.Scouts, enemy));
        m.MoveBase(2);
        Assert.Equal(HireResult.Busy, m.HireSquad(2, SquadKind.Scouts, enemy));
    }

    [Fact]
    public void TheMarchTakesAsLongAsTheRoadIsLong()
    {
        var m = Match();
        var q = Hire(m);
        m.Player(1).Guards = 0;
        double road = PathGrid.Length(q.Path) - 2 * Balance.CircleRadius;
        double walk = Balance.TruckStop - Balance.CircleRadius;
        double expected = (road - walk) / Balance.TruckSpeed + walk / q.Def.Speed;
        RunUntil(m, () => q.State == SquadState.Searching, 600);
        Assert.InRange(m.Time, expected * 0.9, expected * 1.1);
        foreach (var man in q.Men) Assert.InRange((man.Position - q.Lead).Length, 0, 15);
    }

    [Fact]
    public void OnlyTheOwnersSideLearnsWhereTheCastleIs()
    {
        var m = Match(5, Team.Blue, Team.Red, Team.Blue, Team.Green);
        m.Player(1).Guards = 0;
        var q = Hire(m, SquadKind.Scouts);
        var log = RunUntil(m, () => m.IsRevealed(0, 1), 600);
        Assert.Contains(log, e => e is BaseRevealed { ObserverId: 0, TargetId: 1 });
        Assert.Contains(log, e => e is SquadSpotted { PlayerId: 1 });
        Assert.True(m.IsRevealed(2, 1));
        Assert.False(m.IsRevealed(3, 1));
        Assert.Equal(SquadState.Retreating, q.State); // scouts do not attack
        m.MoveBase(1);
        RunUntil(m, () => m.Player(1).MoveTimer <= 0, 10);
        Assert.False(m.IsRevealed(0, 1));
        RunUntil(m, () => m.Squads.Count == 0, 600);
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void AssaultTakesACastleNobodyDefends(bool cover)
    {
        var m = Match();
        m.Player(1).Guards = 0;
        if (cover) m.SetCover(1, true);
        var q = Hire(m);
        RunUntil(m, () => q.State == SquadState.Assaulting, 600);
        double start = m.Time, coins = m.Player(0).Coins;
        var log = RunUntil(m, () => !m.Player(1).Alive, 200);
        double expected = 1000 / (q.Def.WallDamage * (cover ? Balance.CoverDamage : 1));
        Assert.InRange(m.Time - start, expected - Balance.VolleyTime, expected * 1.1 + 15); // and the way to the walls
        Assert.Equal(1, m.Player(0).Kills);
        Assert.Equal(1000, log.OfType<SquadVolley>().Sum(v => v.Damage), 3);
        Assert.True(m.Player(0).Coins - coins > Balance.KillBonus + 600);
        // Nobody left there: on to the owner's next castle
        RunUntil(m, () => m.Player(1).Alive, 10);
        m.Tick();
        Assert.Equal(m.Player(1).SpotIndex, q.SpotIndex);
    }

    [Fact]
    public void SentriesShootBackButLoseToAFullSquad()
    {
        int taken = 0, wiped = 0, men = 0;
        for (ulong seed = 1; seed <= 24; seed++)
        {
            var m = Match(seed);
            var q = Hire(m);
            RunUntil(m, () => !m.Player(1).Alive || q.MenLeft == 0, 600);
            if (q.MenLeft == 0) wiped++; else taken++;
            men += q.MenLeft;
        }
        Assert.InRange(taken, 14, 23); // usually, not always
        Assert.True(men < taken * 5, $"taken {taken}, wiped {wiped}, men left {men}");
    }

    [Fact]
    public void AMortarShellKillsPartOfASquad()
    {
        for (int man = 0; man < 6; man++)
        {
            var m = Match();
            var q = Hire(m);
            RunUntil(m, () => q.State == SquadState.Marching, 600);
            double spread = m.Time + 5; // off the truck and in formation
            RunUntil(m, () => m.Time > spread, 10);
            var at = q.Men[man].Position;
            m.DebugShell(1, at);
            Assert.InRange(6 - q.MenLeft, 1, 4);
            Assert.Contains(m.Events, e => e is SquadHurt { AttackerId: 1, ByGuards: false });
        }
    }

    [Fact]
    public void WhoeverKillsTheLastManIsPaidAndOwnShellsDoNoHarm()
    {
        var m = Match(11, Team.Blue, Team.Red, Team.Blue);
        var q = Hire(m);
        RunUntil(m, () => q.State == SquadState.Marching, 600);
        m.DebugShell(2, q.Lead);
        m.DebugShell(0, q.Lead);
        Assert.Equal(6, q.MenLeft);
        double coins = m.Player(1).Coins;
        for (int i = 0; i < 4; i++) m.DebugShell(1, q.Lead);
        Assert.Equal(0, q.MenLeft);
        Assert.Equal(coins + Balance.SquadBounty * 600, m.Player(1).Coins, 6);
        m.Tick();
        Assert.Empty(m.Squads);
    }

    [Fact]
    public void SquadsAreSentOnlyToThoseWhoSeeThem()
    {
        var m = Match(5, Team.Blue, Team.Red, Team.Blue, Team.Green);
        var q = Hire(m);
        m.Tick();
        Assert.Equal(q.SpotIndex, Assert.Single(m.TakeSnapshot(0).Squads!).SpotIndex);
        Assert.Single(m.TakeSnapshot(2).Squads!);
        Assert.Empty(m.TakeSnapshot(1).Squads!);
        Assert.Empty(m.TakeSnapshot(3).Squads!);
        RunUntil(m, () => q.State == SquadState.Searching, 600);
        var seen = Assert.Single(m.TakeSnapshot(1).Squads!);
        Assert.Equal(-1, seen.SpotIndex); // the men, not their orders
        Assert.Empty(m.TakeSnapshot(3).Squads!);
    }

    [Fact]
    public void ARecalledSquadGoesHome()
    {
        var m = Match();
        var q = Hire(m);
        RunUntil(m, () => q.State == SquadState.Marching, 600);
        m.RecallSquad(1, q.Id); // not theirs
        Assert.Equal(SquadState.Marching, q.State);
        m.RecallSquad(0, q.Id);
        Assert.Equal(SquadState.Retreating, q.State);
        RunUntil(m, () => m.Squads.Count == 0, 600);
        Assert.False(m.IsRevealed(0, 1));
    }

    [Fact]
    public void BuildersPutUpNewSentries()
    {
        var m = Match();
        m.Player(0).Guards = m.Player(1).Guards = 2;
        m.BuyBuilder(0);
        for (int i = 0; i < 60 * (Balance.GuardReturnTime + 1); i++) m.Tick();
        Assert.Equal(3, m.Player(0).Guards);
        Assert.Equal(2, m.Player(1).Guards);
    }

    [Fact]
    public void AClientHiresASquadAndSeesItWalk()
    {
        var net = new NetTests.Net(fillTo: 2);
        var a = net.Join(1, "A");
        var b = net.Join(2, "B");
        Assert.True(net.Server.StartMatch());
        net.Pump();
        var server = net.Server.Match!;
        int me = a.Match!.Players.First(p => p.Name == "A").Id, enemy = 1 - me;
        server.SetCoins(me, 1000);
        a.Match.SetCoins(me, 1000);
        Assert.Equal(HireResult.Ok, a.Match.HireSquad(me, SquadKind.Assault, server.Player(enemy).SpotIndex));
        for (int i = 0; i < 60; i++) net.Tick();
        var real = Assert.Single(server.Squads);
        var shown = Assert.Single(a.Match.Squads);
        Assert.True((real.Position - shown.Position).Length < 5);
        Assert.Empty(b.Match!.Squads);
        // To the end: both clients agree with the server about the castle
        for (int i = 0; i < 60 * 150 && real.State != SquadState.Assaulting; i++) net.Tick();
        for (int i = 0; i < 60 * 20; i++) net.Tick();
        Assert.True(server.Player(enemy).WallHp < Balance.BaseWallHp);
        Assert.Equal(server.Player(enemy).WallHp, a.Match.Player(enemy).WallHp, 0);
        Assert.Equal(server.Player(enemy).WallHp, b.Match.Player(enemy).WallHp, 0);
        Assert.Equal(server.Player(enemy).Guards, b.Match.Player(enemy).Guards);
        Assert.DoesNotContain(net.Log, x => x.M is EventMsg { Event: SquadSpotted s } && x.Peer == 1 && s.PlayerId == enemy);
    }

    [Fact]
    public void SquadMessagesSurviveEncoding()
    {
        foreach (var e in new GameEvent[] { new SquadSpotted(1, 7, 0), new SquadHurt(7, 0, 1, SquadKind.Scouts, 2, 1, true),
                     new SquadVolley(7, 1, 0, 28, 500, 300.5), new GuardKilled(1, 0, 3) })
            Assert.Equal(e, Assert.IsType<EventMsg>(NetCodec.Decode(NetCodec.Encode(new EventMsg(e)))).Event);
        foreach (var i in new Intent[] { new HireSquadIntent(SquadKind.Assault, 4), new RecallSquadIntent(12) })
            Assert.Equal(i, Assert.IsType<IntentMsg>(NetCodec.Decode(NetCodec.Encode(new IntentMsg(i)))).Intent);
        var m = Match();
        Hire(m);
        m.Player(0).Guards = 1;
        var bytes = NetCodec.Encode(new SnapshotMsg(m.TakeSnapshot(0)));
        var back = Assert.IsType<SnapshotMsg>(NetCodec.Decode(bytes));
        Assert.Equal(bytes, NetCodec.Encode(back));
        Assert.Equal(1, back.State.Players[0].Guards);
        Assert.Equal(6, Assert.Single(back.State.Squads!).Men.Length);
    }

    [Fact]
    public void BotsSendSquads()
    {
        var m = new MatchState(3, Enumerable.Range(0, 6).Select(i => new PlayerSlot($"B{i}", true)).ToList());
        int most = 0;
        while (!m.IsOver && most == 0) { m.Tick(); m.ClearEvents(); most = m.Squads.Count; }
        Assert.True(most > 0);
    }
}
