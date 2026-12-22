using Artillery.Core;

public class MatchTests
{
    private static MatchState TwoPlayers(ulong seed = 11) =>
        new(seed, new[] { new PlayerSlot("A", false), new PlayerSlot("B", false) });

    [Theory]
    [InlineData(0, 110)] [InlineData(30, 110)] [InlineData(44, 55)] [InlineData(57.9, 110 * (1 - 27.9 / 28))]
    [InlineData(58, 0)] [InlineData(200, 0)]
    public void DamageFalloff(double d, double expected)
    {
        Assert.Equal(expected, DamageModel.At(d, 110, 28), 6);
    }

    [Fact]
    public void UpgradesChangeStats()
    {
        var s = WeaponStats.Compute(WeaponId.Mortar82, new[] { 1, 1, 1, 1 });
        Assert.Equal(1.1 * 0.82, s.SpreadDeg, 6);
        Assert.Equal(3 * 0.85, s.Reload, 6);
        Assert.Equal(110 * 1.2, s.Damage, 6);
        Assert.Equal(28 * 1.15, s.BlastRadius, 6);
    }

    [Fact]
    public void PassiveIncomeIsTwoPerSecond()
    {
        var m = TwoPlayers();
        for (int i = 0; i < 600; i++) m.Tick();
        Assert.Equal(20, m.Player(0).Coins, 3);
    }

    [Fact]
    public void ShopChecksMoney()
    {
        var m = TwoPlayers();
        Assert.Equal(ShopResult.NotEnoughCoins, m.BuyWeapon(0, WeaponId.Mortar120));
        m.SetCoins(0, 400);
        Assert.Equal(ShopResult.Ok, m.BuyWeapon(0, WeaponId.Mortar120));
        Assert.Equal(50, m.Player(0).Coins, 6);
        Assert.Equal(WeaponId.Mortar120, m.Player(0).Weapon);
        Assert.Equal(ShopResult.AlreadyOwned, m.BuyWeapon(0, WeaponId.Mortar120));
        Assert.Equal(ShopResult.NotOwned, m.EquipWeapon(0, WeaponId.Howitzer152));

        m.SetCoins(0, 1000);
        Assert.Equal(ShopResult.Ok, m.BuyUpgrade(0, UpgradeKind.Power));
        Assert.Equal(ShopResult.Ok, m.BuyUpgrade(0, UpgradeKind.Power));
        Assert.Equal(ShopResult.Ok, m.BuyUpgrade(0, UpgradeKind.Power));
        Assert.Equal(1000 - 150 - 300 - 520, m.Player(0).Coins, 6);
        Assert.Equal(ShopResult.MaxLevel, m.BuyUpgrade(0, UpgradeKind.Power));
    }

    [Fact]
    public void FireValidatesReloadAndRange()
    {
        var m = TwoPlayers();
        Assert.Equal(FireResult.OutOfRange, m.Fire(0, 0, 1300));
        Assert.Equal(FireResult.TooClose, m.Fire(0, 0, 10));
        Assert.Equal(FireResult.Ok, m.Fire(0, 0, 500));
        Assert.Equal(FireResult.Reloading, m.Fire(0, 0, 500));
        for (int i = 0; i < 3 * 60 + 1; i++) m.Tick();
        Assert.Equal(FireResult.Ok, m.Fire(0, 0, 500));
    }

    /// <summary>Puts a shell exactly on the target by aiming with the simulation (spread made irrelevant by retries).</summary>
    private static void HitUntil(MatchState m, int attacker, int target, Func<bool> done)
    {
        var a = m.Player(attacker);
        var tp = m.SpotOf(m.Player(target)).Position;
        var from = new Vec2(m.SpotOf(a).Position.X, m.SpotOf(a).Position.Z);
        var to = new Vec2(tp.X, tp.Z);
        for (int i = 0; i < 20000 && !done(); i++)
        {
            if (a.CanFire)
            {
                // Compensate wind and height difference with a few correction iterations.
                var aim = to;
                for (int k = 0; k < 6; k++)
                {
                    double d = Math.Min((aim - from).Length, a.Stats.Range);
                    var p = Ballistics.PredictImpact(m.MuzzleOf(a), Ballistics.AzimuthTo(from, aim),
                        Ballistics.PitchFor(d, a.Stats.LaunchSpeed), a.Stats.LaunchSpeed, m.CurrentWind, m.Map.Terrain);
                    aim += to - new Vec2(p.X, p.Z);
                }
                m.Fire(attacker, Ballistics.AzimuthTo(from, aim), Math.Clamp((aim - from).Length, 80, a.Stats.Range));
            }
            m.Tick();
        }
    }

