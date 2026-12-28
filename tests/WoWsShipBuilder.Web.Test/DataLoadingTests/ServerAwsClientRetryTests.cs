using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NUnit.Framework;
using RichardSzalay.MockHttp;
using WoWsShipBuilder.DataStructures.Ship;
using WoWsShipBuilder.Infrastructure.ApplicationData;
using WoWsShipBuilder.Infrastructure.GameData;
using WoWsShipBuilder.Web.Infrastructure;
using WoWsShipBuilder.Web.Infrastructure.Data;

namespace WoWsShipBuilder.Web.Test.DataLoadingTests;

[TestFixture]
public class ServerAwsClientRetryTests
{
    private const string ShipUrl = "https://example.com/api/live/Ship/Germany.json";

    private const string ShipIndex = "PGSA001";

    private static readonly List<(string, string)> Files = [("Ship", "Germany.json")];

    private MockHttpMessageHandler messageHandler = default!;

    [SetUp]
    public void Setup()
    {
        this.messageHandler = new();
        AppData.ShipDictionary.Clear();
    }

    [TearDown]
    public void TearDown()
    {
        this.messageHandler.Dispose();
        AppData.ShipDictionary.Clear();
    }

    [Test]
    public async Task DownloadFiles_FirstAttemptFails_FileLoadedOnRetry()
    {
        this.messageHandler.Expect(ShipUrl).Respond(HttpStatusCode.ServiceUnavailable);
        this.messageHandler.Expect(ShipUrl).Respond("application/json", CreateShipFile());

        await this.CreateClient().DownloadFiles(ServerType.Live, Files);

        AppData.ShipDictionary.Should().ContainKey(ShipIndex);
        this.messageHandler.VerifyNoOutstandingExpectation();
    }

    [Test]
    public async Task DownloadFiles_AllAttemptsFail_ThrowsWithFileName()
    {
        var request = this.messageHandler.When(ShipUrl).Respond(HttpStatusCode.NotFound);

        var act = () => this.CreateClient().DownloadFiles(ServerType.Live, Files);

        await act.Should().ThrowAsync<GameDataLoadException>().WithMessage("*Ship/Germany.json*");
        this.messageHandler.GetMatchCount(request).Should().Be(3);
        AppData.ShipDictionary.Should().BeEmpty();
    }

    private static string CreateShipFile()
    {
        var ships = new Dictionary<string, Ship> { { ShipIndex, new() { Index = ShipIndex, Id = 1234 } } };
        return JsonSerializer.Serialize(ships, AppConstants.JsonSerializerOptions);
    }

    private ServerAwsClient CreateClient()
    {
        var options = Options.Create(new CdnOptions { Host = "https://example.com" });
        return new(this.messageHandler.ToHttpClient(), options, NullLogger<ServerAwsClient>.Instance)
        {
            RetryDelay = TimeSpan.Zero,
        };
    }
}
