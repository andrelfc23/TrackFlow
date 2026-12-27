
using TrackFlow.Api.Spotify;
using TrackFlow.Api.Auth;
using TrackFlow.Api.Configuration;

var builder = WebApplication.CreateBuilder(args);

var isDevelopment = builder.Environment.IsDevelopment();

var enableSpotify = isDevelopment ||
    builder.Configuration.GetValue<bool>("App:EnableSpotify");

Uri? origin = null;

if (isDevelopment)
{
    builder.WebHost.UseUrls(LocalDevelopment.BackendUrl);
}

builder.Services.AddOpenApi();

if (enableSpotify)
{
    origin = AppOrigin.Get(
        builder.Configuration,
        builder.Environment);

    builder.Services.AddTrackFlowAuthentication(
        builder.Configuration,
        builder.Environment,
        origin);
}

var app = builder.Build();

if (enableSpotify)
{
    if (isDevelopment)
    {
        app.UseLocalAuthRequestPolicy();
    }
    else
    {
        app.UseProductionAuthRequestPolicy(origin!);
    }

    app.UseAuthentication();
    app.UseAuthorization();

    app.MapAuthEndpoints(origin!);
    app.MapMusicEndpoints();
}

if (isDevelopment)
{
    app.MapOpenApi();
}

app.MapGet("/health", () =>
    Results.Ok(new { status = "ok" }));

if (!isDevelopment)
{
    app.UseDefaultFiles();
    app.UseStaticFiles();
}

app.Run();

public partial class Program { }