    [Fact]
    public void DefenseIsSequentialAndPrivate()
    {
        var m = TwoPlayers();
        Assert.Equal(ShopResult.NotEnoughCoins, m.Execute(0, new BuyAirDefenseIntent()));
        Assert.Equal(new double[] { 0, .075, .15, .25, .45 }, Balance.AirDefenseChance);
        int level = 0;
        foreach (int cost in new[] { 300, 550, 900, 1500 })
        {
            m.SetCoins(0, cost);
            Assert.Equal(ShopResult.Ok, m.Execute(0, new BuyAirDefenseIntent()));
            Assert.Equal(0, m.Player(0).Coins);
            var msg = (SnapshotMsg)NetCodec.Decode(NetCodec.Encode(new SnapshotMsg(m.TakeSnapshot(0))));
            Assert.Equal(++level, msg.State.Players[0].AirDefense);
            Assert.Equal(0, m.TakeSnapshot(1).Players[0].AirDefense);
        }
        Assert.Equal(ShopResult.MaxLevel, m.BuyAirDefense(0));
    }

    [Fact]
    public void DefenseRollsOncePerThreatAndCancelsImpact()
    {
        int stopped = 0, landed = 0;
        for (ulong seed = 1; seed <= 40; seed++)
        {
            var m = TwoPlayers(seed);
            var target = m.Player(1);
            target.AirDefense = 4;
            m.Fire(0, 0, 400);
            var shell = m.Shells.Single();
            var delta = shell.PredictedImpact - m.SpotOf(target).Position;
            target.Offset += new Vec2(delta.X, delta.Z);
            while (m.Shells.Count > 0) m.Tick();
            if (m.Events.OfType<ShellIntercepted>().SingleOrDefault() is { } burst)
            {
                stopped++;
                Assert.True(burst.Position.Y > shell.PredictedImpact.Y + 10);
                Assert.Equal(-1, Assert.IsType<ShellIntercepted>(m.AsSeenBy(burst, 0)).DefenderId);
                Assert.False(m.IsRevealed(0, 1));
                Assert.DoesNotContain(m.Events, e => e is ShellImpact or BaseDamaged or BaseRevealed or MenKilled or FireStarted or CoinsChanged { Delta: > 1 });
                Assert.Equal(0, m.Player(0).DamageDealt);
            }
            else
            {
                landed++;
                Assert.Single(m.Events.OfType<ShellImpact>());
            }
        }
        Assert.InRange(stopped, 8, 29);
        Assert.Equal(40, stopped + landed);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void RocketDefenseChecksEachThreatIndependently(bool friendly, bool miss)
    {
        var m = new MatchState(11, new[] { new PlayerSlot("A", false, Team.Blue),
            new PlayerSlot("B", false, friendly ? Team.Blue : Team.Red) });
        var defender = m.Player(1);
        defender.AirDefense = 4;
        m.Player(0).AirDefense = 4;
        m.SetCoins(0, 2000);
        m.BuyWeapon(0, WeaponId.RocketLauncher);
        m.Fire(0, 1, 200);
        var shells = m.Shells.ToArray();
        var delta = shells[0].PredictedImpact - m.SpotOf(defender).Position;
        defender.Offset += new Vec2(delta.X + (miss ? 400 : 0), delta.Z);
        // Move the shooter beneath the salvo as well. Own shells must never be intercepted.
        var shift = shells[0].PredictedImpact - m.SpotOf(m.Player(0)).Position;
        m.Player(0).Offset += new Vec2(shift.X, shift.Z);
        m.Advance(30);
        var stopped = m.Events.OfType<ShellIntercepted>().ToArray();
        var hits = m.Events.OfType<ShellImpact>().ToArray();
        Assert.Equal(Enumerable.Range(0, 6), hits.Select(h => h.ShellIndex).Concat(stopped.Select(h => h.ShellIndex)).Order());
        if (friendly || miss) Assert.Empty(stopped);
        else
        {
            Assert.NotEmpty(stopped);
            Assert.NotEmpty(hits);
            Assert.All(stopped, h => Assert.Equal(1, h.DefenderId));
        }
    }

    [Fact]
    public void BotsBuyDefenseAfterWeapons()
    {
        var m = TwoPlayers();
        m.SetCoins(0, 10000);
        m.SetBot(0, true);
        m.Advance(5);
        Assert.Equal(0, m.Player(0).AirDefense);
        m.Advance(75);
        Assert.Contains(WeaponId.Howitzer152, m.Player(0).OwnedWeapons);
        Assert.True(m.Player(0).AirDefense > 0);
    }

    private static MatchState CloseDuel()
    {
        // Find a seed where the first two spots are within mortar range.
        for (ulong seed = 1; ; seed++)
        {
            var m = TwoPlayers(seed);
            if (Vec3.HorizontalDistance(m.SpotOf(m.Player(0)).Position, m.SpotOf(m.Player(1)).Position) < 1100)
                return m;
        }
    }

    [Fact]
    public void HitDamagesRevealsAndPays()
    {
        var m = CloseDuel();
        var events = new List<GameEvent>();
        HitUntil(m, 0, 1, () =>
        {
            events.AddRange(m.Events);
            m.ClearEvents();
            return m.Player(1).Hp < Balance.BaseHp;
        });
        var dmg = events.OfType<BaseDamaged>().First();
        Assert.Equal(1, dmg.TargetId);
        Assert.True(m.IsRevealed(0, 1));
        Assert.False(m.IsRevealed(1, 0));
        Assert.Contains(events, e => e is BaseRevealed r && r.ObserverId == 0 && r.TargetId == 1);
        // Coins: passive income + 0.6 × damage
        double dealt = events.OfType<BaseDamaged>().Sum(d => d.Damage);
        Assert.Equal(m.Time * 2 + 0.6 * dealt, m.Player(0).Coins, 3);
        Assert.Equal(Balance.BaseHp + Balance.BaseWallHp - dealt, m.Player(1).Hp + m.Player(1).WallHp, 6);
    }

    [Fact]
    public void TeammatesDoNotHurtEachOtherAndWinTogether()
    {
        MatchState m;
        ulong seed = 1;
        // The first two bases must be within mortar range
        do m = new MatchState(seed++, new[] { new PlayerSlot("A", false, Team.Blue), new PlayerSlot("B", false, Team.Blue), new PlayerSlot("C", false) });
        while (Vec3.HorizontalDistance(m.SpotOf(m.Player(0)).Position, m.SpotOf(m.Player(1)).Position) > 1100);
        int impacts = 0;
        HitUntil(m, 0, 1, () =>
        {
            impacts += m.Events.OfType<ShellImpact>().Count();
            m.ClearEvents();
            return impacts >= 10;
        });
        Assert.Equal(Balance.BaseHp, m.Player(1).Hp);
        Assert.Equal(Balance.BaseWallHp, m.Player(1).WallHp);

        Assert.True(m.IsRevealed(0, 1));
        Assert.False(m.IsRevealed(0, 2));
        m.Player(0).Kills = 2;
        m.Player(1).Kills = 2;
        m.Player(2).Kills = 3;
        while (!m.IsOver) m.Tick();
        Assert.True(m.AreAllies(0, m.WinnerId)); // 4 together beat 3
        Assert.False(m.AreAllies(2, m.WinnerId));
    }

    [Fact]
    public void DestroyedBaseForgetsCrewOrderButKeepsCrew()
    {
        var m = CloseDuel();
        m.SetCoins(1, Balance.CrewPrices[0]);
        Assert.Equal(ShopResult.Ok, m.BuyCrew(1));
        Assert.Equal(FireResult.Ok, m.Fire(1, 0.5, 300));
        int killed = 0;
        HitUntil(m, 0, 1, () =>
        {
            killed += m.Events.OfType<MenKilled>().Sum(k => k.CrewKilled);
            m.ClearEvents();
            return !m.Player(1).Alive;
        });
        Assert.Null(m.Player(1).Order);
        Assert.Equal(1 - killed, m.Player(1).Crew); // only shells kill gunners, losing the base does not
    }

    [Fact]
    public void DestroyedBaseLosesAFortLevelAndUnfinishedWork()
    {
        var m = CloseDuel();
        var v = m.Player(1);
        v.Builders = 1;
        v.AirDefense = 2;
        v.FortLevel = 2;
        v.Hp = v.MaxHp;
        m.SetCoins(1, Balance.FortPrices[2]);
        Assert.Equal(ShopResult.Ok, m.StartFortification(1));
        int killed = 0;
        HitUntil(m, 0, 1, () =>
        {
            killed += m.Events.OfType<MenKilled>().Sum(k => k.BuildersKilled);
            m.ClearEvents();
            return !m.Player(1).Alive;
        });
        Assert.Equal(1, v.AirDefense);
        Assert.Equal(1, v.FortLevel);
        Assert.False(v.IsBuilding);
        for (int i = 0; i < Balance.RespawnDelay * 60 + 2; i++) m.Tick();
        Assert.Equal(Balance.MaxHp(1), v.Hp, 6);
        Assert.Equal(1 - killed, v.Builders); // only shells kill builders, losing the base does not
    }

    [Fact]
    public void DestroyedBaseLosesCoinsAndRespawnsOnFreeSpot()
    {
        var m = CloseDuel();
        int oldSpot = m.Player(1).SpotIndex;
        double coinsBefore = 0;
        HitUntil(m, 0, 1, () =>
        {
            if (m.Player(1).Alive) coinsBefore = m.Player(1).Coins;
            return !m.Player(1).Alive;
        });
        var victim = m.Player(1);
        Assert.Equal(1, m.Player(0).Kills);
        Assert.Equal(coinsBefore * 0.75, victim.Coins, 0);
        Assert.False(m.IsRevealed(0, 1));

        for (int i = 0; i < Balance.RespawnDelay * 60 + 2; i++) m.Tick();
        Assert.True(victim.Alive);
        Assert.Equal(Balance.BaseHp, victim.Hp);
        Assert.NotEqual(oldSpot, victim.SpotIndex);
        Assert.NotEqual(m.Player(0).SpotIndex, victim.SpotIndex);
    }

    [Fact]
    public void RocketSalvoFiresSixShells()
    {
        var m = TwoPlayers();
        m.SetCoins(0, 2000);
        Assert.Equal(ShopResult.Ok, m.BuyWeapon(0, WeaponId.RocketLauncher));
        Assert.Equal(FireResult.Ok, m.Fire(0, 1, 1500));
        Assert.Equal(6, m.Shells.Count);
        var impacts = 0;
        for (int i = 0; i < 60 * 30; i++)
        {
            m.Tick();
            impacts += m.Events.OfType<ShellImpact>().Count();
            m.ClearEvents();
        }
        Assert.Equal(6, impacts);
    }

    [Fact]
    public void ClientReproducesServerShellFromShotEvent()
    {
        var m = TwoPlayers();
        m.Fire(0, 2.0, 900);
        var shot = m.Events.OfType<ShotFired>().Single();
        var client = ShotSpread.CreateShell(shot, shot.Origin, 0);
        while (!client.Step(m.Map.Terrain)) { }
        ShellImpact? impact = null;
        for (int i = 0; i < 60 * 30 && impact == null; i++)
        {
            m.Tick();
            impact = m.Events.OfType<ShellImpact>().FirstOrDefault();
        }
        Assert.NotNull(impact);
        Assert.Equal(impact!.Position, client.Position);
    }

    [Fact]
    public void IncomingWarningOnlyAfterApexAndNearBase()
    {
        var m = CloseDuel();
        var a = m.Player(0);
        var t = m.SpotOf(m.Player(1)).Position;
        var (az, d) = Ballistics.SolveAim(m.MuzzleOf(a), new Vec2(t.X, t.Z), a.Stats.LaunchSpeed, a.Stats.Range, m.CurrentWind, m.Map.Terrain);
        Assert.Equal(FireResult.Ok, m.Fire(0, az, d));
        var shell = m.Shells[0];
        bool warnedBeforeApex = false, warnedAfter = false;
        while (m.Shells.Count > 0)
        {
            m.Tick();
            if (m.Shells.Count == 0) break;
            if (shell.Sim.Velocity.Y > 0) warnedBeforeApex |= m.IsUnderFire(1);
            else warnedAfter |= m.IsUnderFire(1);
            Assert.False(m.IsUnderFire(0));
        }
        Assert.False(warnedBeforeApex);
        Assert.True(warnedAfter);
    }

    [Fact]
    public void BotMatchPlaysToTheEnd()
    {
        var slots = Enumerable.Range(0, 6).Select(i => new PlayerSlot($"Bot{i}", true)).ToList();
        var m = new MatchState(2024, slots);
        int guard = 0;
        while (!m.IsOver && guard++ < 60 * 60 * 20)
        {
            m.Tick();
            m.ClearEvents();
        }
        Assert.True(m.IsOver);
        Assert.True(m.Players.Sum(p => p.Kills) > 0);
        Assert.Contains(m.Players, p => p.Weapon != WeaponId.Mortar82);
    }
}

public class BotSkillTests
{
    [Fact]
    public void InAFullMatchADestroyedBaseAlwaysMoves()
    {
        var m = new MatchState(3, Enumerable.Range(0, Balance.MaxPlayers).Select(i => new PlayerSlot($"B{i}", true)).ToList());
        var spots = m.Players.Select(p => p.SpotIndex).ToArray();
        int respawns = 0;
        while (!m.IsOver)
        {
            m.Tick();
            foreach (var r in m.Events.OfType<PlayerRespawned>())
            {
                Assert.NotEqual(spots[r.PlayerId], r.SpotIndex);
                spots[r.PlayerId] = r.SpotIndex;
                respawns++;
            }
            m.ClearEvents();
        }
        Assert.True(respawns > 5);
    }

