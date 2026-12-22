using Artillery.Core;

public class NetTests
{
    private static byte[] RoundTrip(NetMessage m)
    {
        var bytes = NetCodec.Encode(m);
        var back = NetCodec.Decode(bytes);
        Assert.Equal(m.GetType(), back.GetType());
        Assert.Equal(bytes, NetCodec.Encode(back));
        return bytes;
    }

    [Fact]
    public void EveryMessageSurvivesEncoding()
    {
        var m = new MatchState(5, new[] { new PlayerSlot("Влад", false), new PlayerSlot("B", true) });
        m.SetCoins(0, 5000);
        m.BuyCrew(0);
        m.BuyUpgrade(0, UpgradeKind.Power);
        m.Fire(0, 1.0, 600);
        for (int i = 0; i < 2000; i++) m.Tick();
        Assert.True(m.Events.Count > 3);
        foreach (var e in m.Events) RoundTrip(new EventMsg(e));
        RoundTrip(new EventMsg(new BaseRevealed(0, 1, 3, new Vec3(1, 2, 3))));
        RoundTrip(new EventMsg(new ShellIntercepted(4, 2, 1, -1, new Vec3(12, 45, 37))));
        RoundTrip(new EventMsg(new MatchEnded(1)));
        var men = (EventMsg)NetCodec.Decode(RoundTrip(new EventMsg(new MenKilled(1, 0, 1, 1, 2, 0))));
        Assert.Equal(new MenKilled(1, 0, 1, 1, 2, 0), men.Event);
        var dmg = (EventMsg)NetCodec.Decode(RoundTrip(new EventMsg(new BaseDamaged(1, 0, 70, 570, 349))));
        Assert.Equal(349, ((BaseDamaged)dmg.Event).WallHpLeft);
        RoundTrip(new SnapshotMsg(m.TakeSnapshot(0)));
        RoundTrip(new Hello("Влад", NetCodec.Protocol, 77, "замок"));
        RoundTrip(new KickPlayer("Влад"));
        RoundTrip(new PeopleMsg(new[] { "A", "Б" }));
        RoundTrip(new SetProfile("Влад", Team.Green, new PlayerLook(CamoStyle.Night, HatStyle.Boonie, KitStyle.Scarf, StoneStyle.RedBrick, RoofStyle.Blue, TowerStyle.Flat, BannerStyle.Halves)));
        RoundTrip(new SetUpMatch(new MapStyle(Biome.Mountains, DayTime.Day), BotSkill.Hard));
        RoundTrip(new StartRequest());
        RoundTrip(new Say("привіт", true));
        RoundTrip(new ChatMsg("Влад", Team.Red, true, "привіт"));
        var bad = NetCodec.Encode(new SetProfile("x", Team.None, default));
        bad[^1] = 200;
        Assert.Equal(default, Assert.IsType<SetProfile>(NetCodec.Decode(bad)).Look);
        RoundTrip(new SetReady(true));
        RoundTrip(new Rejected(RejectReason.Full));
        RoundTrip(new LobbyInfo("srv", 6, new[] { new LobbyPlayer("A", true, true), new LobbyPlayer("Б", false, false) }, 1));
        RoundTrip(new MatchStart(77, new[] { new PlayerSlot("A", false) }, 0, m.TakeSnapshot(0), new[] { new BaseRevealed(0, 1, 2, new Vec3(4, 5, 6)) }));
        var lobby = (LobbyInfo)NetCodec.Decode(RoundTrip(new LobbyInfo("srv", 4, new[] { new LobbyPlayer("A", true, true) }, 0, new MapStyle(Biome.Desert, DayTime.Day), BotSkill.Recruit)));
        Assert.Equal(new MapStyle(Biome.Desert, DayTime.Day), lobby.Style);
        Assert.Equal(BotSkill.Recruit, lobby.BotSkill);
        var start = (MatchStart)NetCodec.Decode(RoundTrip(new MatchStart(7, new[] { new PlayerSlot("A", false) }, 0, m.TakeSnapshot(0),
            Array.Empty<BaseRevealed>(), new MapStyle(Biome.Mountains, DayTime.Day), 99)));
        Assert.Equal(new MapStyle(Biome.Mountains, DayTime.Day), start.Style);
        Assert.Equal(99UL, start.RejoinKey);
        foreach (var i in new Intent[]
                 {
                     new FireIntent(1.5, 800), new BuyWeaponIntent(WeaponId.Howitzer152), new EquipWeaponIntent(WeaponId.Mortar82),
                     new BuyUpgradeIntent(UpgradeKind.Radius), new BuyCrewIntent(), new SetCrewHoldIntent(true), new BuyBuilderIntent(), new BuyAirDefenseIntent(),
                     new StartFortificationIntent(),
                 })
            RoundTrip(new IntentMsg(i));
    }

