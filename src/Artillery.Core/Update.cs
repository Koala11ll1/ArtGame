using System.Security.Cryptography;

namespace Artillery.Core;

/// <summary>
/// Is there a newer build? GitHub's "releases/latest" page redirects to ".../releases/tag/v0.3". Unlike its API,
/// the page has no 60-an-hour limit per address, which players behind a shared VPN address use up.
/// </summary>
public static class Update
{
    public const string AssetName = "NightArtillery-windows.zip";

    /// <summary>
    /// Public half of the release signing key (ECDSA P-256, PEM), from tools/release/make_signing_key.sh. While empty,
    /// updates install unsigned as before. Once set, a release must carry AssetName + ".sig" made with the private
    /// half (the RELEASE_SIGNING_KEY secret of the release workflow), or the game keeps the version it has.
    /// </summary>
    public const string PublicKey = "";

    public static bool SigningEnabled => PublicKey.Length > 0;

    /// <summary>Does the signature (DER, as "openssl dgst -sha256 -sign" writes it) match the data and the key?</summary>
    public static bool Verify(Stream data, byte[] signature, string publicKeyPem)
    {
        try
        {
            using var key = ECDsa.Create();
            key.ImportFromPem(publicKeyPem);
            return key.VerifyData(data, signature, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
        }
        catch (Exception e) when (e is CryptographicException or ArgumentException)
        {
            return false; // a broken key or signature is a failed check, never a crash
        }
    }

    /// <summary>Signs as the release workflow does; for tests and tools.</summary>
    public static byte[] Sign(Stream data, string privateKeyPem)
    {
        using var key = ECDsa.Create();
        key.ImportFromPem(privateKeyPem);
        return key.SignData(data, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
    }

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
