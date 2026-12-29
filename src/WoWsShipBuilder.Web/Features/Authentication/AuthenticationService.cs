using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Extensions.Options;
using WoWsShipBuilder.Infrastructure.ApplicationData;
using WoWsShipBuilder.Web.Infrastructure;

namespace WoWsShipBuilder.Web.Features.Authentication;

public class AuthenticationService
{
    private readonly ILogger<AuthenticationService> logger;
    private readonly AdminOptions options;
    private readonly HttpClient client;

    public AuthenticationService(ILogger<AuthenticationService> logger, IOptions<AdminOptions> options, HttpClient client)
    {
        this.logger = logger;
        this.client = client;
        this.options = options.Value;
    }

    /// <summary>
    /// Checks with Wargaming that the access token belongs to the account.
    /// </summary>
    /// <param name="accountId">The account id returned by the login.</param>
    /// <param name="accessToken">The access token returned by the login.</param>
    /// <returns>The verified account with its nickname as Wargaming reports it, or <see langword="null"/> if the token is not valid for the account.</returns>
    public async Task<VerifiedAccount?> VerifyToken(string? accountId, string? accessToken)
    {
        if (string.IsNullOrEmpty(accessToken) || !long.TryParse(accountId, NumberStyles.None, CultureInfo.InvariantCulture, out long numericId))
        {
            return null;
        }

        string? server = numericId switch
        {
            > 500_000_000 and < 1_000_000_000 => "eu",
            > 1_000_000_000 and < 2_000_000_000 => "com",
            > 2_000_000_000 => "asia",
            _ => null,
        };

        if (server is null)
        {
            this.logger.LogInformation("Rejected login for unsupported account id {AccountId}", numericId);
            return null;
        }

        this.logger.LogInformation("Verifying access token for account {}", accountId);
        string requestedId = numericId.ToString(CultureInfo.InvariantCulture);
        var checkUrl = @$"https://api.worldofwarships.{server}/wows/account/info/?application_id={this.options.WgApiKey}&account_id={requestedId}&access_token={Uri.EscapeDataString(accessToken)}&fields=private,nickname";
        var request = new HttpRequestMessage(HttpMethod.Get, checkUrl);
        var response = await this.client.SendAsync(request);

        if (response.IsSuccessStatusCode)
        {
            var responseData = await response.Content.ReadFromJsonAsync<WgResponse>();
            if (responseData is not null && responseData.Status.Equals("ok", StringComparison.Ordinal))
            {
                // Private data is only returned for the account that owns the token, so it has to be read from the entry of the requested account.
                if (responseData.Data.TryGetValue(requestedId, out var accountData) && accountData?.Private is { Count: > 0 })
                {
                    this.logger.LogInformation("Token-verification for account {} successful", accountId);
                    return new(requestedId, string.IsNullOrWhiteSpace(accountData.Nickname) ? requestedId : accountData.Nickname);
                }
            }
        }

        this.logger.LogInformation("Token-verification for account {} failed", accountId);
        return null;
    }

    public ClaimsPrincipal CreatePrincipalForUser(string accessToken, string accountId, string nickname)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, accountId),
            new(ClaimTypes.Name, nickname),
            new(ClaimTypes.UserData, accessToken),
        };

        if (this.options.AdminUsers.Contains(accountId))
        {
            claims.Add(new(ClaimTypes.Role, AppConstants.AdminRoleName));
        }

        if (this.options.BuildCurators.Contains(accountId))
        {
            claims.Add(new(ClaimTypes.Role, AppConstants.BuildCuratorRoleName));
        }

        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        return new(identity);
    }
}

/// <summary>
/// An account whose access token was verified with Wargaming.
/// </summary>
/// <param name="AccountId">The account id.</param>
/// <param name="Nickname">The nickname reported by Wargaming.</param>
public sealed record VerifiedAccount(string AccountId, string Nickname);