    [Fact]
    public void GarbageIsRejected()
    {
        var good = NetCodec.Encode(new IntentMsg(new FireIntent(1, 500)));
        Assert.Throws<InvalidDataException>(() => NetCodec.Decode(good[..^3]));
        Assert.Throws<InvalidDataException>(() => NetCodec.Decode(new byte[] { 99, 1, 2 }));
        Assert.Throws<InvalidDataException>(() => NetCodec.Decode(Array.Empty<byte>()));
        Assert.Throws<InvalidDataException>(() => NetCodec.Decode(NetCodec.Encode(new IntentMsg(new FireIntent(double.NaN, 500)))));
        Assert.Throws<InvalidDataException>(() => NetCodec.Decode(new byte[] { 3, 2, 9 })); // weapon 9
        var rng = new Random(1);
        for (int i = 0; i < 2000; i++)
        {
            var junk = new byte[rng.Next(1, 60)];
            rng.NextBytes(junk);
            try { NetCodec.Decode(junk); } catch (InvalidDataException) { }
        }
    }

    [Fact]
    public void NamesAreCleanedAndShortened()
    {
        Assert.Equal("Влад", NetCodec.Name("  Влад\n"));
        Assert.Equal("?", NetCodec.Name("   "));
        Assert.Equal(NetCodec.MaxNameLength, NetCodec.Name(new string('x', 50)).Length);
    }

    /// <summary>Server plus clients in memory; every message goes through the codec.</summary>
    internal sealed class Net
    {
        public readonly ServerSession Server;
        public readonly Dictionary<int, ClientSession> Clients = new();
        public readonly List<(int Peer, NetMessage M)> Log = new();

        public Net(int fillTo = 6) => Server = new ServerSession("test", fillTo, () => 4242, new Rng(1).NextULong);

        public ClientSession Join(int peer, string name, ulong rejoinKey = 0, string password = "", string address = "")
        {
            var c = new ClientSession(name, rejoinKey, password);
            Clients[peer] = c;
            Server.Connect(peer, address);
            Pump();
            return c;
        }

        public void Leave(int peer)
        {
            Clients.Remove(peer);
            Server.Disconnect(peer);
            Pump();
        }

        public void Pump()
        {
            foreach (var (peer, c) in Clients.ToList())
                foreach (var m in c.TakeOutgoing())
                    Server.Receive(peer, NetCodec.Encode(m));
            foreach (var (peer, m) in Server.TakeOutgoing())
            {
                Log.Add((peer, m));
                if (Clients.TryGetValue(peer, out var c)) c.Receive(NetCodec.Decode(NetCodec.Encode(m)));
            }
            foreach (var k in Server.TakeKicks()) Clients.Remove(k);
        }

        public void Tick()
        {
            Server.Tick();
            foreach (var c in Clients.Values) c.Match?.Tick();
            Pump();
        }
    }

    [Fact]
    public void HostPicksTheMapAndClientsBuildTheSameTerrain()
    {
        var net = new Net();
        var host = net.Join(ServerSession.HostPeer, "Vlad");
        var a = net.Join(20, "Petro");
        var style = new MapStyle(Biome.Mountains, DayTime.Day);
        net.Server.SetStyle(style);
        net.Pump();
        Assert.Equal(style, a.Lobby!.Style);
        Assert.True(net.Server.StartMatch());
        net.Pump();
        Assert.Equal(style, a.Match!.Map.Style);
        Assert.Equal(BotSkill.Normal, net.Server.Match!.BotSkill);
        var server = net.Server.Match!.Map;
        for (double x = -1200; x <= 1200; x += 300)
            for (double z = -1200; z <= 1200; z += 300)
                Assert.Equal(server.Terrain.HeightAt(x, z), a.Match.Map.Terrain.HeightAt(x, z));
    }

    [Fact]
    public void BadMapStyleIsRejected()
    {
        var bytes = NetCodec.Encode(new LobbyInfo("s", 4, Array.Empty<LobbyPlayer>(), 0));
        bytes[^3] = 9;
        Assert.Throws<InvalidDataException>(() => NetCodec.Decode(bytes));
    }

