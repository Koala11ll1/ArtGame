using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading.Tasks;
using Artillery.Core;

namespace NightArtillery.Client;

/// <summary>Calls the account service, which is the same function as the public server list.</summary>
public static class AccountService
{
    private static readonly System.Net.Http.HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20), MaxResponseContentBufferSize = 500_000 };

    private static string Base
    {
        get
        {
            var list = System.Environment.GetEnvironmentVariable("NA_LIST") is { Length: > 0 } url ? url : ServerList.DefaultUrl;
            return list[..list.LastIndexOf('/')] + "/api/";
        }
    }

    /// <returns>Never null: trouble is in <see cref="AccountReply.Error"/> ("offline" when the service is unreachable).</returns>
    public static async Task<AccountReply> Call(string action, object body, string token = "")
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, Base + action)
            {
                Content = new StringContent(AccountReply.Write(body), Encoding.UTF8, "application/json"),
            };
            request.Headers.UserAgent.ParseAdd("NightArtillery");
            if (token != "") request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var response = await Http.SendAsync(request);
            var reply = AccountReply.Read(await response.Content.ReadAsStringAsync());
            if (reply == null || (!response.IsSuccessStatusCode && reply.Error == null)) return new AccountReply("offline");
            return reply;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { return new AccountReply("offline"); }
    }
}
