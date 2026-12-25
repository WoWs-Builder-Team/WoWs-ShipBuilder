using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NUnit.Framework;
using WoWsShipBuilder.Web.Features.Authentication;

namespace WoWsShipBuilder.Web.Test.AuthenticationTests;

/// <summary>
/// Hosts the controller on a local port because the server parameter is only validated by the route constraint.
/// </summary>
[TestFixture]
public class AuthControllerRouteTests
{
    private WebApplication app = default!;

    private HttpClient client = default!;

    [OneTimeSetUp]
    public async Task StartApp()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddHttpClient<AuthenticationService>();
        builder.Services.AddControllers().AddApplicationPart(typeof(AuthController).Assembly);

        this.app = builder.Build();
        this.app.MapControllers();
        await this.app.StartAsync();
        this.client = new(new HttpClientHandler { AllowAutoRedirect = false }) { BaseAddress = new(this.app.Urls.Single()) };
    }

    [OneTimeTearDown]
    public async Task StopApp()
    {
        this.client.Dispose();
        await this.app.DisposeAsync();
    }

    [TestCase("eu")]
    [TestCase("asia")]
    [TestCase("com")]
    public async Task Login_SupportedServer_RedirectsToWargaming(string server)
    {
        using var response = await this.client.GetAsync(new Uri($"/api/auth/login/{server}", UriKind.Relative));

        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        response.Headers.Location!.Host.Should().Be($"api.worldoftanks.{server}");
    }

    [TestCase("eu.example.org")]
    [TestCase("example.org.com")]
    [TestCase("notasiaeither")]
    [TestCase("ru")]
    public async Task Login_UnsupportedServer_ReturnsNotFound(string server)
    {
        using var response = await this.client.GetAsync(new Uri($"/api/auth/login/{server}", UriKind.Relative));

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