    [Fact]
    public void BotsHireABuilderAndFortify()
    {
        var m = new MatchState(3, new[] { new PlayerSlot("A", true), new PlayerSlot("B", true) });
        m.SetCoins(0, 5000);
        for (int i = 0; i < 60 * 60; i++) m.Tick();
        Assert.Contains(m.Events, e => e is FortificationStarted { PlayerId: 0 });
        Assert.Contains(WeaponId.RocketLauncher, m.Player(0).OwnedWeapons);
    }

    /// <summary>Average damage per shot over a few short bot matches.</summary>
    private static double DamagePerShot(BotSkill skill)
    {
        double dmg = 0;
        int shots = 0;
        foreach (ulong seed in new ulong[] { 5, 21, 404 })
        {
            var slots = Enumerable.Range(0, 6).Select(i => new PlayerSlot($"B{i}", true)).ToList();
            var m = new MatchState(seed, slots, default, skill);
            for (int t = 0; t < 60 * 180 && !m.IsOver; t++)
            {
                m.Tick();
                foreach (var e in m.Events)
                {
                    if (e is ShotFired) shots++;
                    else if (e is BaseDamaged d) dmg += d.Damage;
                }
                m.ClearEvents();
            }
        }
        return dmg / Math.Max(1, shots);
    }

