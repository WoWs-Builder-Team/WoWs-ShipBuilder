using System;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NUnit.Framework;
using OpenTelemetry.Metrics;
using WoWsShipBuilder.Web.Infrastructure.Metrics;

namespace WoWsShipBuilder.Web.Test.MetricsTests;

/// <summary>
/// Hosts the metrics setup on two local ports, because the endpoint is restricted by the port of the connection.
/// </summary>
[TestFixture]
public class MetricsEndpointTests
{
    [Test]
    public async Task UseShipBuilderMetrics_PortConfigured_OnlyServedOnThatPort()
    {
        int appPort = GetFreePort();
        int metricsPort = GetFreePort();
        await using var app = await StartApp(metricsPort, appPort, metricsPort);
        using var client = new HttpClient();

        using var internalResponse = await client.GetAsync(new Uri($"http://127.0.0.1:{metricsPort}/metrics"));
        using var publicResponse = await client.GetAsync(new Uri($"http://127.0.0.1:{appPort}/metrics"));
        using var spoofedResponse = await SendWithHost(client, $"http://127.0.0.1:{appPort}/metrics", $"127.0.0.1:{metricsPort}");

        internalResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        (await internalResponse.Content.ReadAsStringAsync()).Should().Contain("# TYPE target_info gauge");
        publicResponse.StatusCode.Should().Be(HttpStatusCode.NotFound);
        spoofedResponse.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Test]
    public async Task UseShipBuilderMetrics_NoPortConfigured_NotServed()
    {
        int appPort = GetFreePort();
        await using var app = await StartApp(null, appPort);
        using var client = new HttpClient();

        using var response = await client.GetAsync(new Uri($"http://127.0.0.1:{appPort}/metrics"));

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Test]
    public async Task UseShipBuilderMetrics_PortConfigured_OtherPathsOnMetricsPortUnaffected()
    {
        int appPort = GetFreePort();
        int metricsPort = GetFreePort();
        await using var app = await StartApp(metricsPort, appPort, metricsPort);
        using var client = new HttpClient();

        string response = await client.GetStringAsync(new Uri($"http://127.0.0.1:{metricsPort}/hello"));

        response.Should().Be("hello");
    }

    private static async Task<WebApplication> StartApp(int? metricsPort, params int[] ports)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls(Array.ConvertAll(ports, port => $"http://127.0.0.1:{port}"));
        builder.Services.Configure<MetricsOptions>(options => options.Port = metricsPort);
        builder.Services.AddOpenTelemetry().WithMetrics(metrics => metrics.AddPrometheusExporter());

        var app = builder.Build();
        app.UseShipBuilderMetrics();
        app.MapGet("/hello", () => "hello");
        await app.StartAsync();
        return app;
    }

    private static async Task<HttpResponseMessage> SendWithHost(HttpClient client, string url, string host)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Host = host;
        return await client.SendAsync(request);
    }

    private static int GetFreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
