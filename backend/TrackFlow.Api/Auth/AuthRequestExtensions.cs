using TrackFlow.Api.Configuration;

namespace TrackFlow.Api.Auth;

internal static class AuthRequestExtensions
{
    public static WebApplication UseLocalAuthRequestPolicy(this WebApplication app)
    {
        if (!app.Environment.IsDevelopment())
            throw new InvalidOperationException("Configure HTTPS, public origins and production secret storage before deploying Spotify login.");

        app.Use(async (context, next) =>
        {
            if ((context.Request.Path.StartsWithSegments("/api/auth") || context.Request.Path.StartsWithSegments("/api/music")))
            {
                context.Response.Headers.CacheControl = "no-store";
                // Vite forwards the original host. Keep OAuth redirects on the registered, fixed origin.
                if (context.Request.Host.Value != LocalDevelopment.FrontendHost)
                {
                    if (context.Request.Path == "/api/auth/spotify/login")
                        context.Response.Redirect(LocalDevelopment.FrontendUrl + "/api/auth/spotify/login");
                    else context.Response.StatusCode = 400;
                    return;
                }
            }
            await next();
        });
        return app;
    }


public static WebApplication UseProductionAuthRequestPolicy(
    this WebApplication app, Uri origin)
{
    app.Use(async (context, next) =>
    {
        if (context.Request.Path.StartsWithSegments("/api/auth") ||
            context.Request.Path.StartsWithSegments("/api/music"))
        {
            context.Response.Headers.CacheControl = "no-store";

            var host = context.Request.Host;
            var port = host.Port ?? 443;

            if (!context.Request.IsHttps ||
                !string.Equals(
                    host.Host,
                    origin.Host,
                    StringComparison.OrdinalIgnoreCase) ||
                port != origin.Port)
            {
                context.Response.StatusCode = 400;
                return;
            }
        }

        await next();
    });

    return app;
}

}
