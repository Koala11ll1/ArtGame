namespace Artillery.Core;

/// <summary>
/// Is there a newer build? GitHub's "releases/latest" page redirects to ".../releases/tag/v0.3". Unlike its API,
/// the page has no 60-an-hour limit per address, which players behind a shared VPN address use up.
/// </summary>
public static class Update
{
    public const string AssetName = "NightArtillery-windows.zip";

    /// <param name="page">Where "releases/latest" ended up.</param>
    /// <returns>The newer release's version and zip address, or null when there is nothing to install.</returns>
    public static (string Version, string Url)? Newer(Uri page, string current)
    {
        const string tags = "/releases/tag/";
        int at = page.AbsolutePath.IndexOf(tags, StringComparison.Ordinal);
        if (page.Scheme != Uri.UriSchemeHttps || page.Host != "github.com" || at < 0) return null;
        string tag = page.AbsolutePath[(at + tags.Length)..];
        if (!TryVersion(tag, out var latest) || !TryVersion(current, out var mine) || latest <= mine) return null;
        string repo = page.AbsolutePath[..at];
        return (latest!.ToString(), $"https://github.com{repo}/releases/download/{tag}/{AssetName}");
    }

    /// <summary>"v0.3" and "0.3" are the same.</summary>
    private static bool TryVersion(string? text, out Version? version) => Version.TryParse(text?.TrimStart('v', 'V'), out version);
}
