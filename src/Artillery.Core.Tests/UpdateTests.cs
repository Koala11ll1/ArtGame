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
}
