using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace Artillery.Core;

/// <summary>The key that takes a seat back after a lost connection. Each server gets its own, so whoever runs one
/// cannot use what they were given to sit down as the same player on another.</summary>
public static class RejoinKeys
{
    public static ulong NewSecret()
    {
        ulong s;
        do s = BitConverter.ToUInt64(RandomNumberGenerator.GetBytes(8)); while (s == 0);
        return s;
    }

    /// <param name="secret">Never leaves the player's computer (or their account).</param>
    public static ulong For(ulong secret, string host, int port)
    {
        if (secret == 0) return 0;
        string server = $"undershot-rejoin|{host.Trim().ToLowerInvariant()}|{port}";
        ulong key = BitConverter.ToUInt64(HMACSHA256.HashData(BitConverter.GetBytes(secret), Encoding.UTF8.GetBytes(server)));
        return key == 0 ? 1 : key;
    }
}

/// <summary>
/// Who may come in: people kicked out by the leader, addresses that keep breaking the rules, and how many
/// connections one address may hold. Time is the server's own (seconds of ticks).
/// </summary>
internal sealed class Door
{
    /// <param name="By">The leader's peer; 0 = the server itself.</param>
    private sealed record Ban(string Address, ulong Key, double Until, int By);

    private readonly List<Ban> _bans = new();
    private readonly Dictionary<string, (int Count, double Since)> _strikes = new();

    /// <summary>One spelling per address. An IPv6 home gets a whole /64, so that is what counts as one.</summary>
    public static string Normal(string address)
    {
        if (!IPAddress.TryParse(address, out var ip)) return "";
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        if (ip.AddressFamily == AddressFamily.InterNetwork) return ip.ToString();
        return Convert.ToHexString(ip.GetAddressBytes(), 0, 8);
    }

    /// <summary>This computer, a home network, a VPN or a container's gateway: many players may share one of these.</summary>
    public static bool IsLocal(string address)
    {
        if (!IPAddress.TryParse(address, out var ip)) return true;
        if (IPAddress.IsLoopback(ip)) return true;
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        var b = ip.GetAddressBytes();
        if (b.Length == 16) return ip.IsIPv6LinkLocal || (b[0] & 0xFE) == 0xFC;
        return b[0] == 10 || b[0] == 127 || (b[0] == 172 && b[1] is >= 16 and < 32) || (b[0] == 192 && b[1] == 168) || (b[0] == 169 && b[1] == 254);
    }

    /// <param name="address">Normalized; empty = ban only the key (others share the address).</param>
    public void Shut(string address, ulong key, double until, int by)
    {
        if (address.Length > 0 || key != 0) _bans.Add(new Ban(address, key, until, by));
    }

    public bool IsShut(string address, double now) => address.Length > 0 && _bans.Any(b => b.Until > now && b.Address == address);
    public bool IsShut(ulong key, double now) => key != 0 && _bans.Any(b => b.Until > now && b.Key == key);

    /// <summary>A leader who is gone no longer decides who stays out.</summary>
    public void Forgive(int by) => _bans.RemoveAll(b => b.By == by);

    /// <returns>True when this address has had enough chances.</returns>
    public bool Strike(string address, double now)
    {
        if (address.Length == 0) return false;
        var s = _strikes.TryGetValue(address, out var old) && now - old.Since < ServerSession.StrikeMemory ? old : (0, now);
        s.Item1++;
        _strikes[address] = s;
        return s.Item1 >= ServerSession.StrikesToShut;
    }

    public void Forget(double now)
    {
        _bans.RemoveAll(b => b.Until <= now);
        foreach (var a in _strikes.Where(x => now - x.Value.Since >= ServerSession.StrikeMemory).Select(x => x.Key).ToList()) _strikes.Remove(a);
    }
}
