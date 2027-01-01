namespace WoWsShipBuilder.Web.Infrastructure.Metrics;

public class MetricsOptions
{
    public const string SectionName = "Metrics";

    /// <summary>
    /// Gets or sets the local port on which the Prometheus endpoint <c>/metrics</c> answers. The server must also listen on
    /// this port, for example with <c>ASPNETCORE_HTTP_PORTS=8080;9090</c>. If no port is set, the endpoint is disabled.
    /// </summary>
    public int? Port { get; set; }
}
