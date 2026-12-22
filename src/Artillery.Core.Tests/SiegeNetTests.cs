using Artillery.Core;
using Xunit.Abstractions;
using Net = NetTests.Net;

public class SiegeNetTests(ITestOutputHelper log)
{
    private const int Host = ServerSession.HostPeer;

    private static (Net Net, List<ClientSession> People) Lobby(int people)
    {
        var net = new Net();
        var all = new List<ClientSession> { net.Join(Host, "P0") };
        all[0].Send(new SetUpMatch(default, BotSkill.Normal, GameMode.Siege));
        net.Pump();
        for (int i = 1; i < people; i++) all.Add(net.Join(20 + i, $"P{i}"));
        foreach (var c in all) c.SetReady(true);
        net.Pump();
        for (int i = 0; i < 60; i++) net.Tick(); // changes in a rush go out together
        return (net, all);
    }

    private static void Start(Net net, ClientSession leader)
    {
        leader.Send(new StartRequest());
        net.Pump();
        Assert.NotNull(net.Server.Siege);
        net.Tick();
    }

    private static VoiceMsg Word(int from = 7)
    {
        int index = 0;
        return new VoiceMsg(from, 1, Voice.Encode(new float[Voice.FrameSamples], ref index));
    }

    [Fact]
    public void ASideIsFourGroupsOfFive()
    {
        foreach (var m in new[] { SiegeMatch.WithBots(1, "Я", SiegeSide.Attack), SiegeMatch.WithBots(1, new[] { new SiegeSeat("А", SiegeSide.Defence, 3, false), new SiegeSeat("Б", SiegeSide.Attack, 2, false) }) })
        {
            Assert.Equal(40, m.Fighters.Count);
            foreach (var side in Enum.GetValues<SiegeSide>())
                for (int g = 0; g < 4; g++) Assert.Equal(5, m.Fighters.Count(f => f.Side == side && f.Group == g));
            Assert.Equal(40, m.Fighters.Select(f => f.Name).Distinct().Count());
        }
    }

    [Fact]
    public void PeoplePickASideAndAGroupInTheLobby()
    {
        var (net, p) = Lobby(12); // more than a castle battle has room for
        var l = p[0].Lobby!;
        Assert.Equal(12, l.Players.Length);
        Assert.Equal(StartProblem.None, l.Problem());
        // The first five are together
        Assert.All(l.Players.Take(5), x => Assert.Equal((SiegeSide.Defence, 0), (x.Side, x.Group)));
        Assert.Equal((SiegeSide.Attack, 0), (l.Players[5].Side, l.Players[5].Group));
        p[6].Send(new JoinGroup(SiegeSide.Defence, 0)); // full
        p[7].Send(new JoinGroup(SiegeSide.Attack, 3));
        net.Pump();
        for (int i = 0; i < 60; i++) net.Tick();
        l = p[0].Lobby!;
        Assert.Equal((SiegeSide.Attack, 0), (l.Players[6].Side, l.Players[6].Group));
        Assert.Equal((SiegeSide.Attack, 3), (l.Players[7].Side, l.Players[7].Group));
        p[0].Send(new SetUpMatch(default, BotSkill.Normal, GameMode.Battle));
        net.Pump();
        for (int i = 0; i < 60; i++) net.Tick();
        Assert.Equal(StartProblem.TooManyPeople, p[0].Lobby!.Problem());
        p[0].Send(new SetUpMatch(default, BotSkill.Normal, GameMode.Siege));
        net.Pump();
        Start(net, p[0]);
        var me = p[7].Siege!.Fighters[p[7].LocalId];
        Assert.Equal(("P7", SiegeSide.Attack, 3, false), (me.Name, me.Side, me.Group, me.IsBot));
        Assert.Equal(28, p[7].Siege!.Fighters.Count(f => f.IsBot));
        Assert.Null(p[7].Match);
    }

