using Artillery.Core;
using Net = NetTests.Net;

/// <summary>What the server does about people who spoil the game: keys, kicks, passwords, idlers and floods.</summary>
public class ServerOrderTests
{
    private static void Wait(Net net, double seconds) { for (int i = 0; i < seconds * 60; i++) net.Tick(); }

    [Fact]
    public void EveryServerGetsItsOwnKey()
    {
        ulong here = RejoinKeys.For(42, "Play.Example.com ", 7777);
        Assert.Equal(here, RejoinKeys.For(42, "play.example.com", 7777));
        Assert.NotEqual(here, RejoinKeys.For(42, "play.example.com", 7778));
        Assert.NotEqual(here, RejoinKeys.For(42, "other.example.com", 7777));
        Assert.NotEqual(here, RejoinKeys.For(43, "play.example.com", 7777));
        Assert.NotEqual(42UL, here);
        Assert.Equal(0UL, RejoinKeys.For(0, "play.example.com", 7777));
        Assert.NotEqual(RejoinKeys.NewSecret(), RejoinKeys.NewSecret());
    }

    [Fact]
    public void OnlyTheLeaderKicksAndTheKickedStayOut()
    {
        var net = new Net();
        var host = net.Join(ServerSession.HostPeer, "Host");
        var a = net.Join(10, "A", 7, address: "93.1.1.1");
        var b = net.Join(11, "B", 8, address: "93.1.1.2");
        a.Send(new KickPlayer("B"));
        b.Send(new KickPlayer("Host"));
        net.Pump();
        Assert.Equal(3, net.Server.HumanCount);

        host.Send(new KickPlayer("Host"));
        host.Send(new KickPlayer("B"));
        net.Pump();
        Assert.Equal(RejectReason.Kicked, b.Reason);
        Assert.Equal(2, host.Lobby!.Players.Length);
        Assert.Equal(RejectReason.Banned, net.Join(12, "B", 99, address: "93.1.1.2").Reason); // another key, same address
        Assert.Equal(RejectReason.Banned, net.Join(13, "C", 8, address: "93.1.1.3").Reason); // another address, same key
        Assert.Equal(ClientSession.State.Lobby, net.Join(14, "D", 9, address: "93.1.1.4").Current);
        Wait(net, ServerSession.KickBan + 1);
        Assert.Equal(ClientSession.State.Lobby, net.Join(15, "B", 8, address: "93.1.1.2").Current);
    }

    [Fact]
    public void KickInAMatchGivesTheCastleToABotForGood()
    {
        var net = new Net(fillTo: 4);
        var host = net.Join(ServerSession.HostPeer, "Host");
        var a = net.Join(10, "A", 7);
        net.Server.StartMatch();
        net.Pump();
        Assert.Equal(new[] { "A" }, host.People);
        Assert.Empty(a.People); // not the leader
        host.Send(new KickPlayer("A"));
        net.Pump();
        Assert.Equal(RejectReason.Kicked, a.Reason);
        Assert.Empty(host.People);
        Assert.True(net.Server.Match!.Player(1).IsBot);
        Assert.Equal(RejectReason.Banned, net.Join(11, "A", 7).Reason);
        Assert.True(net.Server.Match.Player(1).IsBot);
    }

    [Fact]
    public void KickingOnePersonDoesNotShutOutTheirNeighbours()
    {
        var net = new Net();
        var host = net.Join(ServerSession.HostPeer, "Host");
        net.Join(10, "A", 7, address: "93.1.1.1");
        net.Join(11, "Sister", 8, address: "93.1.1.1");
        host.Send(new KickPlayer("A"));
        net.Pump();
        net.Leave(11);
        Assert.Equal(ClientSession.State.Lobby, net.Join(12, "Sister", 8, address: "93.1.1.1").Current);
        Assert.Equal(RejectReason.Banned, net.Join(13, "A", 7, address: "93.1.1.1").Reason);
    }

    [Fact]
    public void ALeaderWhoLeavesADedicatedServerTakesTheirBansAlong()
    {
        var net = new Net();
        var first = net.Join(10, "First", 1);
        net.Join(11, "A", 7, address: "93.1.1.1");
        first.Send(new KickPlayer("A"));
        net.Pump();
        Assert.Equal(RejectReason.Banned, net.Join(12, "A", 7, address: "93.1.1.1").Reason);
        net.Leave(10);
        Assert.Equal(ClientSession.State.Lobby, net.Join(13, "A", 7, address: "93.1.1.1").Current);
    }

    [Fact]
    public void PasswordKeepsStrangersOutButNotAReturningPlayer()
    {
        var net = new Net(fillTo: 4);
        net.Server.Password = "замок";
        Assert.Equal(ClientSession.State.Lobby, net.Join(ServerSession.HostPeer, "Host").Current);
        Assert.Equal(RejectReason.NeedPassword, net.Join(10, "A").Reason);
        Assert.Equal(RejectReason.WrongPassword, net.Join(11, "A", password: "палац").Reason);
        Assert.Equal(ClientSession.State.Lobby, net.Join(12, "A", 7, "замок").Current);
        net.Server.StartMatch();
        net.Pump();
        net.Leave(12);
        Assert.Equal(ClientSession.State.Match, net.Join(13, "A", 7).Current);
    }

