using System;
using System.Net.Http;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NUnit.Framework;
using RichardSzalay.MockHttp;
using WoWsShipBuilder.Web.Features.Authentication;
using WoWsShipBuilder.Web.Infrastructure;

namespace WoWsShipBuilder.Web.Test.AuthenticationTests;

[TestFixture]
public class AuthenticationServiceTests
{
    private const string AccountId = "500000001";

    private const string OtherAccountId = "500000002";

    private const string AccountInfoUrl = "https://api.worldofwarships.eu/wows/account/info/";

    [Test]
    public async Task VerifyToken_PrivateDataForRequestedAccount_ReturnsTrue()
    {
        var service = CreateService($$"""{ "status": "ok", "data": { "{{AccountId}}": { "private": { "gold": 1 } } } }""");

        bool result = await service.VerifyToken(AccountId, "token");

        result.Should().BeTrue();
    }

    [Test]
    public async Task VerifyToken_PrivateDataForDifferentAccount_ReturnsFalse()
    {
        var service = CreateService($$"""{ "status": "ok", "data": { "{{OtherAccountId}}": { "private": { "gold": 1 } } } }""");

        bool result = await service.VerifyToken(AccountId, "token");

        result.Should().BeFalse();
    }

    [TestCase("""{ "private": null }""")]
    [TestCase("""{ "private": {} }""")]
    [TestCase("null")]
    public async Task VerifyToken_NoPrivateDataForRequestedAccount_ReturnsFalse(string accountData)
    {
        var service = CreateService($$"""{ "status": "ok", "data": { "{{AccountId}}": {{accountData}} } }""");

        bool result = await service.VerifyToken(AccountId, "token");

        result.Should().BeFalse();
    }

    [Test]
    public async Task VerifyToken_ErrorResponse_ReturnsFalse()
    {
        var service = CreateService("""{ "status": "error", "error": { "message": "INVALID_ACCESS_TOKEN" } }""");

        bool result = await service.VerifyToken(AccountId, "token");

        result.Should().BeFalse();
    }

    [Test]
    public async Task VerifyToken_TokenWithReservedCharacters_IsSentAsSingleParameter()
    {
        const string token = "a&b=c#d";
        Uri? requestUri = null;
        var mockHttp = new MockHttpMessageHandler();
        mockHttp.When(HttpMethod.Get, AccountInfoUrl)
            .With(request =>
            {
                requestUri = request.RequestUri;
                return true;
            })
            .Respond("application/json", """{ "status": "error" }""");

        await CreateService(mockHttp).VerifyToken(AccountId, token);

        requestUri.Should().NotBeNull();
        requestUri!.Query.Should().Be($"?application_id=key&account_id={AccountId}&access_token=a%26b%3Dc%23d&fields=private");
    }

    [Test]
    public async Task VerifyToken_MissingToken_ReturnsFalseWithoutRequest()
    {
        var mockHttp = new MockHttpMessageHandler();
        var request = mockHttp.When(HttpMethod.Get, AccountInfoUrl).Respond("application/json", "{}");

        bool result = await CreateService(mockHttp).VerifyToken(AccountId, string.Empty);

        result.Should().BeFalse();
        mockHttp.GetMatchCount(request).Should().Be(0);
    }

    private static AuthenticationService CreateService(string response)
    {
        var mockHttp = new MockHttpMessageHandler();
        mockHttp.When(HttpMethod.Get, AccountInfoUrl).Respond("application/json", response);
        return CreateService(mockHttp);
    }

    private static AuthenticationService CreateService(MockHttpMessageHandler mockHttp)
    {
        return new(NullLogger<AuthenticationService>.Instance, Options.Create(new AdminOptions { WgApiKey = "key" }), mockHttp.ToHttpClient());
    }
}
