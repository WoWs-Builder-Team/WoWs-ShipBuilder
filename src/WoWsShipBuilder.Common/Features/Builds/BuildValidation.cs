using System.Diagnostics.CodeAnalysis;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Logging;
using WoWsShipBuilder.Infrastructure.Localization;
using WoWsShipBuilder.Infrastructure.Localization.Resources;
using WoWsShipBuilder.Infrastructure.Utility;

namespace WoWsShipBuilder.Features.Builds;

public static class BuildValidation
{
    private static readonly TimeSpan ShortLinkTimeout = TimeSpan.FromSeconds(5);

    public static async Task<BuildStringValidationResult> ValidateBuildString(string buildStr, string selectedShipIndex, ILocalizer localizer, string shortUrlUriPrefix)
    {
        var validatedBuildString = string.Empty;
        if (string.IsNullOrWhiteSpace(buildStr))
        {
            return new(null, validatedBuildString);
        }

        if (TryGetShortLink(buildStr, shortUrlUriPrefix, out var shortLink))
        {
            string? longUrl = await RetrieveLongUrlFromShortLink(shortLink);

            if (longUrl is not null && QueryHelpers.ParseQuery(longUrl).TryGetValue("build", out var buildStrFromUrl))
            {
                buildStr = buildStrFromUrl.ToString();
            }
            else
            {
                return new(localizer.SimpleAppLocalization(nameof(Translation.Validation_InvalidBuild)), validatedBuildString);
            }
        }

        if (QueryHelpers.ParseQuery(buildStr).TryGetValue("build", out var buildStringFromUrl))
        {
            buildStr = buildStringFromUrl.ToString();
        }

        // this is needed to avoid executing the try/catch even when we already know it is going to fail and so get a better performance
        if (buildStr.Contains(';'))
        {
            try
            {
                var build = Build.CreateBuildFromString(buildStr);
                if (selectedShipIndex.Equals(build.ShipIndex, StringComparison.Ordinal))
                {
                    validatedBuildString = buildStr;
                    return new(null, validatedBuildString);
                }

                return new($"{localizer.SimpleAppLocalization(nameof(Translation.Validation_Incompatibility))}. {localizer.SimpleAppLocalization(nameof(Translation.Validation_SelectedShip))}: {localizer.GetGameLocalization(selectedShipIndex + "_FULL").Localization} ≠ {localizer.SimpleAppLocalization(nameof(Translation.Validation_ShipInBuild))}: {localizer.GetGameLocalization(build.ShipIndex + "_FULL").Localization}", validatedBuildString);
            }
            catch (FormatException)
            {
                return new(localizer.SimpleAppLocalization(nameof(Translation.Validation_InvalidBuild)), validatedBuildString);
            }
        }

        return new(localizer.SimpleAppLocalization(nameof(Translation.Validation_InvalidBuild)), validatedBuildString);
    }

    public static string? ValidateBuildName(string buildName)
    {
        List<char> invalidChars = Path.GetInvalidFileNameChars().ToList();
        invalidChars.Add(';');
        List<char> invalidCharsInBuildName = invalidChars.FindAll(buildName.Contains);
        return invalidCharsInBuildName.Count != 0 ? $"Invalid characters {string.Join(' ', invalidCharsInBuildName)}" : null;
    }

    /// <summary>
    /// Checks whether the input is a link to the configured short link domain.
    /// </summary>
    /// <param name="input">The text entered by the user.</param>
    /// <param name="shortLinkDomain">The short link domain, as a host name or as a URL.</param>
    /// <param name="shortLink">The short link to resolve, always using HTTPS.</param>
    /// <returns><see langword="true"/> if the host of the input is exactly the short link domain.</returns>
    public static bool TryGetShortLink(string input, string? shortLinkDomain, [NotNullWhen(true)] out Uri? shortLink)
    {
        shortLink = null;
        string? domain = GetHost(shortLinkDomain);
        if (domain is null || string.IsNullOrWhiteSpace(input))
        {
            return false;
        }

        string link = input.Trim();
        if (link.StartsWith(domain + '/', StringComparison.OrdinalIgnoreCase))
        {
            link = "https://" + link;
        }

        if (!Uri.TryCreate(link, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp) ||
            !uri.IsDefaultPort ||
            !string.IsNullOrEmpty(uri.UserInfo) ||
            !uri.Host.Equals(domain, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        shortLink = new UriBuilder(uri) { Scheme = Uri.UriSchemeHttps, Port = -1 }.Uri;
        return true;
    }

    public static async Task<string?> RetrieveLongUrlFromShortLink(Uri shortLink)
    {
        // this allows you to set the settings so that we can get the redirect url
        using HttpClient client = new(new HttpClientHandler
        {
            AllowAutoRedirect = false,
        })
        {
            Timeout = ShortLinkTimeout,
        };

        try
        {
            using var response = await client.GetAsync(shortLink);

            // Read the response to see if we have the redirected url
            if ((int)response.StatusCode is >= 300 and < 400 && response.Headers.Location is { IsAbsoluteUri: true } location)
            {
                return location.AbsoluteUri;
            }
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            Logging.Logger.LogWarning(e, "Unable to resolve short link {ShortLink}", shortLink);
        }

        return null;
    }

    private static string? GetHost(string? domain)
    {
        if (string.IsNullOrWhiteSpace(domain))
        {
            return null;
        }

        // Older configurations contain a URL instead of a host name.
        return Uri.TryCreate(domain, UriKind.Absolute, out var uri) ? uri.Host : domain.Trim().TrimEnd('/');
    }

    public sealed record BuildStringValidationResult(string? ValidationMessage, string ValidatedBuildString);
}