    [Fact]
    public void GuessingThePasswordShutsTheAddressOut()
    {
        var net = new Net();
        net.Server.Password = "замок";
        net.Join(ServerSession.HostPeer, "Host");
        for (int i = 0; i < ServerSession.StrikesToShut; i++)
        {
            // One guess per connection, however many are sent
            var c = net.Join(10 + i, "A", password: "x" + i, address: "93.1.1.1");
            net.Server.Receive(10 + i, new Hello("A", NetCodec.Protocol, 0, "замок"));
            Assert.Equal(RejectReason.WrongPassword, c.Reason);
            Assert.Equal(1, net.Server.HumanCount);
            net.Server.Disconnect(10 + i);
        }
        Assert.Equal(RejectReason.Banned, net.Join(50, "A", password: "замок", address: "::ffff:93.1.1.1").Reason);
        Wait(net, ServerSession.StrikeBan + 1);
        Assert.Equal(ClientSession.State.Lobby, net.Join(51, "A", password: "замок", address: "93.1.1.1").Current);
    }

    [Fact]
    public void OneInternetAddressCannotTakeEveryPlace()
    {
        var net = new Net();
        for (int i = 0; i < ServerSession.PeersPerAddress; i++)
            Assert.Equal(ClientSession.State.Lobby, net.Join(10 + i, "A", address: "2a10:1:2:3::" + (i + 1)).Current); // one home, many IPv6 addresses
        Assert.Equal(RejectReason.Full, net.Join(30, "A", address: "2a10:1:2:3::99").Reason);
        Assert.Equal(ClientSession.State.Lobby, net.Join(31, "B", address: "2a10:1:2:4::1").Current);

        // A home network or a container's gateway may stand for everybody
        net = new Net();
        for (int i = 0; i < Balance.MaxPlayers; i++) Assert.Equal(ClientSession.State.Lobby, net.Join(10 + i, "A", address: "172.17.0.1").Current);
    }

    [Fact]
    public void IdlersGiveTheirPlaceToANewcomer()
    {
        var net = new Net();
        var all = Enumerable.Range(10, Balance.MaxPlayers).Select(i => net.Join(i, "P" + i)).ToList();
        Assert.Equal(RejectReason.Full, net.Join(40, "New").Reason);
        Wait(net, ServerSession.IdlePlace / 2);
        foreach (var c in all.Where((_, i) => i != 3)) c.Send(new Say("here", false));
        Wait(net, ServerSession.IdlePlace / 2 + 1);
        Assert.Equal(Balance.MaxPlayers, net.Server.HumanCount); // waiting for friends is fine while there is room
        Assert.Equal(ClientSession.State.Lobby, net.Join(41, "New").Current);
        Assert.Equal(RejectReason.Idle, all[3].Reason);
        Assert.Equal(Balance.MaxPlayers, net.Server.HumanCount);
    }

    [Fact]
    public void AnIdleLeaderPassesADedicatedLobbyOn()
    {
        var net = new Net();
        var sleepy = net.Join(10, "Sleepy");
        var a = net.Join(11, "A");
        Wait(net, ServerSession.IdleLeader - 1);
        Assert.True(sleepy.Lobby!.Players[sleepy.Lobby.You].IsLeader);
        a.SetReady(true);
        Wait(net, 2);
        Assert.True(a.Lobby!.Players[a.Lobby.You].IsLeader);
        // The one who hosts the game at home always leads
        net = new Net();
        var host = net.Join(ServerSession.HostPeer, "Host");
        Wait(net, ServerSession.IdleLeader);
        net.Join(11, "A");
        Wait(net, 2);
        Assert.True(host.Lobby!.Players[host.Lobby.You].IsLeader);
    }

    [Fact]
    public void HugeAndBrokenMessagesEndTheConnection()
    {
        foreach (var bad in new[] { new byte[NetCodec.MaxClientMessage + 1], new byte[] { 99, 1, 2 } })
        {
            var net = new Net();
            net.Join(ServerSession.HostPeer, "Host");
            var a = net.Join(10, "A");
            net.Server.Receive(10, bad);
            net.Pump();
            Assert.Equal(RejectReason.Kicked, a.Reason);
            Assert.Equal(1, net.Server.HumanCount);
        }
        // The longest thing a player can honestly say fits
        Assert.True(NetCodec.Encode(new Say(new string('Щ', NetCodec.MaxChatLength), true)).Length < NetCodec.MaxClientMessage);
    }

    [Fact]
    public void FloodIsCutAndTheFlooderGoes()
    {
        var net = new Net();
        net.Join(ServerSession.HostPeer, "Host");
        var a = net.Join(10, "A");
        // Ten times what the game itself sends in a second does no harm
        for (int s = 0; s < 5; s++)
        {
            for (int i = 0; i < 50; i++) a.Send(new AimMsg(1, i));
            Wait(net, 1);
        }
        Assert.Equal(ClientSession.State.Lobby, a.Current);
        for (int i = 0; i < ServerSession.MessageBurst + ServerSession.FloodLimit + 1; i++) a.Send(new AimMsg(1, i));
        net.Pump();
        Assert.Equal(RejectReason.Kicked, a.Reason);
    }

    [Fact]
    public void ARushInTheLobbyIsSentTogetherAndEndsRight()
    {
        var net = new Net();
        var a = net.Join(10, "A");
        for (int i = 11; i < 19; i++) net.Join(i, "P");
        Wait(net, 5);
        net.Log.Clear();
        for (int i = 0; i < 201; i++) a.SetReady(i % 2 == 0);
        net.Pump();
        Assert.InRange(net.Log.Count, 1, ServerSession.LobbyBurst * 9);
        Wait(net, 1);
        Assert.InRange(net.Log.Count, 1, (ServerSession.LobbyBurst + 2) * 9);
        Assert.All(net.Clients.Values, c => Assert.True(c.Lobby!.Players[0].Ready)); // the last word counts
    }
}