    [Fact]
    public void EveryoneFightsOnTheMapTheLeaderPicked()
    {
        var (net, p) = Lobby(3);
        p[1].Send(new SetUpMatch(default, BotSkill.Normal, GameMode.Siege, SiegeMapId.Town)); // not the leader
        net.Pump();
        for (int i = 0; i < 60; i++) net.Tick();
        Assert.Equal(SiegeMapId.Palace, p[2].Lobby!.Map);
        p[0].Send(new SetUpMatch(default, BotSkill.Normal, GameMode.Siege, SiegeMapId.Kasbah));
        net.Pump();
        for (int i = 0; i < 60; i++) net.Tick();
        Assert.All(p, c => Assert.Equal(SiegeMapId.Kasbah, c.Lobby!.Map));
        Start(net, p[0]);
        Assert.Equal(SiegeMapId.Kasbah, net.Server.Siege!.World.Id);
        Assert.All(p, c => Assert.Equal(SiegeMapId.Kasbah, c.Siege!.World.Id));
        for (int i = 0; i < 120; i++) net.Tick();
        // Who comes late sees the same place
        Assert.Equal(SiegeMapId.Kasbah, net.Join(50, "Новий").Siege!.World.Id);
    }

    [Fact]
    public void EveryoneSeesTheOutpostTakenAndWhatFellDown()
    {
        var (net, p) = Lobby(3);
        p[2].Send(new JoinGroup(SiegeSide.Attack, 0));
        net.Pump();
        Start(net, p[0]);
        var m = net.Server.Siege!;
        var seen = new List<SiegeSide>();
        p[1].Siege!.OutpostChanged += seen.Add;
        int bell = Enumerable.Range(0, m.World.Blocks.Count).First(i => m.World.Blocks[i].Heavy);
        m.World.Damage(bell, 1000);
        for (int i = 0; i < (Balance.OutpostSeconds + 1) * 60; i++)
        {
            // Only one of them is there, whatever the bots do
            foreach (var f in m.Fighters) if (f.Side == SiegeSide.Defence && m.AtOutpost(f)) f.Body = new ArenaBody(m.World.Defence[0].Feet);
            var a = m.Fighters[p[2].LocalId];
            (a.Health, a.Body) = (Balance.BodyHealth, new ArenaBody(m.World.Outpost.At + new Vec3(1.5, 0, 0)));
            net.Tick();
        }
        Assert.Equal(SiegeSide.Attack, m.OutpostOf);
        Assert.Contains(SiegeSide.Attack, seen);
        Assert.All(p, c => Assert.Equal(m.OutpostOf, c.Siege!.OutpostOf));
        Assert.All(p, c => Assert.Equal(m.OutpostTaken, c.Siege!.OutpostTaken, 1));
        Assert.All(p, c => Assert.False(c.Siege!.World.Stands(bell)));
        // Who comes late sees both
        var late = net.Join(50, "Новий").Siege!;
        for (int i = 0; i < 10; i++) net.Tick();
        Assert.Equal(m.OutpostOf, late.OutpostOf);
        Assert.False(late.World.Stands(bell));
    }

    [Fact]
    public void AMapThatDoesNotExistIsRefused()
    {
        var setUp = new SetUpMatch(default, BotSkill.Normal, GameMode.Siege, SiegeMapId.Town);
        var bytes = NetCodec.Encode(setUp);
        Assert.Equal(setUp, NetCodec.Decode(bytes));
        bytes[^1] = 200;
        Assert.ThrowsAny<Exception>(() => NetCodec.Decode(bytes));
    }

