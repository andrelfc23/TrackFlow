
namespace TrackFlow.Api.Configuration;

internal static class AppOrigin
{
    public static Uri Get(
        IConfiguration configuration,
        IWebHostEnvironment environment)
    {
        if (environment.IsDevelopment())
        {
            return new Uri(LocalDevelopment.FrontendUrl);
        }

        var publicOrigin = configuration["App:PublicOrigin"];

        if (!Uri.TryCreate(publicOrigin, UriKind.Absolute, out var origin)
            || origin.Scheme != Uri.UriSchemeHttps
            || string.IsNullOrEmpty(origin.Host)
            || !string.IsNullOrEmpty(origin.UserInfo)
            || origin.AbsolutePath != "/"
            || !string.IsNullOrEmpty(origin.Query)
            || !string.IsNullOrEmpty(origin.Fragment))
        {
            throw new InvalidOperationException(
                "App:PublicOrigin must be a valid HTTPS origin.");
        }

        return origin;
    }
}
