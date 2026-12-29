using System.Collections.Immutable;
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using WoWsShipBuilder.DataStructures;
using WoWsShipBuilder.DataStructures.Versioning;
using WoWsShipBuilder.Infrastructure.ApplicationData;
using WoWsShipBuilder.Infrastructure.GameData;
using WoWsShipBuilder.Infrastructure.Utility;

namespace WoWsShipBuilder.Features.Builds;

public class Build
{
    public const string DefaultBuildName = "---";

    internal const int CurrentBuildVersion = 4;

    /// <summary>
    /// The maximum length of a build string and of its decompressed content. Real builds are far below 2,000 characters.
    /// </summary>
    internal const int MaxBuildStringLength = 32 * 1024;

    private const int MaxLoggedBuildStringLength = 500;

    private const char ListSeparator = ',';

#pragma warning disable S107
    [JsonConstructor]
    private Build(
        string buildName,
        string shipIndex,
        Nation nation,
        ImmutableArray<string> modules,
        ImmutableArray<string> upgrades,
        ImmutableArray<string> consumables,
        string captain,
        ImmutableArray<int> skills,
        ImmutableArray<string> signals,
        int buildVersion = CurrentBuildVersion)
    {
        this.BuildName = buildName ?? throw new ArgumentNullException(nameof(buildName));
        this.ShipIndex = shipIndex ?? throw new ArgumentNullException(nameof(shipIndex));
        this.Nation = nation;
        this.Modules = modules;
        this.Upgrades = upgrades;
        this.Captain = captain ?? throw new ArgumentNullException(nameof(captain));
        this.Skills = skills;
        this.Signals = signals;
        this.Consumables = consumables;
        this.BuildVersion = buildVersion;

        this.Hash = CreateHash(this);
    }
#pragma warning restore S107

    public Build(string buildName, string shipIndex, Nation nation, IEnumerable<string> modules, IEnumerable<string> upgrades, IEnumerable<string> consumables, string captain, IEnumerable<int> skills, IEnumerable<string> signals)
        : this(buildName, shipIndex, nation, modules.ToImmutableArray(), upgrades.ToImmutableArray(), consumables.ToImmutableArray(), captain, skills.ToImmutableArray(), signals.ToImmutableArray())
    {
    }

    public string BuildName { get; }

    public string ShipIndex { get; }

    public Nation Nation { get; }

    public ImmutableArray<string> Modules { get; private set; }

    public ImmutableArray<string> Upgrades { get; }

    public string Captain { get; }

    public ImmutableArray<int> Skills { get; private set; }

    public ImmutableArray<string> Consumables { get; }

    public ImmutableArray<string> Signals { get; private set; }

    /// <summary>
    /// Gets a value indicating the version number of a build.
    /// <br/><br/>
    /// <b>Version Changelog:</b>
    /// <para>v1: old build format that stored localized build data.</para>
    /// <para>v2: no longer store localized build data, store ship index directly.</para>
    /// <para>v3: no structural changes, signals are now stored by index instead of full name.</para>
    /// <para>v4: no structural changes, modules are now always stored by index instead of full name.</para>
    /// </summary>
    public int BuildVersion { get; private set; }

    [JsonIgnore]
    public string Hash { get; }

    /// <summary>
    /// Create a new <see cref="Build"/> from a compressed and base64 encoded string.
    /// </summary>
    /// <param name="buildString">The build string.</param>
    /// <param name="logger">An optional logger to use for logging results.</param>
    /// <returns>The <see cref="Build"/> object represented by the string.</returns>
    /// <exception cref="FormatException">If the string is not in the correct format.</exception>
    public static Build CreateBuildFromString(string buildString, ILogger? logger = null)
    {
        var effectiveLogger = logger ?? Logging.Logger;
        if (buildString.Length > MaxBuildStringLength)
        {
            effectiveLogger.LogWarning("Rejected a build string with {Length} characters, the limit is {Limit}", buildString.Length, MaxBuildStringLength);
            throw new FormatException("Invalid build string format");
        }

        try
        {
            Build build;
            var byteOutput = new Span<byte>(new byte[buildString.Length]);
            if (Convert.TryFromBase64String(buildString, byteOutput, out int _))
            {
                byte[] decodedOutput = Convert.FromBase64String(buildString);
                using var inputStream = new MemoryStream(decodedOutput);
                using var gzip = new DeflateStream(inputStream, CompressionMode.Decompress);
                using var reader = new StreamReader(gzip, System.Text.Encoding.UTF8);
                string buildJson = ReadToEndWithLimit(reader, MaxBuildStringLength);
                build = JsonSerializer.Deserialize<Build>(buildJson, AppConstants.JsonSerializerOptions) ?? throw new InvalidOperationException("Failed to deserialize build object from string");
            }
            else if (buildString.StartsWith('{') && buildString.EndsWith('}'))
            {
                build = JsonSerializer.Deserialize<Build>(buildString, AppConstants.JsonSerializerOptions)!;
            }
            else
            {
                build = CreateFromShortString(buildString);
            }

            return UpgradeBuild(build, effectiveLogger);
        }
        catch (Exception e)
        {
            effectiveLogger.LogWarning(e, "The string {BuildString} is not in a valid format for a Build object", buildString.Length > MaxLoggedBuildStringLength ? buildString[..MaxLoggedBuildStringLength] + "..." : buildString);
            throw new FormatException("Invalid build string format", e);
        }
    }

    public static Build UpgradeBuild(Build oldBuild) => UpgradeBuild(oldBuild, Logging.Logger);

