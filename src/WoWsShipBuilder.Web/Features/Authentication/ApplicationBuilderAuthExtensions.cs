namespace WoWsShipBuilder.Web.Features.Authentication;

public static class ApplicationBuilderAuthExtensions
{
    public static IApplicationBuilder UseShipBuilderAuth(this IApplicationBuilder app)
    {
        var cookiePolicy = new CookiePolicyOptions
        {
            MinimumSameSitePolicy = SameSiteMode.Strict,

            // Browsers do not send strict cookies on the redirect back from Wargaming, so the login state cookie has to stay lax.
            OnAppendCookie = context => AllowLaxLoginStateCookie(context.CookieName, context.CookieOptions),
            OnDeleteCookie = context => AllowLaxLoginStateCookie(context.CookieName, context.CookieOptions),
        };

        app.UseAuthentication();
        app.UseAuthorization();
        app.UseCookiePolicy(cookiePolicy);

        return app;
    }

    private static void AllowLaxLoginStateCookie(string cookieName, CookieOptions options)
    {
        if (cookieName.Equals(AuthController.StateCookieName, StringComparison.Ordinal))
        {
            options.SameSite = SameSiteMode.Lax;
        }
    }
}
