using Xunit;

namespace Artillery.Core.Tests;

/// <summary>Gun drill, cover, fire, moving the base, waves, and several people at one gun.</summary>
public class CoopTests
{
    private static MatchState Two(ulong seed = 5) =>
        new(seed, new[] { new PlayerSlot("A", false), new PlayerSlot("B", false) });

    private static void Run(MatchState m, double seconds)
    {
        for (int i = 0; i < seconds / Balance.Dt; i++) m.Tick();
    }

    private static void RunTo(MatchState m, int player, double progress)
    {
        for (int i = 0; i < 2000 && m.Player(player).ReloadProgress < progress; i++) m.Tick();
    }

    [Fact]
    public void GoodDrillReloadsFasterAndShootsStraighter()
    {
        var m = Two();
        Assert.Equal(FireResult.Ok, m.Fire(0, 0, 500));
        double start = m.Time;
        foreach (double mark in Balance.LoadMarks)
        {
            RunTo(m, 0, mark);
            m.LoadStep(0, m.Player(0).ReloadProgress);
        }
        Assert.Equal(Balance.LoadSteps, m.Player(0).LoadStage);
        RunTo(m, 0, 1);
        double saved = m.Player(0).Stats.Reload - (m.Time - start);
        Assert.InRange(saved, 0.3 * 3, 0.4 * 3); // 3 × 12% of 3 s

        m.ClearEvents();
        m.Fire(0, 0, 500);
        var shot = m.Events.OfType<ShotFired>().Single();
        Assert.Equal(m.Player(0).Stats.SpreadDeg * Balance.PerfectLoadSpread, shot.SpreadDeg, 6);
        Assert.Equal(0, m.Player(0).LoadStage);
    }

    [Fact]
    public void BadTimingEndsTheDrillAndLyingAboutItDoesNotHelp()
    {
        var m = Two();
        m.Fire(0, 0, 500);
        RunTo(m, 0, 0.05);
        double before = m.Player(0).ReloadTimer;
        m.LoadStep(0, Balance.LoadMarks[0]); // claims the right moment, much too early
        Assert.Equal(-1, m.Player(0).LoadStage);
        Assert.True(m.Player(0).ReloadTimer > before);
        RunTo(m, 0, Balance.LoadMarks[0]);
        double timer = m.Player(0).ReloadTimer;
        m.LoadStep(0, Balance.LoadMarks[0]);
        Assert.Equal(timer, m.Player(0).ReloadTimer); // one mistake per shot
    }

    [Fact]
    public void CoverStopsTheGunAndSoftensHits()
    {
        double Damage(bool cover)
        {
            var m = Two(FindCloseSeed());
            if (cover) m.SetCover(1, true);
            Assert.Equal(cover ? FireResult.Busy : FireResult.Ok, m.Fire(1, 0, 500));
            for (int i = 0; i < 40 && !m.Events.OfType<BaseDamaged>().Any(); i++) { ShootAt(m, 0, 1); Run(m, 3.1); }
            return m.Events.OfType<BaseDamaged>().First().Damage;
        }
        Assert.Equal(Damage(false) * Balance.CoverDamage, Damage(true), 3);
    }

    private static ulong FindCloseSeed()
    {
        ulong seed = 1;
        while (true)
        {
            var m = Two(seed);
            if (Vec3.HorizontalDistance(m.SpotOf(m.Player(0)).Position, m.SpotOf(m.Player(1)).Position) < 1100) return seed;
            seed++;
        }
    }

    private static void ShootAt(MatchState m, int from, int to)
    {
        var p = m.Player(from);
        var at = m.SpotOf(m.Player(to)).Position;
        var (az, d) = Ballistics.SolveAim(m.MuzzleOf(p), new Vec2(at.X, at.Z), p.Stats.LaunchSpeed, p.Stats.Range, m.CurrentWind, m.Map.Terrain);
        m.Fire(from, az, d);
    }