    [Fact]
    public void OnlyTheOwnGroupHearsASpeaker()
    {
        var (net, p) = Lobby(6);
        // 0, 1, 2 in one group; 3 in the next one of the same side; 4 and 5 are enemies, one of them in the group of the same number
        p[3].Send(new JoinGroup(SiegeSide.Defence, 1));
        p[4].Send(new JoinGroup(SiegeSide.Attack, 0));
        p[5].Send(new JoinGroup(SiegeSide.Attack, 1));
        var heard = p.Select(_ => new List<VoiceMsg>()).ToList();
        for (int i = 0; i < p.Count; i++) { int k = i; p[i].Heard += heard[k].Add; }
        p[0].Send(Word());
        net.Pump();
        Assert.All(heard, Assert.Empty); // nobody speaks before the siege
        Start(net, p[0]);
        p[1].Send(Word(from: 5)); // pretends to be someone else
        net.Pump();
        Assert.Equal(new[] { 1, 0, 1, 0, 0, 0 }, heard.Select(h => h.Count));
        Assert.Equal(p[1].LocalId, heard[0][0].From);
        p[5].Send(Word());
        p[3].Send(Word());
        net.Pump();
        Assert.Equal(new[] { 1, 0, 1, 0, 0, 0 }, heard.Select(h => h.Count));
        // No more than a person can say
        for (int i = 0; i < 100; i++) p[0].Send(Word());
        net.Pump();
        Assert.InRange(heard[1].Count, 5, (int)ServerSession.VoiceBurst + 1);
        // The dead are still heard, those who left are not spoken to
        net.Leave(22);
        for (int i = 0; i < 60; i++) net.Tick();
        net.Log.Clear();
        p[0].Send(Word());
        net.Pump();
        Assert.Equal(new[] { 21 }, net.Log.Where(x => x.M is VoiceMsg).Select(x => x.Peer));
    }

    [Fact]
    public void EveryoneSeesACastleLevelledToTheGround()
    {
        var (net, p) = Lobby(2);
        Start(net, p[0]);
        var s = net.Server.Siege!;
        for (int i = 0; i < s.World.Blocks.Count; i++) if (s.World.Blocks[i].Strength > 0 && s.World.Blocks[i].Min.Y < 0.05) s.World.Damage(i, 1e6);
        for (int i = 0; i < 30; i++) net.Tick();
        var late = net.Join(60, "Пізній");
        for (int i = 0; i < 30; i++) net.Tick();
        foreach (var c in p.Append(late))
        {
            var r = c.Siege!;
            Assert.All(Enumerable.Range(0, s.World.Blocks.Count), i => Assert.Equal(s.World.Stands(i), r.World.Stands(i)));
            Assert.Equal(s.World.ThroneNow, r.World.ThroneNow);
            Assert.Equal(s.Cannons.Select(g => g.At.Foot), r.Cannons.Select(g => g.At.Foot));
        }
    }

    [Fact]
    public void WhoLeavesIsReplacedByABotAndCanComeBack()
    {
        var (net, p) = Lobby(3);
        Start(net, p[0]);
        var (id, key) = (p[1].LocalId, p[1].RejoinKey);
        net.Leave(21);
        Assert.True(net.Server.Siege!.Fighters[id].IsBot);
        Assert.True(p[0].Siege!.Fighters[id].IsBot);
        for (int i = 0; i < 120; i++) net.Tick();
        // A newcomer gets another place, next to people
        var late = net.Join(50, "Новий");
        Assert.Equal(ClientSession.State.Match, late.Current);
        Assert.NotEqual(id, late.LocalId);
        Assert.True(net.Server.Siege!.Fighters[late.LocalId].SameGroup(net.Server.Siege.Fighters[0]));
        Assert.Equal("Новий", p[0].Siege!.Fighters[late.LocalId].Name);
        var back = net.Join(51, "Хтось", key);
        Assert.Equal(id, back.LocalId);
        Assert.Equal("P1", back.Siege!.Fighters[id].Name);
        Assert.False(p[0].Siege!.Fighters[id].IsBot);
        // Kicked: the place goes to a bot and is free again
        p[0].Send(new KickPlayer("P1"));
        net.Pump();
        Assert.True(net.Server.Siege!.Fighters[id].IsBot);
    }