    [Fact]
    public void LobbyNamesVersionAndStart()
    {
        var net = new Net();
        var host = net.Join(ServerSession.HostPeer, "Vlad");
        var a = net.Join(20, "vlad");
        Assert.Equal(ClientSession.State.Lobby, a.Current);
        Assert.Equal(new[] { "Vlad", "vlad 2" }, a.Lobby!.Players.Select(p => p.Name));
        Assert.True(a.Lobby.Players[0].IsLeader);
        Assert.Equal(1, a.Lobby.You);

        var old = new ClientSession("Old");
        net.Clients[30] = old;
        net.Server.Connect(30);
        old.TakeOutgoing();
        net.Server.Receive(30, new Hello("Old", NetCodec.Protocol - 1));
        net.Pump();
        Assert.Equal(RejectReason.WrongVersion, old.Reason);
        Assert.False(net.Clients.ContainsKey(30));

        a.SetReady(true);
        net.Pump();
        Assert.True(host.Lobby!.Players[1].Ready);
        Assert.True(net.Server.StartMatch());
        net.Pump();
        Assert.Equal(ClientSession.State.Match, host.Current);
        Assert.Equal(0, host.LocalId);
        Assert.Equal(1, a.LocalId);
        Assert.Equal(6, a.Match!.Players.Count);
        Assert.True(a.Match.IsReplica);
        Assert.Equal(net.Server.Match!.Players.Select(p => p.SpotIndex), a.Match.Players.Select(p => p.SpotIndex));

        // Late joiners are turned away while a match runs
        var late = net.Join(40, "Late");
        Assert.Equal(RejectReason.InProgress, late.Reason);
    }

    [Fact]
    public void OnlyTheLeaderStartsAndOnlyWhenOthersAreReady()
    {
        var desert = new SetUpMatch(new MapStyle(Biome.Desert, DayTime.Day), BotSkill.Hard);
        var net = new Net();
        net.Server.Connect(9); // connected first, but has not said hello: does not lead
        var a = net.Join(10, "A");
        var b = net.Join(11, "B");
        Assert.Equal(new[] { true, false }, a.Lobby!.Players.Select(p => p.IsLeader));

        a.Send(new StartRequest());
        net.Pump();
        Assert.Equal(ServerSession.Phase.Lobby, net.Server.Current); // B is not ready
        b.SetReady(true);
        b.Send(new StartRequest());
        b.Send(desert);
        net.Pump();
        Assert.Equal(ServerSession.Phase.Lobby, net.Server.Current); // B does not lead
        Assert.Equal(default, net.Server.Style);
        a.Send(desert);
        a.Send(new StartRequest());
        net.Pump();
        Assert.Equal(ClientSession.State.Match, b.Current);
        Assert.Equal(Biome.Desert, b.Match!.Map.Style.Biome);
    }

    [Fact]
    public void LeadershipPassesOnWhenTheLeaderLeaves()
    {
        var net = new Net();
        net.Join(10, "A");
        var b = net.Join(11, "B");
        net.Leave(10);
        Assert.True(b.Lobby!.Players.Single().IsLeader);
        b.Send(new StartRequest());
        net.Pump();
        Assert.Equal(ClientSession.State.Match, b.Current);
    }

    [Fact]
    public void ExtendedLookRoundTripsAndInvalidProfilesFallBack()
    {
        var look = new PlayerLook(CamoStyle.Night, HatStyle.Headset, KitStyle.Glasses, StoneStyle.Basalt,
            RoofStyle.Copper, TowerStyle.Flat, BannerStyle.Border, CharacterStyle.Scout,
            PackStyle.Radio, ArmourStyle.Rig, WeaveStyle.Digital, TrimStyle.Snow, PatchStyle.Bars,
            HallStyle.Chapel, GateStyle.Parade, LampStyle.Ice, DrapeStyle.Twin,
            DyeStyle.Gold, DyeStyle.Red, CrestStyle.Crown, DyeStyle.Ink, YardStyle.Festival);
        var profile = new SetProfile("A", Team.Blue, look);
        var packet = NetCodec.Encode(profile);
        Assert.Equal(profile, NetCodec.Decode(packet));
        for (int i = 1; i <= PlayerLook.Size; i++)
        {
            var junk = packet.ToArray();
            junk[^i] = 255;
            var result = Assert.IsType<SetProfile>(NetCodec.Decode(junk));
            var expected = look.ToBytes();
            expected[^i] = 0;
            Assert.Equal(expected, result.Look.ToBytes());
        }
        Assert.Throws<InvalidDataException>(() => NetCodec.Decode(packet[..^8]));
        foreach (int length in new[] { 7, 8 })
        {
            Assert.True(PlayerLook.TryRead(look.ToBytes()[..length], out var old));
            Assert.Equal(look.Hat, old.Hat);
            Assert.Equal(length == 7 ? CharacterStyle.Gunner : look.Character, old.Character);
            Assert.Equal(default, old.Crest);
        }
    }

    [Fact]
    public void ARemovedCharacterSavedEarlierBecomesTheGunner()
    {
        var bytes = default(PlayerLook).ToBytes();
        bytes[7] = 4;
        Assert.True(PlayerLook.TryRead(bytes, out var look));
        Assert.Equal(CharacterStyle.Gunner, look.Character);
        bytes[7] = 5;
        Assert.False(PlayerLook.TryRead(bytes, out _));
    }

