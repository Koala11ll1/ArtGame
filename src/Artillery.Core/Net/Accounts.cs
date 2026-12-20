using System.Text.Json;

namespace Artillery.Core;

/// <summary>What the account service (tools/registry/accounts.py) answers with.</summary>
public sealed record Friend(long Id, string Nick, string State, bool Online, int Unread, long Seconds);

public sealed record Profile(long Id, string Nick, string Email, string GameKey, long Seconds,
    Dictionary<string, double> Achievements, Friend[] Friends, string? Look = null);

public sealed record ChatLine(bool Mine, string Text, long At);

public sealed record AccountReply(string? Error = null, string? Token = null, Profile? Me = null, ChatLine[]? Messages = null)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <returns>Null for anything that is not an answer of the service (a waking or error page).</returns>
    public static AccountReply? Read(string json)
    {
        try
        {
            var reply = JsonSerializer.Deserialize<AccountReply>(json, Json);
            return reply?.Me is { } me && (me.Nick == null || me.Friends == null || me.Achievements == null) ? null : reply;
        }
        catch (JsonException) { return null; }
    }

    public static string Write(object body) => JsonSerializer.Serialize(body, Json);
}
