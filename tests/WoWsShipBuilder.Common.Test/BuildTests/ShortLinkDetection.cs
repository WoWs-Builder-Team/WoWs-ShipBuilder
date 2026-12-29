using FluentAssertions;
using WoWsShipBuilder.Features.Builds;

namespace WoWsShipBuilder.Test.BuildTests;

[TestFixture]
public class ShortLinkDetection
{
    private const string Domain = "share.wowssb.com";

    [TestCase("https://share.wowssb.com/abc123", "https://share.wowssb.com/abc123")]
    [TestCase("  https://SHARE.wowssb.com/abc123  ", "https://share.wowssb.com/abc123")]
    [TestCase("http://share.wowssb.com/abc123", "https://share.wowssb.com/abc123")]
    [TestCase("share.wowssb.com/abc123", "https://share.wowssb.com/abc123")]
    public void TryGetShortLink_LinkToShortLinkDomain_ReturnsHttpsLink(string input, string expected)
    {
        bool result = BuildValidation.TryGetShortLink(input, Domain, out var shortLink);

        result.Should().BeTrue();
        shortLink!.AbsoluteUri.Should().Be(expected);
    }

    [TestCase("https://example.com/?share.wowssb.com/abc123")]
    [TestCase("https://example.com/share.wowssb.com/abc123")]
    [TestCase("https://share.wowssb.com.example.com/abc123")]
    [TestCase("https://share.wowssb.com@example.com/abc123")]
    [TestCase("https://user@share.wowssb.com/abc123")]
    [TestCase("https://share.wowssb.com:8443/abc123")]
    [TestCase("ftp://share.wowssb.com/abc123")]
    [TestCase("file://share.wowssb.com/abc123")]
    [TestCase("http://127.0.0.1/share.wowssb.com/")]
    [TestCase("PJSD108;;;;;;;4")]
    [TestCase("")]
    public void TryGetShortLink_OtherInput_ReturnsFalse(string input)
    {
        bool result = BuildValidation.TryGetShortLink(input, Domain, out var shortLink);

        result.Should().BeFalse();
        shortLink.Should().BeNull();
    }

    [TestCase("https://share.wowssb.com")]
    [TestCase("https://share.wowssb.com/")]
    [TestCase("share.wowssb.com/")]
    public void TryGetShortLink_DomainConfiguredInOtherFormat_LinkDetected(string configuredDomain)
    {
        bool result = BuildValidation.TryGetShortLink("https://share.wowssb.com/abc123", configuredDomain, out _);

        result.Should().BeTrue();
    }

    [TestCase(null)]
    [TestCase("")]
    public void TryGetShortLink_NoDomainConfigured_ReturnsFalse(string? configuredDomain)
    {
        bool result = BuildValidation.TryGetShortLink("https://share.wowssb.com/abc123", configuredDomain, out _);

        result.Should().BeFalse();
    }
}
