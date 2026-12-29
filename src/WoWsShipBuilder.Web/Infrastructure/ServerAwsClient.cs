using System.Collections.Concurrent;
using Microsoft.Extensions.Options;
using WoWsShipBuilder.DataStructures.Versioning;
using WoWsShipBuilder.Infrastructure.ApplicationData;
using WoWsShipBuilder.Infrastructure.GameData;
using WoWsShipBuilder.Infrastructure.HttpClients;
using WoWsShipBuilder.Web.Infrastructure.Data;

namespace WoWsShipBuilder.Web.Infrastructure;

public class ServerAwsClient : IAwsClient
{
    private const int MaxDownloadAttempts = 3;

    private readonly ILogger logger;

    private readonly HttpClient httpClient;

    private readonly CdnOptions options;

    public ServerAwsClient(HttpClient httpClient, IOptions<CdnOptions> options, ILogger<ServerAwsClient> logger)
    {
        this.httpClient = httpClient;
        this.options = options.Value;
        this.logger = logger;
    }

    /// <summary>
    /// Gets the delay before the first retry of a failed download. Later retries wait longer.
    /// </summary>
    public TimeSpan RetryDelay { get; init; } = TimeSpan.FromSeconds(1);

    public async Task<VersionInfo> DownloadVersionInfo(ServerType serverType)
    {
        var url = @$"{this.options.Host}/api/{serverType.StringName()}/VersionInfo.json";
        return await this.httpClient.GetFromJsonAsync<VersionInfo>(url, AppConstants.JsonSerializerOptions) ?? throw new HttpRequestException("Unable to process VersionInfo response from AWS server.");
    }

    public async Task DownloadFiles(ServerType serverType, List<(string, string)> relativeFilePaths, IProgress<int>? downloadProgress = null)
    {
        string baseUrl = @$"{this.options.Host}/api/{serverType.StringName()}/";
        var taskList = new List<Task>();
        int totalFiles = relativeFilePaths.Count;
        var finished = 0;
        var failedFiles = new ConcurrentBag<string>();
        IProgress<int> progress = new Progress<int>(update =>
        {
            finished += update;
            downloadProgress?.Report(finished / totalFiles);
        });

        foreach ((string category, string fileName) in relativeFilePaths)
        {
            Uri uri = string.IsNullOrWhiteSpace(category) ? new(baseUrl + fileName) : new(baseUrl + $"{category}/{fileName}");
            var task = Task.Run(async () =>
            {
                if (!await this.TryDownloadFileAsync(uri, category, fileName))
                {
                    failedFiles.Add(string.IsNullOrWhiteSpace(category) ? fileName : $"{category}/{fileName}");
                }

                progress.Report(1);
            });
            taskList.Add(task);
        }

        await Task.WhenAll(taskList);
        if (!failedFiles.IsEmpty)
        {
            throw new GameDataLoadException($"Unable to download {failedFiles.Count} game data file(s): {string.Join(", ", failedFiles.Order(StringComparer.Ordinal))}");
        }
    }

    public async Task<Dictionary<string, string>> DownloadLocalization(string language, ServerType serverType)
    {
        string baseUrl = @$"{this.options.Host}/api/{serverType.StringName()}/";
        return await this.httpClient.GetFromJsonAsync<Dictionary<string, string>>($"{baseUrl}Localization/{language}.json") ?? throw new InvalidOperationException();
    }

    private async Task<bool> TryDownloadFileAsync(Uri uri, string category, string fileName)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await this.DownloadFileAsync(uri, category, fileName);
                return true;
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
            {
                if (attempt >= MaxDownloadAttempts)
                {
                    this.logger.LogError(e, "Unable to download {Uri} after {Attempts} attempts", uri, attempt);
                    return false;
                }

                this.logger.LogWarning(e, "Download of {Uri} failed on attempt {Attempt}, retrying", uri, attempt);
                await Task.Delay(this.RetryDelay * attempt);
            }
        }
    }

    private async Task DownloadFileAsync(Uri uri, string category, string fileName)
    {
        var str = await this.httpClient.GetStringAsync(uri);
        await DataCacheHelper.AddToCache(fileName, category, str);
    }
}
