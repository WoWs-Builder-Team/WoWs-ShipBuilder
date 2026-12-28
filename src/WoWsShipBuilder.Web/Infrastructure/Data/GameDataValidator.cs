using WoWsShipBuilder.DataStructures;
using WoWsShipBuilder.DataStructures.Versioning;
using WoWsShipBuilder.Infrastructure.ApplicationData;
using WoWsShipBuilder.Infrastructure.GameData;

namespace WoWsShipBuilder.Web.Infrastructure.Data;

/// <summary>
/// Checks the loaded game data in <see cref="AppData"/> for completeness.
/// </summary>
public static class GameDataValidator
{
    /// <summary>
    /// Checks that every file listed in the version info was loaded and that ship summaries and ships match.
    /// </summary>
    /// <param name="versionInfo">The version info the data was loaded from.</param>
    /// <returns>A description of every problem found. Empty if the data is complete.</returns>
    public static List<string> FindMissingData(VersionInfo versionInfo)
    {
        var problems = new List<string>();
        foreach ((string category, var files) in versionInfo.Categories)
        {
            foreach (var file in files)
            {
                if (!IsFileLoaded(category, file.FileName))
                {
                    problems.Add($"File {category}/{file.FileName} was not loaded");
                }
            }
        }

        if (AppData.ShipSummaryMapper.IsEmpty)
        {
            problems.Add("No ship summaries were loaded");
        }

        // Ship pages look up the ship of a summary, the summary of a ship and the summaries of previous and next
        // ships without checking for a missing entry.
        foreach (var summary in AppData.ShipSummaryMapper.Values)
        {
            if (!AppData.ShipDictionary.ContainsKey(summary.Index))
            {
                problems.Add($"Ship {summary.Index} has a summary but no ship data");
            }

            var linkedIndexes = summary.NextShipIndexes ?? [];
            if (summary.PrevShipIndex is not null)
            {
                linkedIndexes = linkedIndexes.Add(summary.PrevShipIndex);
            }

            foreach (string linkedIndex in linkedIndexes.Where(index => !AppData.ShipSummaryMapper.ContainsKey(index)))
            {
                problems.Add($"Ship {summary.Index} links to ship {linkedIndex}, which has no summary");
            }
        }

        foreach (string shipIndex in AppData.ShipDictionary.Keys.Where(index => !AppData.ShipSummaryMapper.ContainsKey(index)))
        {
            problems.Add($"Ship {shipIndex} has ship data but no summary");
        }

        return problems;
    }

    /// <summary>
    /// Finds shells and torpedoes that ships reference but that are missing from the projectile data.
    /// </summary>
    /// <remarks>
    /// A missing projectile only breaks the pages of the ships that use it, so callers report these instead of
    /// refusing to start.
    /// </remarks>
    /// <returns>A description of every missing reference.</returns>
    public static List<string> FindMissingReferences()
    {
        var problems = new List<string>();
        foreach (var ship in AppData.ShipDictionary.Values)
        {
            var shells = ship.MainBatteryModuleList.Values.SelectMany(module => module.Guns).SelectMany(gun => gun.AmmoList);
            var torpedoes = ship.TorpedoModules.Values.SelectMany(module => module.TorpedoLaunchers).SelectMany(launcher => launcher.AmmoList);
            foreach (string projectile in shells.Concat(torpedoes).Distinct(StringComparer.Ordinal).Where(projectile => !IsProjectileLoaded(projectile)))
            {
                problems.Add($"Ship {ship.Index} uses projectile {projectile}, which is missing");
            }
        }

        return problems;
    }

    private static bool IsFileLoaded(string category, string fileName)
    {
        if (!Enum.TryParse(fileName.Replace(".json", string.Empty, StringComparison.OrdinalIgnoreCase).Replace("_", string.Empty, StringComparison.Ordinal), true, out Nation nation))
        {
            return false;
        }

        return category.ToLowerInvariant() switch
        {
            "ability" => AppData.ConsumableList.Count > 0,
            "aircraft" => AppData.AircraftCache.ContainsKey(nation),
            "crew" => AppData.CaptainCache.ContainsKey(nation),
            "exterior" => AppData.ExteriorCache.ContainsKey(nation),
            "modernization" => AppData.ModernizationCache.Count > 0,
            "projectile" => AppData.ProjectileCache.ContainsKey(nation),
            "summary" => !AppData.ShipSummaryMapper.IsEmpty,

            // Ships are checked against the summaries. Units are not used by the app.
            _ => true,
        };
    }

    private static bool IsProjectileLoaded(string projectileIndex)
    {
        var nation = GameDataHelper.GetNationFromIndex(projectileIndex);
        return AppData.ProjectileCache.TryGetValue(nation, out var projectiles) && projectiles.ContainsKey(projectileIndex);
    }
}