    [Fact]
    public void ProfileReachesEveryoneAndNamesStayUnique()
    {
        var net = new Net(fillTo: 2);
        var a = net.Join(10, "A");
        var b = net.Join(11, "B");
        var look = new PlayerLook(CamoStyle.Winter, HatStyle.Beanie, KitStyle.Both, StoneStyle.Basalt, RoofStyle.Copper, TowerStyle.Spire, BannerStyle.Cross, CharacterStyle.Medic);
        b.Send(new SetProfile("a", Team.Red, look));
        net.Pump();
        Assert.Equal("a 2", a.Lobby!.Players[1].Name);
        Assert.Equal(1, b.Lobby!.You);
        Assert.Equal((Team.Red, look), (a.Lobby.Players[1].Team, a.Lobby.Players[1].Look));
        net.Server.StartMatch();
        net.Pump();
        Assert.Equal((Team.Red, look), (a.Match!.Player(1).Team, a.Match.Player(1).Look));

        // Coming back keeps the team for the next lobby
        net.Leave(11);
        var back = net.Join(12, "a", b.RejoinKey);
        net.Server.BackToLobby();
        net.Pump();
        Assert.Equal(Team.Red, back.Lobby!.Players[back.Lobby.You].Team);
    }

    [Fact]
    public void AnAccountKeyTakesTheBaseBackFromAnotherComputer()
    {
        var net = new Net();
        net.Join(10, "Host");
        net.Join(11, "Olena", 42);
        net.Join(12, "Copy", 42); // the same account twice: only one seat gets the key
        net.Server.StartMatch();
        net.Pump();
        Assert.Equal(42UL, net.Clients[11].RejoinKey);
        Assert.NotEqual(42UL, net.Clients[12].RejoinKey);
        net.Leave(11);
        var back = net.Join(13, "Olena", 42); // a fresh install knows only the account
        Assert.Equal(1, back.LocalId);
    }

    [Fact]
    public void OneTeamNeedsOpponents()
    {
        LobbyInfo Lobby(int fill, params Team[] teams) =>
            new("s", fill, teams.Select((t, i) => new LobbyPlayer($"P{i}", true, i == 0, t)).ToArray(), 0);
        Assert.Equal(StartProblem.NoOpponents, Lobby(2, Team.Blue, Team.Blue).Problem());
        Assert.Equal(StartProblem.None, Lobby(3, Team.Blue, Team.Blue).Problem());
        Assert.Equal(StartProblem.None, Lobby(2, Team.Blue, Team.Red).Problem());
        Assert.Equal(StartProblem.None, Lobby(2, Team.None, Team.None).Problem());
    }

    [Fact]
    public void BotsEvenOutTheTeams()
    {
        var net = new Net(fillTo: 6);
        foreach (int peer in new[] { 10, 11 }) net.Join(peer, "P" + peer).Send(new SetProfile("P" + peer, Team.Green, default));
        net.Pump();
        net.Server.StartMatch();
        var teams = net.Server.Match!.Players.Select(p => p.Team).ToList();
        Assert.Equal(3, teams.Count(t => t == Team.Green));
        Assert.Equal(3, teams.Count(t => t == Team.Blue));
    }

    /// <summary>A and B are blue, C plays alone; the match is running.</summary>
    private static (Net net, ClientSession a, ClientSession b, ClientSession c) TwoAgainstOne()
    {
        var net = new Net(fillTo: 3);
        var a = net.Join(10, "A");
        var b = net.Join(11, "B");
        var c = net.Join(12, "C");
        a.Send(new SetProfile("A", Team.Blue, default));
        b.Send(new SetProfile("B", Team.Blue, default));
        a.Send(new Say("  hi\n all ", true)); // the lobby has no team chat
        net.Pump();
        net.Server.StartMatch();
        net.Pump();
        return (net, a, b, c);
    }

    [Fact]
    public void TeamChatStaysInTheTeam()
    {
        var (net, a, b, c) = TwoAgainstOne();
        Assert.Equal(new ChatMsg("A", Team.Blue, false, "hi all"), c.Chat.Single());
        a.Send(new Say("secret", true));
        net.Pump();
        Assert.Equal("secret", b.Chat[^1].Text);
        Assert.Single(c.Chat);
        c.Send(new Say("alone", true)); // no team: goes to everyone
        net.Pump();
        Assert.Equal("alone", a.Chat[^1].Text);
    }

    [Fact]
    public void ChatFloodIsCut()
    {
        var net = new Net();
        var a = net.Join(10, "A");
        for (int i = 0; i < 50; i++) a.Send(new Say("spam", false));
        net.Pump();
        Assert.Equal(ServerSession.ChatBurst, a.Chat.Count);
        for (int i = 0; i < 70; i++) net.Tick();
        a.Send(new Say("   ", false));
        a.Send(new Say("again", false));
        net.Pump();
        Assert.Equal("again", a.Chat[^1].Text);
    }

