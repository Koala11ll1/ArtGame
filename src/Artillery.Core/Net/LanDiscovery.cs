using System.Text;

namespace Artillery.Core;

/// <summary>A server found on the local network (or a VPN like Radmin/ZeroTier that passes broadcasts).</summary>
public sealed record LanServer(string Name, int Players, int Port, bool InMatch, bool Locked = false);

/// <summary>
/// UDP broadcast discovery on <see cref="Port"/>: clients broadcast <see cref="Probe"/>, servers answer with
/// <see cref="Answer"/>. Only servers of the same protocol answer.
/// </summary>
public static class LanDiscovery
{
    public const int Port = 7778;
    public const int DefaultGamePort = 7777;
    private const string Magic = "NIGHTART";

    public static byte[] Probe() => Encoding.UTF8.GetBytes($"{Magic}?{NetCodec.Protocol}");

    public static bool IsProbe(byte[] data) => Encoding.UTF8.GetString(data) == $"{Magic}?{NetCodec.Protocol}";

    public static byte[] Answer(LanServer s) =>
        Encoding.UTF8.GetBytes($"{Magic}!{NetCodec.Protocol}|{s.Port}|{s.Players}|{(s.InMatch ? 1 : 0)}|{(s.Locked ? 1 : 0)}|{NetCodec.Name(s.Name)}");

    public static LanServer? Parse(byte[] data)
    {
        string text;
        try { text = Encoding.UTF8.GetString(data); }
        catch (ArgumentException) { return null; }
        var parts = text.Split('|', 6);
        if (parts.Length != 6 || parts[0] != $"{Magic}!{NetCodec.Protocol}") return null;
        if (!int.TryParse(parts[1], out int port) || port is < 1 or > 65535) return null;
        if (!int.TryParse(parts[2], out int players) || players < 0) return null;
        return new LanServer(NetCodec.Name(parts[5]), players, port, parts[3] == "1", parts[4] == "1");
    }

    /// <summary>"1.2.3.4", "1.2.3.4:7000" or "host.name:7000" → host and port.</summary>
    public static (string Host, int Port)? ParseAddress(string text)
    {
        text = text.Trim();
        if (text.Length == 0) return null;
        int colon = text.LastIndexOf(':');
        // An IPv6 address is full of colons: a port follows it only after [brackets]
        bool bare = colon != text.IndexOf(':') && text[0] != '[';
        if (colon < 0 || bare || text[^1] == ']') return (text.Trim('[', ']'), DefaultGamePort);
        if (!int.TryParse(text[(colon + 1)..], out int port) || port is < 1 or > 65535) return null;
        string host = text[..colon].Trim().Trim('[', ']');
        return host.Length == 0 ? null : (host, port);
    }
}