    [Fact]
    public void FireBurnsTheKeepUntilPutOutButNeverDestroysIt()
    {
        var m = Two();
        var p = m.Player(0);
        p.Fire = 1;
        Run(m, 5);
        double hp = p.Hp;
        Assert.InRange(hp, Balance.BaseHp - 55, Balance.BaseHp - 30);
        for (int i = 0; i < 300 && p.Fire > 0; i++) { m.Douse(0); m.Tick(); }
        Assert.Equal(0, p.Fire);
        Assert.True(Balance.BaseHp - p.Hp < 75, $"hp {p.Hp}"); // put out in about a second and a half

        p.Hp = 2;
        p.Fire = 1;
        Run(m, 10);
        Assert.True(p.Alive);
        Assert.Equal(1, p.Hp);
    }

    [Fact]
    public void MovingTheBaseCostsTimeAndMoneyAndHidesIt()
    {
        var m = Two(FindCloseSeed());
        Assert.Equal(ShopResult.NotEnoughCoins, m.MoveBase(1));
        for (int i = 0; i < 60 && !m.IsRevealed(0, 1); i++) { ShootAt(m, 0, 1); Run(m, 3.1); }
        Assert.True(m.IsRevealed(0, 1));
        int spot = m.Player(1).SpotIndex;
        double hp = m.Player(1).Hp;
        m.SetCoins(1, Balance.MovePrice);
        Assert.Equal(ShopResult.Ok, m.MoveBase(1));
        Assert.Equal(FireResult.Busy, m.Fire(1, 0, 500));
        Assert.Equal(ShopResult.Busy, m.MoveBase(1));
        Run(m, Balance.MoveTime + 0.1);
        Assert.NotEqual(spot, m.Player(1).SpotIndex);
        Assert.False(m.IsRevealed(0, 1));
        Assert.True(m.Player(1).Hp <= hp);
        Assert.Equal(FireResult.Ok, m.Fire(1, 0, 500));
    }

    private static void Empty(MatchState m, int player)
    {
        while (m.Player(player).Rounds > 0)
        {
            Assert.Equal(FireResult.Ok, m.Fire(player, 0, 500));
            Run(m, 3.1);
        }
    }

    [Fact]
    public void AmmunitionRunsOutAndAManBringsTheNextCrate()
    {
        var m = Two();
        var p = m.Player(0);
        Assert.Equal(ShopResult.MaxLevel, m.Restock(0));
        Empty(m, 0);
        Assert.False(p.CanFire);
        Assert.Equal(FireResult.NoAmmo, m.Fire(0, 0, 500));
        Run(m, 30);
        Assert.Equal(0, p.Rounds); // the player decides when to go

        Assert.Equal(ShopResult.Ok, m.Restock(0));
        Assert.Equal(ShopResult.Busy, m.Restock(0));
        Run(m, Balance.RestockTime - 1);
        Assert.Equal(FireResult.Busy, m.Fire(0, 0, 500)); // nobody at the gun
        Run(m, 1.1);
        Assert.Equal(p.MaxRounds, p.Rounds);
        Run(m, 3.1);
        Assert.Equal(FireResult.Ok, m.Fire(0, 0, 500));
    }

    [Fact]
    public void HiredGunnersFetchTheNextCrateWhileTheGunFires()
    {
        var m = Two();
        var p = m.Player(0);
        m.SetCoins(0, 1000);
        m.BuyCrew(0);
        m.Fire(0, 0, 500);
        bool went = false;
        for (int i = 0; i < 60 * 120; i++)
        {
            m.Tick();
            went |= p.RestockTimer > 0;
            Assert.True(p.Rounds > 0);
            Assert.False(p.GunLeft);
        }
        Assert.True(went);
    }

    [Fact]
    public void ThePlayerCanCarryACrateButNotFasterThanAWalk()
    {
        var m = Two();
        var p = m.Player(0);
        Empty(m, 0);
        Assert.Equal(ShopResult.Busy, m.PlaceCrate(0));
        Assert.Equal(ShopResult.Ok, m.TakeCrate(0));
        Assert.Equal(ShopResult.Busy, m.PlaceCrate(0));
        Run(m, Balance.CarryMinTime + 0.1);
        Assert.Equal(ShopResult.Ok, m.PlaceCrate(0));
        Assert.Equal(p.MaxRounds, p.Rounds);
        Assert.False(p.Carrying);
    }