    [Fact]
    public void HigherSkillHitsHarder()
    {
        double recruit = DamagePerShot(BotSkill.Recruit);
        double normal = DamagePerShot(BotSkill.Normal);
        double veteran = DamagePerShot(BotSkill.Veteran);
        Assert.True(recruit < normal && normal < veteran, $"recruit {recruit:0}, normal {normal:0}, veteran {veteran:0}");
        Assert.True(veteran > recruit * 3, $"recruit {recruit:0}, veteran {veteran:0}");
    }

    [Fact]
    public void SharpBotsLeaveTimeToSettleIn()
    {
        var slots = Enumerable.Range(0, 6).Select(i => new PlayerSlot($"B{i}", true)).ToList();
        var first = new List<double>();
        for (ulong seed = 1; seed <= 9; seed++)
        {
            var m = new MatchState(seed, slots, default, BotSkill.Veteran);
            while (!m.IsOver && !m.Events.Any(e => e is BaseDestroyed)) { m.ClearEvents(); m.Tick(); }
            first.Add(m.Time);
        }
        first.Sort();
        Assert.True(first[4] > 45, $"median first loss {first[4]:0} s");
    }

    [Fact]
    public void BotsThatReplaceLeaversUseTheMatchSkill()
    {
        var m = new MatchState(3, new[] { new PlayerSlot("A", false), new PlayerSlot("B", true) }, default, BotSkill.Easy);
        m.SetBot(0, true);
        Assert.Equal(BotSkill.Easy, m.BotSkill);
    }
}