    [Fact]
    public void TeammatesShareRevealedBases()
    {
        var (net, a, b, c) = TwoAgainstOne();
        Assert.True(a.Match!.IsRevealed(0, 1));
        Assert.False(a.Match.IsRevealed(0, 2));
        var m = net.Server.Match!;
        m.SetCoins(1, 5000);
        m.BuyWeapon(1, WeaponId.RocketLauncher); // reaches any base
        for (int i = 0; i < 60 * 600 && !m.IsRevealed(1, 2); i++)
        {
            net.Tick();
            var p = m.Player(1);
            if (!p.CanFire) continue;
            var to = m.SpotOf(m.Player(2)).Position;
            var (az, d) = Ballistics.SolveAim(m.MuzzleOf(p), new Vec2(to.X, to.Z), p.Stats.LaunchSpeed, p.Stats.Range, m.CurrentWind, m.Map.Terrain);
            m.Fire(1, az, d);
        }
        net.Pump();
        Assert.True(a.Match.IsRevealed(0, 2));
        Assert.True(b.Match!.IsRevealed(1, 2));
        Assert.False(c.Match!.IsRevealed(2, 1));
        // Someone who comes back learns what the team knows
        net.Leave(10);
        Assert.True(net.Join(13, "A", a.RejoinKey).Match!.IsRevealed(0, 2));
    }

    [Fact]
    public void ReplicasFollowTheServerWithoutDrift()
    {
        var net = new Net(fillTo: 6);
        var clients = new[] { net.Join(ServerSession.HostPeer, "Host"), net.Join(21, "A"), net.Join(22, "B") };
        net.Server.StartMatch();
        net.Pump();
        var server = net.Server.Match!;
        var rng = new Random(3);
        int shots = 0;

        for (int tick = 1; tick <= 60 * 240 && !server.IsOver; tick++)
        {
            foreach (var c in clients)
            {
                var m = c.Match!;
                var me = m.Player(c.LocalId);
                if (!me.CanFire || rng.NextDouble() > 0.05) continue;
                // Aim at the circle of a random enemy, like a person would
                var enemies = m.Players.Where(p => p.Id != me.Id && p.Alive).ToList();
                var t = enemies[rng.Next(enemies.Count)];
                var from = new Vec2(m.SpotOf(me).Position.X, m.SpotOf(me).Position.Z);
                var to = m.SpotOf(t).CircleCenter;
                double d = (to - from).Length;
                if (d > me.Stats.Range || d < Balance.MinFireDistance) continue;
                if (m.Fire(me.Id, Ballistics.AzimuthTo(from, to), d) == FireResult.Ok) shots++;
                if (me.Coins > 400 && me.Crew == 0) m.BuyCrew(me.Id);
            }
            net.Pump(); // intents arrive before the tick, so its snapshot already includes them
            net.Tick();

            if (tick % ServerSession.SnapshotEvery == 0)
                foreach (var c in clients)
                    for (int i = 0; i < server.Players.Count; i++)
                    {
                        var s = server.Player(i);
                        var r = c.Match!.Player(i);
                        Assert.Equal(s.SpotIndex, r.SpotIndex);
                        Assert.Equal(s.Alive, r.Alive);
                        Assert.Equal(s.Kills, r.Kills);
                        Assert.Equal(s.Deaths, r.Deaths);
                        Assert.Equal(s.Hp, r.Hp, 6);
                        if (i == c.LocalId) Assert.Equal(s.Coins, r.Coins, 6);
                        Assert.Equal(s.Crew, r.Crew);
                    }
        }
        Assert.True(shots > 50, $"only {shots} shots");
        Assert.True(server.Players.Sum(p => p.Deaths) > 0, "nobody died: the test did not exercise destruction");
        // Every client has its side's shells and every falling one, and none the server does not have
        foreach (var c in clients)
        {
            var mine = c.Match!.Shells.Select(s => (s.Shot.ShotId, s.ShellIndex)).ToHashSet();
            Assert.Subset(server.Shells.Select(s => (s.Shot.ShotId, s.ShellIndex)).ToHashSet(), mine);
            foreach (var s in server.Shells)
                if (server.AreAllies(s.Shot.ShooterId, c.LocalId) || s.Sim.Velocity.Y <= 0 && s.FlightTime - s.Sim.Time > 0.5)
                    Assert.Contains((s.Shot.ShotId, s.ShellIndex), mine);
        }
    }