    [Fact]
    public void AmmunitionIsPerWeaponAndOthersDoNotSeeIt()
    {
        var m = Two();
        m.SetCoins(0, 1000);
        m.Fire(0, 0, 500);
        m.BuyWeapon(0, WeaponId.Mortar120);
        Assert.Equal(m.Player(0).MaxRounds, m.Player(0).Rounds);
        var replica = MatchState.Replica(5, new[] { new PlayerSlot("A", false), new PlayerSlot("B", false) });
        var sent = (SnapshotMsg)NetCodec.Decode(NetCodec.Encode(new SnapshotMsg(m.TakeSnapshot(0))));
        replica.ApplySnapshot(sent.State);
        m.EquipWeapon(0, WeaponId.Mortar82);
        replica.EquipWeapon(0, WeaponId.Mortar82);
        Assert.Equal(Balance.Weapon(WeaponId.Mortar82).Rounds - 1, m.Player(0).Rounds);
        Assert.Equal(m.Player(0).Rounds, replica.Player(0).Rounds);
        Assert.Null(m.TakeSnapshot(1).Players[0].Ammo);
    }

    private static MatchState WaveMatch(int defenders, bool bots, ulong seed = 3, BotSkill skill = BotSkill.Normal) =>
        new(seed, Waves.Slots(Enumerable.Range(0, defenders).Select(i => new PlayerSlot($"D{i}", bots)), ServerSession.BotNames), botSkill: skill, mode: GameMode.Waves);

    [Fact]
    public void WavesComeOneByOneAndEndInDefeatWithoutDefence()
    {
        var m = WaveMatch(1, bots: false);
        Assert.Equal(1, m.Players.Count(p => p.Alive));
        Run(m, Balance.WaveBreakTime + 0.1);
        Assert.Equal(1, m.Wave.Number);
        Assert.Equal(1 + Balance.WaveSize(1, 1), m.Players.Count(p => p.Alive));
        for (int i = 0; i < 60 * 60 * 40 && !m.IsOver; i++) m.Tick();
        Assert.True(m.IsOver);
        if (m.Wave.Number < Balance.WaveCount) Assert.True(m.IsAttacker(m.Player(m.WinnerId)));
    }

    [Fact]
    public void BeatingTheLastWaveWins()
    {
        var m = WaveMatch(2, bots: false);
        for (int wave = 1; wave <= Balance.WaveCount; wave++)
        {
            Run(m, Balance.WaveBreakTime + 0.1);
            Assert.Equal(wave, m.Wave.Number);
            Assert.Equal(Math.Min(Balance.WaveSize(wave, 2), 8), m.Players.Count(p => m.IsAttacker(p) && p.Alive));
            double coins = m.Player(0).Coins;
            foreach (var a in m.Players.Where(m.IsAttacker)) a.Alive = false;
            m.Tick();
            Assert.True(m.Player(0).Coins >= coins + Balance.WaveReward(wave));
        }
        Assert.True(m.IsOver);
        Assert.False(m.IsAttacker(m.Player(m.WinnerId)));
    }

    [Fact]
    public void FallenDefendersStayOutOnceTheSpareCastlesAreGone()
    {
        var m = WaveMatch(1, bots: false, skill: BotSkill.Veteran);
        for (int i = 0; i < 60 * 60 * 40 && !m.IsOver; i++) m.Tick();
        Assert.Equal(0, m.Wave.Lives);
        Assert.Equal(Balance.WaveLives(1) + 1, m.Player(0).Deaths);
        Assert.True(m.IsAttacker(m.Player(m.WinnerId)));
    }

    // ───── Network ─────

    private static (NetTests.Net net, ClientSession gunner, ClientSession mate, ClientSession enemy) SharedGun()
    {
        var net = new NetTests.Net(fillTo: 2);
        var a = net.Join(10, "A");
        var b = net.Join(11, "B");
        var c = net.Join(12, "C");
        b.Send(new JoinCrew("A"));
        net.Pump();
        Assert.Equal("A", c.Lobby!.Players[1].CrewOf);
        Assert.Equal(2, c.Lobby.Castles.Count());
        net.Server.StartMatch();
        net.Pump();
        return (net, a, b, c);
    }

