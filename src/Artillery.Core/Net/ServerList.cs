using System.Text.Json;
using System.Text.Json.Serialization;

namespace Artillery.Core;

/// <param name="Official">Set by the list itself, for a server that sent the right <paramref name="Token"/>.</param>
public sealed record PublicServer(string Name, string Address, int Players, bool InMatch, int Protocol,
    bool Official = false, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Token = null);

/// <summary>The public server list (supabase/functions/na): what a server sends there and what games read back.</summary>
public static class ServerList
{
    public const string DefaultUrl = "https://fqvlnlgpoysgxmljdiqt.supabase.co/functions/v1/na/servers";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static string Write(PublicServer server) => JsonSerializer.Serialize(server, Json);

    /// <summary>Strangers write this list: entries that cannot be shown or joined are dropped.</summary>
    public static List<PublicServer> Read(string json)
    {
        try
        {
            return (JsonSerializer.Deserialize<List<PublicServer?>>(json, Json) ?? [])
                .OfType<PublicServer>()
                .Where(s => s.Name != null && s.Address != null && LanDiscovery.ParseAddress(s.Address) != null)
                .Select(s => s with { Name = NetCodec.Name(s.Name), Players = Math.Clamp(s.Players, 0, Balance.MaxPlayers) })
                .OrderByDescending(s => s.Official) // stable: the list's own order within each group
                .Take(50).ToList();
        }
        catch (JsonException) { return []; }
    }
}