    [Fact]
    public void ClientsCannotWorkOutWhereAnUnrevealedCastleStands()
    {
        var net = new Net(fillTo: 2);
        net.Join(ServerSession.HostPeer, "Host");
        var other = net.Join(21, "A");
        net.Server.StartMatch();
        net.Pump();
        var server = net.Server.Match!;
        var shooter = server.Player(0);
        var real = server.SpotOf(shooter).Position;
        var middle = server.Map.Spots[shooter.SpotIndex].Position;
        Assert.True(Vec3.HorizontalDistance(real, middle) > 1);
        // The other client knows the circle, not the place in it
        Assert.Equal(middle, other.Match!.SpotOf(other.Match.Player(0)).Position);
        Assert.Equal(server.SpotOf(server.Player(1)).Position, other.Match.SpotOf(other.Match.Player(1)).Position);

        var to = server.Map.Spots[server.Player(1).SpotIndex].CircleCenter;
        double az = Ballistics.AzimuthTo(new Vec2(real.X, real.Z), to), d = Math.Min(shooter.Stats.Range, (to - new Vec2(real.X, real.Z)).Length);
        Assert.Equal(FireResult.Ok, server.Fire(0, az, d));
        var landing = server.Shells.Single().PredictedImpact;
        for (int i = 0; i < 60 * 60 && !net.Log.Any(l => l.M is EventMsg { Event: ShellSighted }); i++) net.Tick();

        var shot = net.Log.Where(l => l.Peer == 21).Select(l => (l.M as EventMsg)?.Event).OfType<ShotFired>().Single();
        Assert.True(shot.Hidden);
        Assert.Equal((0.0, 0UL, default(Vec3)), (shot.Azimuth, shot.Seed, shot.Origin));
        var seen = net.Log.Where(l => l.Peer == 21).Select(l => (l.M as EventMsg)?.Event).OfType<ShellSighted>().Single();
        // Run the fall backwards, as a cheating client would: it leads to the middle of the circle
        var (p, v) = (seen.Position, seen.Velocity);
        for (double t = seen.Time; t > Balance.Dt / 2; t -= Balance.Dt)
        {
            p -= v * Balance.Dt;
            v -= new Vec3(seen.Wind.X, -Balance.Gravity, seen.Wind.Z) * Balance.Dt;
        }
        Assert.True(Vec3.HorizontalDistance(p, middle) < 0.5, $"traced back to {Vec3.HorizontalDistance(p, middle):F1} m from the middle");
        // ...and forwards it falls where the real shell does
        var fall = Assert.Single(other.Match.Shells);
        Assert.True(Vec3.HorizontalDistance(fall.PredictedImpact, landing) < 3, $"{Vec3.HorizontalDistance(fall.PredictedImpact, landing):F1} m off");
    }

    [Fact]
    public void WavesNeedRoomForTheAttackers()
    {
        var people = Enumerable.Range(0, Balance.MaxWaveDefenders + 1)
            .Select(i => new LobbyPlayer($"P{i}", true, i == 0)).ToArray();
        LobbyInfo Lobby(LobbyPlayer[] p) => new("x", 2, p, 0, Mode: GameMode.Waves);
        Assert.Equal(StartProblem.TooManyCastles, Lobby(people).Problem());
        Assert.Equal(StartProblem.None, Lobby(people[..^1]).Problem());
        // The same people fit when one serves in a crew
        people[^1] = people[^1] with { CrewOf = "P0" };
        Assert.Equal(StartProblem.None, Lobby(people).Problem());
    }

    [Fact]
    public void TheServersSecretDecidesSpreadAndPlaces()
    {
        var slots = new[] { new PlayerSlot("A", false), new PlayerSlot("B", false) };
        (ulong, Vec3) Play(ulong secret)
        {
            var m = new MatchState(9, slots, secret: new Rng(secret).NextULong);
            m.Fire(0, 0, 500);
            return (m.Events.OfType<ShotFired>().Single().Seed, m.SpotOf(m.Player(1)).Position);
        }
        Assert.Equal(Play(1), Play(1));
        Assert.NotEqual(Play(1).Item1, Play(2).Item1);
        Assert.NotEqual(Play(1).Item2, Play(2).Item2);
    }

    [Fact]
    public void FogOfWarRevealsOnlyToTheShooter()
    {
        var net = new Net(fillTo: 4);
        net.Join(ServerSession.HostPeer, "Host");
        net.Join(21, "A");
        net.Server.StartMatch();
        net.Pump();
        // Let bots aim for both humans so they hit someone
        net.Server.Match!.SetBot(0, true);
        net.Server.Match.SetBot(1, true);
        for (int i = 0; i < 60 * 300; i++) net.Tick();
        var reveals = net.Log.Where(l => l.M is EventMsg { Event: BaseRevealed }).ToList();
        Assert.NotEmpty(reveals);
        var peerOf = new Dictionary<int, int> { [0] = ServerSession.HostPeer, [1] = 21 };
        foreach (var (peer, m) in reveals)
        {
            var r = (BaseRevealed)((EventMsg)m).Event;
            Assert.Equal(peerOf[r.ObserverId], peer);
        }
    }

