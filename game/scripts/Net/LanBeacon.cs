using System.Collections.Generic;
using Artillery.Core;
using Godot;

namespace NightArtillery.Net;

/// <summary>Server side of LAN discovery: answers broadcast probes with the server's name and player count.</summary>
public partial class LanBeacon : Node
{
    private NetNode _net = null!;
    private PacketPeerUdp? _udp;

    public static LanBeacon Create(NetNode net) => new() { Name = "LanBeacon", _net = net, ProcessMode = ProcessModeEnum.Always };

    public override void _Ready()
    {
        _udp = new PacketPeerUdp();
        // Another server on this computer may already answer; then this one is only reachable by address.
        if (_udp.Bind(LanDiscovery.Port) != Error.Ok) _udp = null;
    }

    public override void _Process(double delta)
    {
        if (_udp == null || _net.Server is not { } server) return;
        while (_udp.GetAvailablePacketCount() > 0)
        {
            var data = _udp.GetPacket();
            if (!LanDiscovery.IsProbe(data)) continue;
            var answer = LanDiscovery.Answer(new LanServer(server.ServerName, server.HumanCount, _net.Port,
                server.Current == ServerSession.Phase.Match, server.Password.Length > 0));
            _udp.SetDestAddress(_udp.GetPacketIP(), _udp.GetPacketPort());
            _udp.PutPacket(answer);
        }
    }

    public override void _ExitTree() => _udp?.Close();
}

/// <summary>Client side of LAN discovery: broadcasts a probe every second and collects answers.</summary>
public partial class LanBrowser : Node
{
    public readonly record struct Found(string Address, LanServer Server, double SeenAt);

    private PacketPeerUdp _udp = null!;
    private double _clock, _nextProbe;
    private readonly Dictionary<string, Found> _found = new();

    public IEnumerable<Found> Servers
    {
        get
        {
            foreach (var f in _found.Values)
                if (_clock - f.SeenAt < 4) yield return f;
        }
    }

    public override void _Ready()
    {
        _udp = new PacketPeerUdp();
        _udp.SetBroadcastEnabled(true);
        _udp.Bind(0);
    }

    public override void _Process(double delta)
    {
        _clock += delta;
        if (_clock >= _nextProbe)
        {
            _nextProbe = _clock + 1;
            _udp.SetDestAddress("255.255.255.255", LanDiscovery.Port);
            _udp.PutPacket(LanDiscovery.Probe());
        }
        while (_udp.GetAvailablePacketCount() > 0)
        {
            var data = _udp.GetPacket();
            string ip = _udp.GetPacketIP();
            if (LanDiscovery.Parse(data) is { } s)
            {
                string address = $"{ip}:{s.Port}";
                _found[address] = new Found(address, s, _clock);
            }
        }
    }

    public override void _ExitTree() => _udp.Close();
}