    [Fact]
    public void TheEndLeadsBackToTheLobby()
    {
        var (net, p) = Lobby(2);
        Start(net, p[0]);
        for (int i = 0; i < 700 * 60 && net.Server.Siege is { Winner: null }; i++) { net.Server.Tick(); if (i % 60 == 0) net.Server.TakeOutgoing(); }
        net.Tick();
        Assert.NotNull(net.Server.Siege!.Winner);
        for (int i = 0; i < 4; i++) net.Tick();
        Assert.Equal(net.Server.Siege.Winner, p[1].Siege!.Winner);
        for (int i = 0; i < (ServerSession.LobbyAfterMatch + 1) * 60; i++) net.Tick();
        Assert.Equal(ClientSession.State.Lobby, p[1].Current);
        Assert.Null(p[1].Siege);
    }

    /// <summary>A line with a delay each way that loses some of what may get lost.</summary>
    private sealed class Line(Net net, ClientSession far, int peer, int delay, double loss)
    {
        private readonly Queue<(int At, byte[] Data)> _up = new(), _down = new();
        private readonly Rng _rng = new(5);
        private int _now;
        public int StateBytes, NewsBytes, UpBytes;

        public void Tick()
        {
            _now++;
            foreach (var m in far.TakeOutgoing())
                if (!NetCodec.MayGetLost(m) || _rng.NextDouble() >= loss) { var d = NetCodec.Encode(m); UpBytes += d.Length; _up.Enqueue((_now + delay, d)); }
            while (_up.Count > 0 && _up.Peek().At <= _now) net.Server.Receive(peer, _up.Dequeue().Data);
            net.Server.Tick();
            foreach (var (to, m) in net.Server.TakeOutgoing())
            {
                if (to != peer) { net.Clients[to].Receive(m); continue; }
                var d = NetCodec.Encode(m);
                if (m is SiegeState) StateBytes = Math.Max(StateBytes, d.Length); else NewsBytes += d.Length;
                if (!NetCodec.MayGetLost(m) || _rng.NextDouble() >= loss) _down.Enqueue((_now + delay, d));
            }
            while (_down.Count > 0 && _down.Peek().At <= _now) far.Receive(NetCodec.Decode(_down.Dequeue().Data));
        }
    }

    [Fact]
    public void AFarPlayerMovesAtOnceAndEndsWhereTheServerHasThem()
    {
        var (net, p) = Lobby(2);
        p[1].Send(new JoinGroup(SiegeSide.Attack, 0));
        net.Pump();
        Start(net, p[0]);
        var line = new Line(net, p[1], 21, delay: 4, loss: 0.05); // 130 ms there and back
        for (int i = 0; i < 60; i++) { p[1].StepSiege(new Orders(new Steps(0, 0, 0))); line.Tick(); }
        var here = p[1].Siege!.Fighters[p[1].LocalId];
        var there = net.Server.Siege!.Fighters[p[1].LocalId];
        var start = here.Body.Feet;
        p[1].StepSiege(new Orders(new Steps(1, 0, 0)));
        p[1].StepSiege(new Orders(new Steps(1, 0, 0)));
        Assert.True(here.Body.Feet.Z < start.Z); // before the server can have heard of it
        double worst = 0;
        int shots = 0;
        p[1].Siege!.Shot += (who, _, _, _, _) => { if (who == here.Id) shots++; };
        for (int i = 0; i < 60 * 12; i++)
        {
            p[1].StepSiege(new Orders(new Steps(1, Math.Sin(i / 40.0), Math.Sin(i / 90.0) * 0.8, Run: i % 200 < 120, Jump: i % 150 == 0), 0.1, Fire: i % 100 < 30));
            line.Tick();
            worst = Math.Max(worst, p[1].Siege!.TakeSlip().Length);
        }
        for (int i = 0; i < 60; i++) { p[1].StepSiege(new Orders(new Steps(0, 0, 0))); line.Tick(); }
        log.WriteLine($"moved {(here.Body.Feet - start).Length:0.0} m, worst correction {worst:0.00} m, shots {shots}, state {line.StateBytes} B, news {line.NewsBytes / 14.0 / 1000:0.0} KB/s, up {line.UpBytes / 14.0 / 1000:0.0} KB/s");
        Assert.True((here.Body.Feet - there.Body.Feet).Length < 0.02);
        Assert.Equal(there.Alive, here.Alive);
        Assert.InRange(shots, 10, 250);
        Assert.True(worst < 1.5);
        Assert.InRange(line.StateBytes, 500, 1300); // one packet
    }