    [Fact]
    public void LeaverIsPlayedByABotAndCanComeBack()
    {
        var net = new Net(fillTo: 4);
        net.Join(ServerSession.HostPeer, "Host");
        var andriy = net.Join(21, "host"); // becomes "host 2", but their game still says "host"
        net.Server.StartMatch();
        net.Pump();
        for (int i = 0; i < 600; i++) net.Tick();

        net.Leave(21);
        Assert.True(net.Server.Match!.Player(1).IsBot);
        for (int i = 0; i < 600; i++) net.Tick();
        Assert.True(net.Clients[ServerSession.HostPeer].Match!.Player(1).IsBot);

        Assert.Equal(RejectReason.InProgress, net.Join(22, "host 2").Reason); // the name alone is not enough
        var back = net.Join(23, "host", andriy.RejoinKey);
        Assert.Equal(ClientSession.State.Match, back.Current);
        Assert.Equal(1, back.LocalId);
        Assert.False(net.Server.Match!.Player(1).IsBot);
        Assert.Equal(net.Server.Match.Time, back.Match!.Time, 6);
        for (int i = 0; i < 60; i++) net.Tick();
        Assert.Equal(net.Server.Match.Player(1).Coins, back.Match.Player(1).Coins, 0);
    }

    [Fact]
    public void ComingBackReplacesTheOldConnection()
    {
        var net = new Net(fillTo: 4);
        net.Join(ServerSession.HostPeer, "Host");
        var old = net.Join(21, "A");
        net.Server.StartMatch();
        net.Pump();
        var back = net.Join(22, "A", old.RejoinKey); // the server has not noticed the loss yet
        Assert.Equal(1, back.LocalId);
        Assert.Equal(RejectReason.Kicked, old.Reason);
        net.Server.Disconnect(21); // the old connection times out at last
        Assert.False(net.Server.Match!.Player(1).IsBot);
    }

    [Fact]
    public void MatchWithoutHumansGivesTheServerBack()
    {
        var net = new Net(fillTo: 4);
        var a = net.Join(21, "A");
        net.Server.StartMatch();
        net.Pump();
        net.Leave(21);
        for (int i = 0; i < 60 * (ServerSession.EmptyMatchTimeout - 5); i++) net.Tick();
        Assert.Equal(ClientSession.State.Match, net.Join(22, "A", a.RejoinKey).Current); // back in time
        net.Leave(22);
        for (int i = 0; i < 60 * (ServerSession.EmptyMatchTimeout + 1); i++) net.Tick();
        Assert.Equal(ClientSession.State.Lobby, net.Join(23, "B").Current);
    }

    [Fact]
    public void SilentPeerIsDropped()
    {
        var net = new Net();
        net.Server.Connect(66); // never says hello
        for (int i = 0; i < 60 * (ServerSession.HelloTimeout - 1); i++) net.Server.Tick();
        Assert.Empty(net.Server.TakeKicks());
        for (int i = 0; i < 60 * 2; i++) net.Server.Tick();
        Assert.Equal(new[] { 66 }, net.Server.TakeKicks());
    }

    [Fact]
    public void ClientsDoNotLearnOtherPlayersCoinsAndOrders()
    {
        var net = new Net(fillTo: 2);
        var host = net.Join(ServerSession.HostPeer, "Host");
        var a = net.Join(21, "A");
        net.Server.StartMatch();
        net.Pump();
        net.Server.Match!.SetCoins(1, 1000);
        a.Match!.SetCoins(1, 1000);
        a.Match.BuyWeapon(1, WeaponId.Mortar120);
        a.Match.Fire(1, 1, 600);
        net.Pump();
        for (int i = 0; i < ServerSession.SnapshotEvery; i++) net.Tick();
        Assert.NotNull(a.Match.Player(1).Order);
        Assert.Contains(WeaponId.Mortar82, a.Match.Player(1).OwnedWeapons);
        var seen = host.Match!.Player(1);
        Assert.Null(seen.Order);
        Assert.Equal(0, seen.Coins);
        Assert.Equal(new[] { WeaponId.Mortar120 }, seen.OwnedWeapons);
        Assert.DoesNotContain(net.Log, l => l.Peer == ServerSession.HostPeer && l.M is EventMsg { Event: CoinsChanged { PlayerId: 1 } });
    }

