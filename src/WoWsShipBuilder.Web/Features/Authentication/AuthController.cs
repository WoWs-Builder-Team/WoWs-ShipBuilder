using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using WoWsShipBuilder.Web.Infrastructure;

namespace WoWsShipBuilder.Web.Features.Authentication;

[Route("/api/[controller]")]
[ApiController]
public class AuthController : ControllerBase
{
    /// <summary>
    /// The cookie that ties a login callback to the browser that started the login.
    /// </summary>
    internal const string StateCookieName = "wowssb-login-state";

    private const string CallbackPath = "/api/auth/callback";

    private const int StateLength = 32;

    private static readonly TimeSpan StateLifetime = TimeSpan.FromMinutes(10);

    private readonly AdminOptions options;

    private readonly ILogger<AuthController> logger;

    private readonly AuthenticationService authenticationService;

    public AuthController(IOptions<AdminOptions> options, ILogger<AuthController> logger, AuthenticationService authenticationService)
    {
        this.options = options.Value;
        this.logger = logger;
        this.authenticationService = authenticationService;
    }

    /// <summary>
    /// Wargaming redirects here after the login. The state in the path must match the state cookie set by
    /// <see cref="Login"/>, so that only logins started in the same browser are completed.
    /// </summary>
    [HttpGet("callback/{state}")]
    public async Task<ActionResult> Callback(
        string state,
        [FromQuery(Name = "status")] string? status,
        [FromQuery(Name = "access_token")] string? accessToken,
        [FromQuery(Name = "account_id")] string? accountId)
    {
        string? expectedState = this.Request.Cookies[StateCookieName];
        this.Response.Cookies.Delete(StateCookieName, this.CreateStateCookieOptions());
        if (expectedState is null || !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(state), Encoding.UTF8.GetBytes(expectedState)))
        {
            this.logger.LogWarning("Rejected a login callback without a matching state");
            return this.Redirect("/auth-failed");
        }

        if (!string.Equals(status, "ok", StringComparison.Ordinal))
        {
            this.logger.LogDebug("Authentication canceled. Status: {Status}, Message: {Message}, Code: {Code}", status, this.Request.Query["message"].ToString(), this.Request.Query["code"].ToString());
            return this.Redirect("/");
        }

        var account = await this.authenticationService.VerifyToken(accountId, accessToken);
        if (account is null)
        {
            return this.Redirect("/auth-failed");
        }

        var principal = this.authenticationService.CreatePrincipalForUser(accessToken!, account.AccountId, account.Nickname);
        await this.HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, principal, new() { IsPersistent = true });
        return this.Redirect("/");
    }

    [HttpGet("login/{server:regex(^(eu|asia|com)$):required}")]
    public ActionResult Login(string server)
    {
        string state = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(StateLength));
        this.Response.Cookies.Append(StateCookieName, state, this.CreateStateCookieOptions());

        string baseUrl = $"{this.Request.Scheme}://{this.Request.Host}{this.Request.PathBase}";
        var redirectUri = $"{baseUrl}{CallbackPath}/{state}";
        string url = @$"https://api.worldoftanks.{server}/wot/auth/login/?application_id={Uri.EscapeDataString(this.options.WgApiKey)}&redirect_uri={Uri.EscapeDataString(redirectUri)}";
        return this.Redirect(url);
    }

    private CookieOptions CreateStateCookieOptions() => new()
    {
        HttpOnly = true,
        IsEssential = true,
        MaxAge = StateLifetime,
        Path = CallbackPath,

        // Lax, because the cookie must be sent when Wargaming redirects back to the callback.
        SameSite = SameSiteMode.Lax,
        Secure = this.Request.IsHttps,
    };

    [HttpGet("logout")]
    public async Task<ActionResult> Logout()
    {
        await this.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return this.Redirect("/");
    }
}