    [Fact]
    public void EveryoneSeesTheSameCastleAndTheSamePeople()
    {
        var (net, p) = Lobby(2);
        Start(net, p[0]);
        for (int i = 0; i < 60 * 45; i++) { foreach (var c in p) c.StepSiege(default); net.Tick(); }
        // Someone who comes in now sees the holes too
        var late = net.Join(60, "Пізній");
        for (int i = 0; i < 60; i++) { foreach (var c in p.Append(late)) c.StepSiege(default); net.Tick(); }
        var s = net.Server.Siege!;
        Assert.NotEmpty(s.ChangedWalls());
        foreach (var c in new[] { p[1], late })
        {
            var r = c.Siege!;
            Assert.All(Enumerable.Range(0, s.World.Blocks.Count), i => Assert.Equal(s.World.Stands(i), r.World.Stands(i)));
            Assert.Equal(s.Fighters.Sum(f => f.Kills), r.Fighters.Sum(f => f.Kills), 3.0);
            // A moment behind, but no farther than a man runs in it
            Assert.All(s.Fighters.Where(f => f.Alive && r.Fighters[f.Id].Alive), f => Assert.True((f.Body.Feet - r.Fighters[f.Id].Body.Feet).Length < 1.6, $"{f.Name} {f.Body.Feet} {r.Fighters[f.Id].Body.Feet}"));
            Assert.Equal(s.TimeLeft, r.TimeLeft, 0.2);
        }
    }

    [Fact]
    public void AShotHitsWhereTheShooterSawTheEnemy()
    {
        int Hits(double behind)
        {
            var m = new SiegeMatch(1, new[] { ("A", SiegeSide.Defence, false), ("B", SiegeSide.Attack, false) });
            var (a, b) = (m.Fighters[0], m.Fighters[1]);
            a.Body = new ArenaBody(new(0, 0, 90));
            b.Body = new ArenaBody(new(-3, 0, 80));
            int hits = 0;
            m.Hurt += (who, _, _) => hits += who == 1 ? 1 : 0;
            for (int i = 0; i < 40; i++) { b.Orders = new Orders(new Steps(0, 1, 0, Run: true)); m.Tick(); }
            // Aimed at where B was twelve ticks ago
            var then = b.Body.Feet - new Vec3(b.Body.Velocity.X * 12 / 60, 0, 0);
            a.Orders = new Orders(new Steps(0, 0, Math.Atan2(then.X - a.Body.Feet.X, a.Body.Feet.Z - then.Z), Crouch: false), -0.04, Fire: true);
            a.Seen = behind > 0 ? m.Now - behind : -1;
            m.Tick();
            return hits;
        }
        Assert.Equal(1, Hits(12));
        Assert.Equal(0, Hits(0));
        Assert.Equal(0, Hits(double.NaN));
    }

