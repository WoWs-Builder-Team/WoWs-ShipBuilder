using System.Globalization;
using NLog.Web;
using ReactiveUI.Reactive.Builder;
using WoWsShipBuilder.Infrastructure.ApplicationData;
using WoWsShipBuilder.Infrastructure.Utility;
using WoWsShipBuilder.Web.Features.Authentication;
using WoWsShipBuilder.Web.Features.Host;
using WoWsShipBuilder.Web.Infrastructure;
using WoWsShipBuilder.Web.Infrastructure.Data;
using WoWsShipBuilder.Web.Infrastructure.Metrics;
using _Imports = WoWsShipBuilder._Imports;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddJsonFile("appsettings.local.json", optional: true, reloadOnChange: true);

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

builder.Services.AddControllers();
builder.ConfigureShipBuilderOptions();

builder.Logging.ClearProviders();
builder.Host.UseNLog(new() { RemoveLoggerFactoryFilter = false, ParseMessageTemplates = true });
SetupExtensions.ConfigureNlog(builder.Environment.IsDevelopment());

RxAppBuilder.CreateReactiveUIBuilder()
    .WithBlazor()
    .BuildApp();

builder.Services.UseShipBuilderWeb();
builder.Services.AddCookieAuth();

var app = builder.Build();
Logging.Initialize(app.Services.GetRequiredService<ILoggerFactory>());

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
}

// Before the HTTPS redirection, so that the internal port can be scraped over plain HTTP.
app.UseShipBuilderMetrics();
app.UseHttpsRedirection();

app.UseRouting();
app.UseReferrerTracking();
app.UseShipBuilderAuth();
app.UseAntiforgery();

app.MapControllers();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode()
    .AddAdditionalAssemblies(typeof(_Imports).Assembly);

var culture = AppConstants.DefaultCultureDetails.CultureInfo;
CultureInfo.DefaultThreadCurrentCulture = culture;
CultureInfo.DefaultThreadCurrentUICulture = culture;
Thread.CurrentThread.CurrentCulture = culture;
Thread.CurrentThread.CurrentUICulture = culture;

try
{
    var dataInitializer = app.Services.GetRequiredService<DataInitializer>();
    await dataInitializer.InitializeData();
    await app.RunAsync();
}
catch (GameDataLoadException e)
{
    app.Logger.LogCritical(e, "Refusing to start with incomplete game data");
    throw;
}
finally
{
    NLog.LogManager.Shutdown();
}
