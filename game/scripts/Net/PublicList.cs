using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using Artillery.Core;
using Godot;

namespace NightArtillery.Net;

/// <summary>Talks to the public server list over HTTP.</summary>
public static class PublicList
{
    private static readonly System.Net.Http.HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10), MaxResponseContentBufferSize = 100_000 };

    /// <summary>A server next to the list (same panel group) reaches it by an inner name.</summary>
    private static string Url => System.Environment.GetEnvironmentVariable("NA_LIST") is { Length: > 0 } url ? url : ServerList.DefaultUrl;

    public static async Task Announce(PublicServer server)
    {
        try
        {
            using var body = new StringContent(ServerList.Write(server), Encoding.UTF8, "application/json");
            (await Http.PostAsync(Url, body)).EnsureSuccessStatusCode();
        }
        catch (Exception e) { GD.PrintErr($"Server list: {e.Message}"); }
    }

    /// <returns>Null when the list cannot be reached.</returns>
    public static async Task<List<PublicServer>?> Fetch()
    {
        try { return ServerList.Read(await Http.GetStringAsync(Url)); }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { return null; }
    }
}