    [Fact]
    public void OrdersFromOutsideMayHoldAnything()
    {
        var (net, p) = Lobby(2);
        Start(net, p[0]);
        var rng = new Random(3);
        var samples = new NetMessage[]
        {
            new OrdersMsg(1, 5, new[] { new Orders(new Steps(1, -1, 2), 0.3, true) }), Word(), new JoinGroup(SiegeSide.Attack, 2),
            net.Server.Siege!.StateFor(1, 0, net.Server.Siege.FighterStates()), new SeatMsg(3, new SiegeSeat("X", SiegeSide.Attack, 1, true)),
            new SiegeNews(new[] { new SiegeShot(1, default, default, -1, true) }, new[] { 2 }, new[] { Vec3.Zero }, new[] { new SiegeHurt(1, 2, 20) }, new[] { new SiegeDeath(1, 2, true) }, new[] { new WallState(3, 5, true) }),
        };
        foreach (var m in samples)
            for (int i = 0; i < 400; i++)
            {
                var d = NetCodec.Encode(m);
                for (int k = 0; k < 3; k++) d[rng.Next(1, d.Length)] = (byte)rng.Next(256);
                if (i % 5 == 0) d = d[..rng.Next(1, d.Length)];
                NetMessage back;
                try { back = NetCodec.Decode(d); }
                catch (InvalidDataException) { continue; }
                net.Server.Receive(21, back);
                p[1].Receive(back);
            }
        p[0].Send(new OrdersMsg(int.MaxValue, double.NaN, new Orders[] { new(new Steps(double.NaN, 9, double.PositiveInfinity), double.NaN) }));
        for (int i = 0; i < 90; i++) { foreach (var c in p) c.StepSiege(new Orders(new Steps(1, 0, i))); net.Tick(); }
        Assert.True(double.IsFinite(net.Server.Siege!.Fighters.Sum(f => f.Body.Feet.X)));
    }

    // ───────────── Sound ─────────────

    private static float[] Tone(double hz, double rate, int n) => Enumerable.Range(0, n).Select(i => (float)(0.5 * Math.Sin(Math.Tau * hz * i / rate))).ToArray();

    [Fact]
    public void SpeechComesOutAsItWentIn()
    {
        foreach (double rate in new[] { 44100.0, 48000, 16000 })
        {
            var sender = new VoiceSender();
            var packets = new List<VoiceMsg>();
            foreach (var bit in Tone(440, rate, (int)rate).Chunk(500)) packets.AddRange(sender.Push(bit, rate));
            Assert.InRange(packets.Count, 16, 17); // a second
            Assert.Equal(0.5, sender.Level, 0.02);
            Assert.All(packets, x => Assert.Equal(Voice.FrameBytes, x.Sound.Length));
            var sound = packets.SelectMany(x => Voice.Decode(x.Sound)!).ToArray();
            // Against the best fitting pure tone
            double s = 0, c = 0, all = 0;
            for (int i = 0; i < sound.Length; i++)
            {
                double a = Math.Tau * 440 * i / Voice.Rate;
                (s, c, all) = (s + sound[i] * Math.Sin(a), c + sound[i] * Math.Cos(a), all + sound[i] * sound[i]);
            }
            double tone = 2 * (s * s + c * c) / sound.Length, noise = all - tone;
            log.WriteLine($"{rate}: {10 * Math.Log10(tone / noise):0} dB, loudness {Math.Sqrt(2 * all / sound.Length):0.00}");
            Assert.True(tone > noise * 300); // 25 dB
            Assert.Equal(0.5, Math.Sqrt(2 * all / sound.Length), 0.02);
        }
        Assert.Null(Voice.Decode(new byte[10]));
    }

    [Fact]
    public void ListeningEvensOutABadLine()
    {
        var q = new VoiceQueue();
        var sound = Tone(300, Voice.Rate, Voice.FrameSamples);
        var into = new float[Voice.FrameSamples / 4];
        Assert.False(q.Read(into));
        q.Put(65534, sound);
        Assert.False(q.Read(into)); // waits for a second one
        q.Put(65535, sound);
        Assert.True(q.Read(into));
        q.Put(1, sound); // 0 got lost, the numbers start anew
        q.Put(0, sound); // too late
        int left = 0;
        while (q.Read(into)) left++;
        Assert.Equal(15, left); // four pieces of 60 ms, one read before
        // A single short word is heard too
        q.Put(2, sound);
        Assert.Contains(true, Enumerable.Range(0, 12).Select(_ => q.Read(into)));
        // Behind by more than a third of a second: catches up
        for (int i = 3; i < 30; i++) q.Put((ushort)i, sound);
        Assert.True(q.Queued <= 6 * Voice.FrameSamples);
    }
}