    /// <summary>
    /// Reads at most <paramref name="maxLength"/> characters, so that a small compressed string cannot expand into a huge one.
    /// </summary>
    private static string ReadToEndWithLimit(TextReader reader, int maxLength)
    {
        var buffer = new char[maxLength + 1];
        var length = 0;
        int read;
        while (length < buffer.Length && (read = reader.Read(buffer, length, buffer.Length - length)) > 0)
        {
            length += read;
        }

        if (length > maxLength)
        {
            throw new InvalidDataException($"The decompressed build is longer than {maxLength} characters");
        }

        return new(buffer, 0, length);
    }

    internal static Build CreateFromShortString(string shortBuildString)
    {
        string[] parts = shortBuildString.Split(";");
        if (parts.Length < 8)
        {
            throw new InvalidOperationException("Received an invalid short build string");
        }

        string buildName = parts.Length == 9 ? parts[8] : string.Empty;
        string shipIndex = parts[0];
        var nation = GameDataHelper.GetNationFromIndex(shipIndex);
        var modules = parts[1].Split(ListSeparator).Where(x => !string.IsNullOrWhiteSpace(x)).ToImmutableArray();
        var upgrades = parts[2].Split(ListSeparator).Where(x => !string.IsNullOrWhiteSpace(x)).ToImmutableArray();
        string captain = parts[3];
        var skills = parts[4].Split(ListSeparator).Where(x => !string.IsNullOrWhiteSpace(x)).Select(int.Parse).ToImmutableArray();
        var consumables = parts[5].Split(ListSeparator).Where(x => !string.IsNullOrWhiteSpace(x)).ToImmutableArray();
        var signals = parts[6].Split(ListSeparator).Where(x => !string.IsNullOrWhiteSpace(x)).ToImmutableArray();
        int buildVersion = int.Parse(parts[7], CultureInfo.InvariantCulture);
        return new(buildName, shipIndex, nation, modules, upgrades, consumables, captain, skills, signals, buildVersion);
    }

    /// <summary>
    /// Helper method to upgrade a build from an old build format to the current build format.
    /// </summary>
    /// <param name="oldBuild">The old build.</param>
    /// <param name="logger">An optional logger to use for logging results.</param>
    /// <returns>The updated build.</returns>
    private static Build UpgradeBuild(Build oldBuild, ILogger logger)
    {
        if (oldBuild.BuildVersion < 3)
        {
            oldBuild.Signals = ReduceToIndex(oldBuild.Signals).ToImmutableArray();
            logger.LogDebug("Reducing signal names to index for build {OldBuildHash}", oldBuild.Hash);
        }

        if (oldBuild.BuildVersion < 4)
        {
            oldBuild.Modules = ReduceToIndex(oldBuild.Modules).ToImmutableArray();
            logger.LogDebug("Reducing module names to index for build {OldBuildHash}", oldBuild.Hash);
        }

        if (oldBuild.BuildVersion < CurrentBuildVersion)
        {
            logger.LogInformation("Upgrading build {OldBuildName}({OldBuildHash}) from build version {OldBuildVersion} to current version", oldBuild.BuildName, oldBuild.Hash, oldBuild.BuildVersion);
            oldBuild.BuildVersion = CurrentBuildVersion;
        }

        if (ShouldFixCvBuilds(oldBuild) && oldBuild.Skills.Contains(52))
        {
            oldBuild.Skills = oldBuild.Skills.Replace(52, 83);
            logger.LogDebug("Replacing skill 52 with new skill 83 (Combat Maneuver Specialist)");
        }

        return oldBuild;
    }

    private static bool ShouldFixCvBuilds(Build build)
    {
        var minVersion = new Version(0, 15, 2);
        return AppData.GameVersion?.MainVersion >= minVersion && GameDataHelper.GetClassFromIndex(build.ShipIndex) == ShipClass.AirCarrier;
    }

    private static string CreateHash(Build build)
    {
        string buildString = JsonSerializer.Serialize(build, AppConstants.JsonSerializerOptions);
        byte[] textData = System.Text.Encoding.UTF8.GetBytes(buildString);
        byte[] hash = SHA256.HashData(textData);
        return Convert.ToHexString(hash);
    }

    public override int GetHashCode()
    {
        var hashCode = default(HashCode);
        hashCode.Add(this.Hash);
        return hashCode.ToHashCode();
    }

    public override bool Equals(object? obj)
    {
        if (obj is Build build)
        {
            return this.Hash == build.Hash;
        }

        return false;
    }

    public string CreateStringFromBuild()
    {
        string buildString = JsonSerializer.Serialize(this, AppConstants.JsonSerializerOptions);
        using var output = new MemoryStream();
        using (var gzip = new DeflateStream(output, CompressionLevel.Optimal))
        {
            using (var writer = new StreamWriter(gzip, System.Text.Encoding.UTF8))
            {
                writer.Write(buildString);
            }
        }

        byte[] bytes = output.ToArray();
        string encodedOutput = Convert.ToBase64String(bytes);
        return encodedOutput;
    }

    public string CreateShortStringFromBuild()
    {
        string buildString = $"{this.ShipIndex};{string.Join(ListSeparator, ReduceToIndex(this.Modules))};{string.Join(ListSeparator, ReduceToIndex(this.Upgrades))};{this.Captain};{string.Join(ListSeparator, this.Skills)};{string.Join(ListSeparator, ReduceToIndex(this.Consumables))};{string.Join(ListSeparator, ReduceToIndex(this.Signals))};{this.BuildVersion};{this.BuildName}";
        return buildString;
    }

    private static IEnumerable<string> ReduceToIndex(IEnumerable<string> names)
    {
        return names.Select(x => x.Split("_")[0]);
    }
}
