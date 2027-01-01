using Microsoft.Extensions.Options;

namespace WoWsShipBuilder.Web.Infrastructure.Metrics;

public static class MetricsApplicationBuilderExtensions
{
    private const string MetricsPath = "/metrics";

    /// <summary>
    /// Serves the Prometheus endpoint only on the internal port configured in <see cref="MetricsOptions.Port"/>.
    /// </summary>
    /// <remarks>
    /// The check uses the local port of the connection rather than the Host header, which the client controls. Requests for
    /// <c>/metrics</c> on any other port reach the rest of the app like any unknown path.
    /// </remarks>
    public static WebApplication UseShipBuilderMetrics(this WebApplication app)
    {
        int? port = app.Services.GetRequiredService<IOptions<MetricsOptions>>().Value.Port;
        if (port is null)
        {
            app.Logger.LogWarning("The metrics endpoint is disabled. Set {Setting} to serve it on an internal port", $"{MetricsOptions.SectionName}:{nameof(MetricsOptions.Port)}");
            return app;
        }

        app.Logger.LogInformation("Serving the metrics endpoint on port {Port}", port);
        app.UseOpenTelemetryPrometheusScrapingEndpoint(context =>
            context.Connection.LocalPort == port && context.Request.Path.Equals(MetricsPath, StringComparison.OrdinalIgnoreCase));
        return app;
    }
}