    [Fact]
    public void CrewSharesOneCastleAndKeepsToItsPosts()
    {
        var (net, a, b, c) = SharedGun();
        Assert.Equal(2, net.Server.Match!.Players.Count);
        Assert.Equal((0, 0, 1), (a.LocalId, b.LocalId, c.LocalId));
        Assert.Equal((Station.Gunner, Station.Loader), (a.Station, b.Station));

        b.Match!.Fire(0, 1, 500); // the loader may not fire
        net.Pump();
        Assert.Empty(net.Server.Match.Shells);
        a.Send(new AimMsg(1.5, 640));
        a.Match!.Fire(0, 1, 500);
        net.Pump();
        Assert.Single(net.Server.Match.Shells);
        Assert.Equal(new AimMsg(1.5, 640), b.CrewAim);
        Assert.Null(c.CrewAim);

        while (net.Server.Match.Player(0).ReloadProgress < Balance.LoadMarks[0]) net.Tick();
        a.Match.LoadStep(0, Balance.LoadMarks[0]); // nor may the gunner load
        net.Pump();
        Assert.Equal(0, net.Server.Match.Player(0).LoadStage);
        b.Match.LoadStep(0, Balance.LoadMarks[0]);
        net.Tick();
        net.Tick();
        Assert.Equal(1, net.Server.Match.Player(0).LoadStage);
        Assert.Equal(1, a.Match.Player(0).LoadStage);
    }

    [Fact]
    public void GunAndBreechHaveOnePersonEachAndTakingAPostSwaps()
    {
        var (net, a, b, _) = SharedGun();
        b.Send(new SetStation(Station.Gunner));
        net.Pump();
        Assert.Equal((Station.Loader, Station.Gunner), (a.Station, b.Station));
        Assert.False(a.Serves(Station.Gunner));
        b.Send(new SetStation(Station.Spotter)); // the gun must not be left without a gunner
        net.Pump();
        Assert.Equal((Station.Gunner, Station.Spotter), (a.Station, b.Station));
        Assert.False(a.Serves(Station.Loader));
        Assert.False(b.Serves(Station.Loader));
    }

    [Fact]
    public void WalkersAreShownToTheirSideUnderTheirOwnName()
    {
        var (net, a, b, c) = SharedGun();
        WalkerMsg? seen = null, leaked = null, echo = null;
        a.Walked += w => seen = w;
        b.Walked += w => echo = w;
        c.Walked += w => leaked = w;
        b.Send(new WalkerMsg("fake", 7, default(PlayerLook) with { Character = CharacterStyle.Scout }, 500, 2, 0, 1, true, false));
        net.Pump();
        Assert.Equal(("B", 0, 60.0, 2.0, true), (seen!.Name, seen.PlayerId, seen.X, seen.Z, seen.Out));
        Assert.Null(leaked);
        Assert.Null(echo);
    }

    [Fact]
    public void TheGunPassesOnWhenItsGunnerLeavesAndAnyoneCanComeBack()
    {
        var (net, a, b, _) = SharedGun();
        net.Leave(10);
        Assert.False(net.Server.Match!.Player(0).IsBot); // B is still there
        net.Pump();
        Assert.True(b.Serves(Station.Gunner));
        b.Match!.Fire(0, 1, 500);
        net.Pump();
        Assert.Single(net.Server.Match.Shells);

        var back = net.Join(13, "A", a.RejoinKey);
        Assert.Equal(ClientSession.State.Match, back.Current);
        Assert.Equal((Station.Loader, Station.Gunner), (back.Station, b.Station)); // B keeps the gun B took over
        Assert.Equal(2, b.Crew.Mates.Length);

        net.Leave(13);
        net.Leave(11);
        Assert.True(net.Server.Match.Player(0).IsBot);
    }

