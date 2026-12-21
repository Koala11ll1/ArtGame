namespace Artillery.Core.Tests;

public class UpdateTests
{
    private static Uri Page(string tag) => new($"https://github.com/a/b/releases/tag/{tag}");

    [Fact]
    public void NewerReleaseIsOffered() => Assert.Equal(
        ("0.10", "https://github.com/a/b/releases/download/v0.10/NightArtillery-windows.zip"), Update.Newer(Page("v0.10"), "0.9"));

    [Theory]
    [InlineData("v0.2")] [InlineData("v0.1")] [InlineData("nightly")]
    public void SameOlderOrOddTagIsNot(string tag) => Assert.Null(Update.Newer(Page(tag), "0.2"));

    [Theory]
    [InlineData("https://github.com/a/b/releases")] [InlineData("https://evil.com/a/b/releases/tag/v9.0")]
    [InlineData("http://github.com/a/b/releases/tag/v9.0")]
    public void NoReleaseOrWrongSiteIsNot(string page) => Assert.Null(Update.Newer(new Uri(page), "0.2"));

    // A throwaway key made with openssl for this test; its private half was never kept.
    private const string OpensslPublicKey = """
        -----BEGIN PUBLIC KEY-----
        MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEL2O7AiA9cZ1X6/su7xn350eNgcEQ
        Su2hOOstPuQsPK9DZoqMZHssA9lDm3EBUDGgJCC0dctTgo0tOH+DOar7CQ==
        -----END PUBLIC KEY-----
        """;
    private static readonly byte[] OpensslData = System.Text.Encoding.ASCII.GetBytes("Night Artillery test zip");
    // openssl dgst -sha256 -sign test.key -out data.sig data.bin
    private static readonly byte[] OpensslSignature = Convert.FromBase64String(
        "MEUCIA6+BY04zE+Ck6wmVG0aomhFnRP8EKxncVMsAQfN9mOtAiEAxfyVK2mYImUKzS2icEClPLM0ubf1I2L2lA0I/DmI7ho=");

    [Fact]
    public void OpensslSignatureVerifies() =>
        Assert.True(Update.Verify(new MemoryStream(OpensslData), OpensslSignature, OpensslPublicKey));

    [Fact]
    public void ChangedZipFails()
    {
        var changed = (byte[])OpensslData.Clone();
        changed[0] ^= 1;
        Assert.False(Update.Verify(new MemoryStream(changed), OpensslSignature, OpensslPublicKey));
    }

    [Fact]
    public void OtherKeyFails()
    {
        using var other = System.Security.Cryptography.ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP256);
        Assert.False(Update.Verify(new MemoryStream(OpensslData), OpensslSignature, other.ExportSubjectPublicKeyInfoPem()));
    }

    [Fact]
    public void SignThenVerifyRoundTrips()
    {
        using var key = System.Security.Cryptography.ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP256);
        var data = new byte[100_000];
        new Random(7).NextBytes(data);
        var sig = Update.Sign(new MemoryStream(data), key.ExportPkcs8PrivateKeyPem());
        Assert.True(Update.Verify(new MemoryStream(data), sig, key.ExportSubjectPublicKeyInfoPem()));
    }

    [Theory]
    [InlineData("")] [InlineData("not a key")]
    public void BrokenKeyOrSignatureIsAFailNotACrash(string key)
    {
        Assert.False(Update.Verify(new MemoryStream(OpensslData), OpensslSignature, key));
        Assert.False(Update.Verify(new MemoryStream(OpensslData), new byte[] { 1, 2, 3 }, OpensslPublicKey));
    }
}
