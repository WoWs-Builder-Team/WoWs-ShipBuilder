using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using FluentAssertions;
using NUnit.Framework;
using WoWsShipBuilder.DataStructures;
using WoWsShipBuilder.DataStructures.Projectile;
using WoWsShipBuilder.DataStructures.Ship;
using WoWsShipBuilder.DataStructures.Versioning;
using WoWsShipBuilder.Infrastructure.ApplicationData;
using WoWsShipBuilder.Web.Infrastructure.Data;

namespace WoWsShipBuilder.Web.Test.DataLoadingTests;

[TestFixture]
public class GameDataValidatorTests
{
    private const string FirstShip = "PGSC101";

    private const string SecondShip = "PGSC102";

    private const string Shell = "PGPA001";

    [SetUp]
    public void Setup()
    {
        ResetAppData();
        AddShip(FirstShip, null, [SecondShip]);
        AddShip(SecondShip, FirstShip, null);
        AppData.ProjectileCache[Nation.Germany] = new() { { Shell, new ArtilleryShell() } };
    }

    [TearDown]
    public void TearDown() => ResetAppData();

    [Test]
    public void FindMissingData_CompleteData_NoProblems()
    {
        var problems = GameDataValidator.FindMissingData(CreateVersionInfo(("Ship", "Germany.json"), ("Projectile", "Germany.json"), ("Summary", "Common.json")));

        problems.Should().BeEmpty();
    }

    [Test]
    public void FindMissingData_ListedFileNotLoaded_FileReported()
    {
        var problems = GameDataValidator.FindMissingData(CreateVersionInfo(("Projectile", "Germany.json"), ("Projectile", "Japan.json")));

        problems.Should().ContainSingle().Which.Should().Contain("Projectile/Japan.json");
    }

    [Test]
    public void FindMissingData_SummaryWithoutShip_ShipReported()
    {
        AppData.ShipDictionary.Remove(SecondShip);

        var problems = GameDataValidator.FindMissingData(CreateVersionInfo());

        problems.Should().ContainSingle().Which.Should().Contain(SecondShip).And.Contain("no ship data");
    }

    [Test]
    public void FindMissingData_ShipWithoutSummary_ShipReported()
    {
        AppData.ShipDictionary.Add("PGSC103", new() { Index = "PGSC103" });

        var problems = GameDataValidator.FindMissingData(CreateVersionInfo());

        problems.Should().ContainSingle().Which.Should().Contain("PGSC103").And.Contain("no summary");
    }

    [Test]
    public void FindMissingData_LinkToUnknownShip_LinkReported()
    {
        AppData.ShipSummaryMapper = AppData.ShipSummaryMapper.SetItem(SecondShip, CreateSummary(SecondShip, FirstShip, ["PGSC103"]));

        var problems = GameDataValidator.FindMissingData(CreateVersionInfo());

        problems.Should().ContainSingle().Which.Should().Contain("links to ship PGSC103");
    }

    [Test]
    public void FindMissingData_NoSummaries_Reported()
    {
        AppData.ShipSummaryMapper = ImmutableDictionary<string, ShipSummary>.Empty;
        AppData.ShipDictionary.Clear();

        var problems = GameDataValidator.FindMissingData(CreateVersionInfo(("Summary", "Common.json")));

        problems.Should().HaveCount(2).And.Contain("No ship summaries were loaded");
    }

    [Test]
    public void FindMissingReferences_AllProjectilesLoaded_NoProblems()
    {
        GameDataValidator.FindMissingReferences().Should().BeEmpty();
    }

    [Test]
    public void FindMissingReferences_ShellMissing_ShipAndShellReported()
    {
        AppData.ProjectileCache[Nation.Germany].Remove(Shell);

        var problems = GameDataValidator.FindMissingReferences();

        problems.Should().HaveCount(2).And.OnlyContain(problem => problem.Contains(Shell));
    }

    private static void AddShip(string index, string? previous, string[]? next)
    {
        var turret = new TurretModule { Guns = [new Gun { AmmoList = [Shell] }] };
        AppData.ShipDictionary.Add(index, new() { Index = index, ShipNation = Nation.Germany, MainBatteryModuleList = ImmutableDictionary<string, TurretModule>.Empty.Add("A_Artillery", turret) });
        AppData.ShipSummaryMapper = AppData.ShipSummaryMapper.Add(index, CreateSummary(index, previous, next));
    }

    private static ShipSummary CreateSummary(string index, string? previous, string[]? next)
    {
        return new(index, Nation.Germany, 1, ShipClass.Cruiser, ShipCategory.TechTree, previous, next?.ToImmutableArray());
    }

    private static VersionInfo CreateVersionInfo(params (string Category, string FileName)[] files)
    {
        var categories = files
            .GroupBy(file => file.Category)
            .ToImmutableDictionary(group => group.Key, group => group.Select(file => new FileVersion(file.FileName, 1)).ToImmutableList());
        return new(categories, 1, GameVersion.Default);
    }

    private static void ResetAppData()
    {
        AppData.ResetCaches();
        AppData.CaptainCache.Clear();
        AppData.ExteriorCache.Clear();
    }
}