    [Fact]
    public void OnlyTheSpotterGetsCorrectionsAndOnlyTheSideSeesMarks()
    {
        var (net, a, b, c) = SharedGun();
        b.Send(new SetStation(Station.Spotter));
        net.Pump();
        Assert.False(a.Serves(Station.Loader)); // the gunner never loads for someone else
        MarkMsg? seen = null, leaked = null;
        a.Marked += k => seen = k;
        c.Marked += k => leaked = k;
        b.Send(new MarkMsg("someone else", 10, 20));
        net.Pump();
        Assert.Equal(new MarkMsg("B", 10, 20), seen);
        Assert.Null(leaked);

        var m = net.Server.Match!;
        m.SetCoins(0, 5000);
        m.BuyWeapon(0, WeaponId.Howitzer152);
        m.BuyWeapon(0, WeaponId.RocketLauncher);
        bool mate = false, others = false;
        for (int i = 0; i < 60 * 60 && !mate; i++)
        {
            net.Tick();
            if (m.Player(0).CanFire) ShootAt(m, 0, 1);
            mate |= b.Match!.Events.OfType<SpotReport>().Any();
            others |= a.Match!.Events.OfType<SpotReport>().Any() || c.Match!.Events.OfType<SpotReport>().Any();
        }
        Assert.True(mate);
        Assert.False(others);
    }

    [Fact]
    public void CommanderLeavingTheLobbyFreesTheCrew()
    {
        var net = new NetTests.Net();
        net.Join(10, "A");
        var b = net.Join(11, "B");
        var c = net.Join(12, "C");
        b.Send(new JoinCrew("A"));
        c.Send(new JoinCrew("B")); // B has no castle to serve in
        net.Pump();
        Assert.Equal("", c.Lobby!.Players[2].CrewOf);
        net.Leave(10);
        Assert.All(b.Lobby!.Players, p => Assert.Equal("", p.CrewOf));
    }

    [Fact]
    public void WavesWorkOverTheNetwork()
    {
        var net = new NetTests.Net();
        var a = net.Join(10, "A");
        a.Send(new SetUpMatch(default, BotSkill.Normal, GameMode.Waves));
        a.Send(new StartRequest());
        net.Pump();
        for (int i = 0; i < 60 * 17; i++) net.Tick();
        Assert.Equal(GameMode.Waves, a.Match!.Mode);
        Assert.Equal(1, a.Match.Wave.Number);
        Assert.Equal(net.Server.Match!.Players.Select(p => p.Alive), a.Match.Players.Select(p => p.Alive));
    }

    [Fact]
    public void NewMessagesSurviveTheCodec()
    {
        NetMessage[] all =
        {
            new JoinCrew("A"), new SetStation(Station.Spotter), new AimMsg(1, 2), new MarkMsg("A", 3, 4), new SetUpMatch(default, BotSkill.Easy, GameMode.Waves),
            new IntentMsg(new LoadStepIntent(0.5)), new IntentMsg(new SetCoverIntent(true)), new IntentMsg(new DouseIntent()), new IntentMsg(new MoveBaseIntent()),
            new IntentMsg(new RestockIntent()), new IntentMsg(new TakeCrateIntent()), new IntentMsg(new PlaceCrateIntent()),
            new EventMsg(new LoadStepped(1, -1)), new EventMsg(new FireStarted(2)), new EventMsg(new BaseMoved(1, 3)),
            new EventMsg(new SpotReport(1, 2, -25, 50)), new WalkerMsg("A", 1, default(PlayerLook) with { Character = CharacterStyle.Medic }, 1, 2, -3, 4, true, true), new EventMsg(new WaveStarted(2, 3)), new EventMsg(new WaveEnded(2, 250)),
        };
        foreach (var m in all) Assert.Equal(m, NetCodec.Decode(NetCodec.Encode(m)));
        var crew = (CrewMsg)NetCodec.Decode(NetCodec.Encode(new CrewMsg(new[] { new CrewMate("A", Station.Loader) }, 0)));
        Assert.Equal(new CrewMate("A", Station.Loader), crew.Mates.Single());
        Assert.Throws<InvalidDataException>(() => NetCodec.Decode(NetCodec.Encode(new AimMsg(double.NaN, 1))));
    }
}