    [Fact]
    public void ReloadDoesNotJumpBackWhileTheShotTravels()
    {
        const int oneWay = 6; // ticks: 200 ms ping
        var server = new ServerSession("lag", 2, () => 4242);
        var c = new ClientSession("A");
        server.Connect(5);
        foreach (var m in c.TakeOutgoing()) server.Receive(5, m);
        server.StartMatch();
        foreach (var (_, m) in server.TakeOutgoing()) c.Receive(m);
        var up = new Queue<(int At, NetMessage M)>();
        var down = new Queue<(int At, NetMessage M)>();
        int accepted = 0, confirmed = 0;
        for (int t = 0; t < 60 * 8; t++) // 3 s reload: shots at about 0, 3 and 6 s
        {
            if (c.Match!.Fire(c.LocalId, 1, 700) == FireResult.Ok) accepted++;
            foreach (var m in c.TakeOutgoing()) up.Enqueue((t + oneWay, m));
            while (up.Count > 0 && up.Peek().At <= t) server.Receive(5, up.Dequeue().M);
            server.Tick();
            foreach (var (_, m) in server.TakeOutgoing()) down.Enqueue((t + oneWay, m));
            while (down.Count > 0 && down.Peek().At <= t)
            {
                var m = down.Dequeue().M;
                if (m is EventMsg { Event: ShotFired s } && s.ShooterId == c.LocalId) confirmed++;
                c.Receive(m);
            }
            c.Match!.Tick();
        }
        Assert.Equal(3, accepted);
        Assert.Equal(3, confirmed);
    }

    [Fact]
    public void BackToLobbyAfterTheMatch()
    {
        var net = new Net(fillTo: 2);
        var host = net.Join(ServerSession.HostPeer, "Host");
        net.Server.StartMatch();
        net.Pump();
        net.Server.Match!.Advance(Balance.MatchDuration + 1);
        for (int i = 0; i < (int)(ServerSession.LobbyAfterMatch * 60) + 5; i++) net.Tick();
        Assert.Equal(ServerSession.Phase.Lobby, net.Server.Current);
        Assert.Equal(ClientSession.State.Lobby, host.Current);
        Assert.Null(host.Match);
    }

    [Fact]
    public void ReplicaDecidesNothingItself()
    {
        var r = MatchState.Replica(9, new[] { new PlayerSlot("A", false), new PlayerSlot("B", true) });
        r.SetCoins(0, 2000);
        Assert.Equal(ShopResult.Ok, r.BuyCrew(0));
        Assert.Equal(0, r.Player(0).Crew); // waits for the server
        Assert.Equal(FireResult.Ok, r.Fire(0, 1, 600));
        Assert.Empty(r.Shells); // the shell comes with the server's ShotFired
        Assert.Equal(FireResult.Reloading, r.Fire(0, 1, 600));
        Assert.Equal(2, r.TakeOutbox().Count);
        for (int i = 0; i < 60 * 60; i++) r.Tick();
        Assert.True(r.Player(0).Alive); // nobody shoots on a replica, not even bots
        Assert.Empty(r.Events);
    }
}

public class LanDiscoveryTests
{
    [Fact]
    public void AnswerRoundTrip()
    {
        var s = new LanServer("Влад | сервер", 3, 7777, true);
        Assert.Equal(s with { Name = "Влад | сервер" }, LanDiscovery.Parse(LanDiscovery.Answer(s)));
        Assert.True(LanDiscovery.Parse(LanDiscovery.Answer(s with { Locked = true }))!.Locked);
        Assert.True(LanDiscovery.IsProbe(LanDiscovery.Probe()));
        Assert.Null(LanDiscovery.Parse(new byte[] { 1, 2, 3 }));
        Assert.Null(LanDiscovery.Parse(System.Text.Encoding.UTF8.GetBytes("NIGHTART!0|7777|1|0|x")));
    }

    [Theory]
    [InlineData("93.1.2.3", "93.1.2.3", 7777)]
    [InlineData(" 93.1.2.3:7000 ", "93.1.2.3", 7000)]
    [InlineData("myhost.net:7001", "myhost.net", 7001)]
    [InlineData("[2a10::1]:20006", "2a10::1", 20006)]
    [InlineData("[2a10::1]", "2a10::1", 7777)]
    [InlineData("2a10::1", "2a10::1", 7777)]
    public void Addresses(string text, string host, int port) => Assert.Equal((host, port), LanDiscovery.ParseAddress(text));

    [Theory]
    [InlineData("")] [InlineData("1.2.3.4:abc")] [InlineData(":7777")] [InlineData("1.2.3.4:70000")]
    public void BadAddresses(string text) => Assert.Null(LanDiscovery.ParseAddress(text));
}

public class DedicatedServerTests
{
    [Fact]
    public void SoloPlayerMatchDoesNotEndEarly()
    {
        var s = new ServerSession("x", 5, () => 123);
        var c = new ClientSession("Olena");
        s.Connect(5);
        foreach (var m in c.TakeOutgoing()) s.Receive(5, m);
        s.Receive(5, new StartRequest());
        Assert.Equal(ServerSession.Phase.Match, s.Current);
        for (int i = 0; i < 60 * 30; i++) s.Tick();
        Assert.False(s.Match!.IsOver, $"over at {s.Match.Time}, winner {s.Match.WinnerId}");
    }
}
