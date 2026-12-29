using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Claims;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NUnit.Framework;
using RichardSzalay.MockHttp;
using WoWsShipBuilder.Web.Features.Authentication;
using WoWsShipBuilder.Web.Infrastructure;

namespace WoWsShipBuilder.Web.Test.AuthenticationTests;

/// <summary>
/// Runs the login with the production cookie setup on a local port, with the Wargaming API mocked.
/// </summary>
[TestFixture]
public class AuthControllerLoginFlowTests
{
    private const string StateCookieName = "wowssb-login-state";

    private const string AccountId = "500000001";

    private const string AccountInfoUrl = "https://api.worldofwarships.eu/wows/account/info/";

    private MockHttpMessageHandler wargaming = default!;

    private MockedRequest accountInfoRequest = default!;

    private WebApplication app = default!;

    private Uri baseAddress = default!;

    [OneTimeSetUp]
    public async Task StartApp()
    {
        this.wargaming = new();
        this.accountInfoRequest = this.wargaming.When(HttpMethod.Get, AccountInfoUrl)
            .Respond("application/json", $$"""{ "status": "ok", "data": { "{{AccountId}}": { "nickname": "Captain", "private": { "gold": 1 } } } }""");

        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.Configure<AdminOptions>(options => options.WgApiKey = "key");
        builder.Services.AddHttpClient<AuthenticationService>().ConfigurePrimaryHttpMessageHandler(() => this.wargaming);
        builder.Services.AddControllers().AddApplicationPart(typeof(AuthController).Assembly);
        builder.Services.AddCookieAuth();

        this.app = builder.Build();
        this.app.UseShipBuilderAuth();
        this.app.MapControllers();
        this.app.MapGet("/whoami", (ClaimsPrincipal user) => user.Identity?.Name ?? "anonymous");
        await this.app.StartAsync();
        this.baseAddress = new(this.app.Urls.Single());
    }

    [OneTimeTearDown]
    public async Task StopApp()
    {
        await this.app.DisposeAsync();
        this.wargaming.Dispose();
    }

    [Test]
    public async Task Login_Started_StateCookieMatchesRedirectUri()
    {
        using var client = this.CreateClient(new());

        using var response = await client.GetAsync(new Uri("/api/auth/login/eu", UriKind.Relative));

        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        string cookie = response.Headers.GetValues("Set-Cookie").Single(header => header.StartsWith(StateCookieName, StringComparison.Ordinal));
        cookie.Should().Contain("samesite=lax").And.Contain("httponly").And.Contain("path=/api/auth/callback");
        string state = cookie.Split(';')[0].Split('=', 2)[1];
        string redirectUri = QueryHelpers.ParseQuery(response.Headers.Location!.Query)["redirect_uri"].ToString();
        redirectUri.Should().Be($"{this.baseAddress.AbsoluteUri.TrimEnd('/')}/api/auth/callback/{state}");
    }

    [Test]
    public async Task Callback_MatchingState_SignedInWithNicknameFromWargaming()
    {
        var cookies = new CookieContainer();
        using var client = this.CreateClient(cookies);
        string callback = await StartLogin(client);

        using var response = await client.GetAsync(new Uri($"{callback}?status=ok&access_token=token&account_id={AccountId}&nickname=SomeoneElse", UriKind.Relative));

        response.Headers.Location!.OriginalString.Should().Be("/");
        (await client.GetStringAsync(new Uri("/whoami", UriKind.Relative))).Should().Be("Captain");
        cookies.GetCookies(this.baseAddress).Select(cookie => cookie.Name).Should().NotContain(StateCookieName);
    }

    [Test]
    public async Task Callback_NoStateCookie_RejectedWithoutTokenCheck()
    {
        var cookies = new CookieContainer();
        using var client = this.CreateClient(cookies);
        string callback = await StartLogin(client);
        cookies.GetCookies(new Uri(this.baseAddress, "/api/auth/callback/")).Single(cookie => cookie.Name == StateCookieName).Expired = true;
        int tokenChecks = this.wargaming.GetMatchCount(this.accountInfoRequest);

        using var response = await client.GetAsync(new Uri($"{callback}?status=ok&access_token=token&account_id={AccountId}", UriKind.Relative));

        response.Headers.Location!.OriginalString.Should().Be("/auth-failed");
        this.wargaming.GetMatchCount(this.accountInfoRequest).Should().Be(tokenChecks);
        (await client.GetStringAsync(new Uri("/whoami", UriKind.Relative))).Should().Be("anonymous");
    }

    [Test]
    public async Task Callback_StateOfAnotherLogin_RejectedWithoutTokenCheck()
    {
        using var victim = this.CreateClient(new());
        using var other = this.CreateClient(new());
        await StartLogin(victim);
        string otherCallback = await StartLogin(other);
        int tokenChecks = this.wargaming.GetMatchCount(this.accountInfoRequest);

        using var response = await victim.GetAsync(new Uri($"{otherCallback}?status=ok&access_token=token&account_id={AccountId}", UriKind.Relative));

        response.Headers.Location!.OriginalString.Should().Be("/auth-failed");
        this.wargaming.GetMatchCount(this.accountInfoRequest).Should().Be(tokenChecks);
        (await victim.GetStringAsync(new Uri("/whoami", UriKind.Relative))).Should().Be("anonymous");
    }

    [Test]
    public async Task Callback_LoginCanceled_RedirectedHomeWithoutSignIn()
    {
        using var client = this.CreateClient(new());
        string callback = await StartLogin(client);

        using var response = await client.GetAsync(new Uri($"{callback}?status=error&message=AUTH_CANCEL&code=401", UriKind.Relative));

        response.Headers.Location!.OriginalString.Should().Be("/");
        (await client.GetStringAsync(new Uri("/whoami", UriKind.Relative))).Should().Be("anonymous");
    }

    [Test]
    public async Task OldCallbackRoute_NotAvailable()
    {
        using var client = this.CreateClient(new());
        int tokenChecks = this.wargaming.GetMatchCount(this.accountInfoRequest);

        using var response = await client.GetAsync(new Uri($"/api/auth?status=ok&access_token=token&account_id={AccountId}", UriKind.Relative));

        response.StatusCode.Should().BeOneOf(HttpStatusCode.NotFound, HttpStatusCode.MethodNotAllowed);
        this.wargaming.GetMatchCount(this.accountInfoRequest).Should().Be(tokenChecks);
    }

    private static async Task<string> StartLogin(HttpClient client)
    {
        using var response = await client.GetAsync(new Uri("/api/auth/login/eu", UriKind.Relative));
        string redirectUri = QueryHelpers.ParseQuery(response.Headers.Location!.Query)["redirect_uri"].ToString();
        return new Uri(redirectUri).AbsolutePath;
    }

    private HttpClient CreateClient(CookieContainer cookies)
    {
        return new(new HttpClientHandler { AllowAutoRedirect = false, CookieContainer = cookies }) { BaseAddress = this.baseAddress };
    }
}
