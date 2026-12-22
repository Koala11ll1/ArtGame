using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Artillery.Core;
using Godot;

namespace NightArtillery.Net;

/// <summary>
/// Transport for <see cref="ServerSession"/> and <see cref="ClientSession"/> over ENet. Lives under the App for the
/// whole run, so a connection survives switching between the lobby and matches.
/// Host: the server runs here and the host's own client talks to it directly (peer 1).
/// Client: messages go to the server as byte arrays through RPCs, sure and fast ones.
/// </summary>
public partial class NetNode : Node
{
    /// <summary>More than there are places: the extra ones are told why they can't come in.</summary>
    public const int MaxConnections = Balance.FightersPerSide * 2 + 6;

    public ServerSession? Server { get; private set; }
    public ClientSession? Client { get; private set; }
    public int Port { get; private set; }
    public bool IsHost => Server != null && !Dedicated;
    public bool Dedicated { get; private set; }
    /// <summary>A lobby for one: nothing listens, nobody can join.</summary>
    public bool Local { get; private set; }
    public bool Active => Server != null || Client != null;
    /// <summary>Shown in the public list. A dedicated server is told its address; a host learns it from the router.</summary>
    public bool Public { get; set; }
    public string? PublicAddress { get; set; }
    private double _announceIn;

    /// <summary>A client lost the server or could not reach it. The text is a localization key.</summary>
    public event Action<string>? Failed;
    /// <summary>UPnP result: (external address or null, done).</summary>
    public PortMapper Upnp { get; } = new();

    private ENetMultiplayerPeer? _peer;
    private LanBeacon? _beacon;
    private bool _connected;
    private const double KickDelay = 6;
    /// <summary>Milliseconds without an answer before a peer is given up.</summary>
    private const int LoadPatience = 15000;
    /// <summary>Peer → seconds until it is cut off.</summary>
    private readonly Dictionary<int, double> _leaving = new();

    public static NetNode Create() => new() { Name = "Net", ProcessMode = ProcessModeEnum.Always };

    /// <summary>Starts a server inside the game; the local player joins it as the host.</summary>
    public Error Host(string playerName, int port, int fillTo)
    {
        Stop();
        var err = Listen(port);
        if (err != Error.Ok) return err;
        Server = new ServerSession(playerName, fillTo, NewSeed);
        Server.Connect(ServerSession.HostPeer);
        Client = new ClientSession(playerName);
        _connected = true;
        StartExtras();
        return Error.Ok;
    }

    /// <summary>The same lobby without a network, to set up a game against bots.</summary>
    public void HostLocal(string playerName)
    {
        Stop();
        Local = true;
        Server = new ServerSession(playerName, Balance.MaxPlayers, NewSeed);
        Server.Connect(ServerSession.HostPeer);
        Client = new ClientSession(playerName);
        _connected = true;
    }

    /// <summary>Headless server: no local player, whoever joins first leads the lobby.</summary>
    public Error RunDedicated(string serverName, int port, int fillTo)
    {
        Stop();
        var err = Listen(port);
        if (err != Error.Ok) return err;
        Dedicated = true;
        Server = new ServerSession(serverName, fillTo, NewSeed);
        StartExtras();
        return Error.Ok;
    }

    public Error Join(string host, int port, string playerName, ulong rejoinKey, string password = "")
    {
        Stop();
        _peer = new ENetMultiplayerPeer();
        var err = _peer.CreateClient(host, port);
        if (err != Error.Ok) { _peer = null; return err; }
        Multiplayer.MultiplayerPeer = _peer;
        Client = new ClientSession(playerName, rejoinKey, password);
        _connected = false;
        return Error.Ok;
    }

    public void Stop()
    {
        _beacon?.QueueFree();
        _beacon = null;
        Upnp.Release();
        if (_peer != null)
        {
            _peer.Close();
            Multiplayer.MultiplayerPeer = new OfflineMultiplayerPeer();
            _peer = null;
        }
        _leaving.Clear();
        Server = null;
        Client = null;
        Public = false;
        PublicAddress = null;
        _announceIn = 0;
        Dedicated = false;
        Local = false;
        _connected = false;
    }

    private Error Listen(int port)
    {
        _peer = new ENetMultiplayerPeer();
        var err = _peer.CreateServer(port, MaxConnections);
        if (err != Error.Ok) { _peer = null; return err; }
        Multiplayer.MultiplayerPeer = _peer;
        Port = port;
        return Error.Ok;
    }

    private void StartExtras()
    {
        _beacon = LanBeacon.Create(this);
        AddChild(_beacon);
        Upnp.Open(Port);
    }

    private static ulong NewSeed() => (ulong)Random.Shared.Next(1, 1_000_000);

    public override void _Ready()
    {
        // Clients don't need to know about each other (no peer list, no addresses)
        if (Multiplayer is SceneMultiplayer sm) sm.ServerRelay = false;
        Multiplayer.PeerConnected += id =>
        {
            GD.Print($"Peer {id} connected");
            KeepFast((int)id);
            // A slow computer stands still while it loads a match: that is no lost connection yet
            _peer?.GetPeer((int)id)?.SetTimeout(32, LoadPatience, 30000);
            if (Server != null) Server.Connect((int)id, _peer?.GetPeer((int)id)?.GetRemoteAddress() ?? "");
        };
        Multiplayer.PeerDisconnected += id =>
        {
            GD.Print($"Peer {id} left");
            _leaving.Remove((int)id);
            Server?.Disconnect((int)id);
        };
        Multiplayer.ConnectedToServer += () => _connected = true;
        Multiplayer.ConnectionFailed += () => Fail("net.failed");
        Multiplayer.ServerDisconnected += () => Fail("net.lost");
    }

    /// <summary>ENet leaves fast messages out by itself when answers come unevenly, to spare the line. The siege's
    /// amount is small and steady, so it need not.</summary>
    private void KeepFast(int id) => _peer?.GetPeer(id)?.ThrottleConfigure(5000, 32, 0);

    private void Fail(string key)
    {
        if (Server != null || Client == null) return;
        // Turned away: the reason is already on its way to the player and says more than "connection lost".
        if (Client.Current == ClientSession.State.Rejected) return;
        Stop();
        Failed?.Invoke(key);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (Server != null && Public && (_announceIn -= delta) <= 0)
        {
            var address = PublicAddress ?? (Upnp.ExternalAddress is { } ip ? $"{ip}:{Port}" : null);
            _announceIn = address == null ? 2 : 30; // the router takes a few seconds to answer
            if (address != null)
                _ = PublicList.Announce(new PublicServer(Server.ServerName, address, Server.HumanCount,
                    Server.Current == ServerSession.Phase.Match, NetCodec.Protocol,
                    Token: System.Environment.GetEnvironmentVariable("NA_OFFICIAL_TOKEN")));
        }
        if (Server != null)
        {
            var phase = Server.Current;
            Server.Tick();
            if (phase != Server.Current)
                GD.Print(Server.Current == ServerSession.Phase.Match
                    ? $"Match started: {string.Join(", ", Server.Siege is { } siege ? siege.Fighters.Where(f => !f.IsBot).Select(f => $"{f.Name} ({f.Side} {f.Group + 1})") : Server.Match!.Players.Select(p => p.Name + (p.IsBot ? " (bot)" : "")))}"
                    : "Back to the lobby");
            foreach (var (peer, m) in Server.TakeOutgoing())
            {
                if (peer == ServerSession.HostPeer) Client?.Receive(m);
                else RpcId(peer, NetCodec.MayGetLost(m) ? MethodName.ToClientFast : MethodName.ToClient, NetCodec.Encode(m));
            }
            // A client loses what came together with the end of the connection, so the reason gets a head start.
            foreach (var k in Server.TakeKicks())
                if (k != ServerSession.HostPeer) _leaving.TryAdd(k, KickDelay);
            foreach (var k in _leaving.Keys.ToList())
            {
                if ((_leaving[k] -= delta) > 0) continue;
                _leaving.Remove(k);
                _peer?.DisconnectPeer(k);
            }
        }
        if (Client != null && _connected)
        {
            foreach (var m in Client.TakeOutgoing())
            {
                if (Server != null) Server.Receive(ServerSession.HostPeer, m);
                else RpcId(1, NetCodec.MayGetLost(m) ? MethodName.ToServerFast : MethodName.ToServer, NetCodec.Encode(m));
            }
        }
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ToServer(byte[] data)
    {
        if (Server == null) return;
        Server.Receive(Multiplayer.GetRemoteSenderId(), data);
    }

    /// <summary>What is no use late (the siege's orders and states, speech) is not sent again when it gets lost.</summary>
    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Unreliable)]
    private void ToServerFast(byte[] data) => ToServer(data);

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Unreliable)]
    private void ToClientFast(byte[] data) => ToClient(data);

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ToClient(byte[] data)
    {
        if (Client == null || Server != null) return;
        try
        {
            Client.Receive(NetCodec.Decode(data));
        }
        catch (InvalidDataException e)
        {
            GD.PushWarning($"Bad message from the server: {e.Message}");
        }
    }

    /// <summary>IPv4 addresses of this computer, for telling friends on the same network (or VPN) where to connect.</summary>
    public static List<string> LocalAddresses()
    {
        var list = new List<string>();
        foreach (var a in IP.GetLocalAddresses())
            if (a.Contains('.') && !a.StartsWith("127.") && !a.StartsWith("169.254.")) list.Add(a);
        return list;
    }

    public override void _ExitTree()
    {
        Stop();
        Upnp.WaitClosed();
    }
}
