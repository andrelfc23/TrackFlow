
using TrackFlow.Api.Spotify;
using TrackFlow.Api.Auth;
using TrackFlow.Api.Configuration;

var builder = WebApplication.CreateBuilder(args);

if (builder.Environment.IsDevelopment())
{
    builder.WebHost.UseUrls(LocalDevelopment.BackendUrl);
}

builder.Services.AddOpenApi();
builder.Services.AddTrackFlowAuthentication(
    builder.Configuration, builder.Environment);

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseLocalAuthRequestPolicy();
}

app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/health", () =>
    Results.Ok(new { status = "ok" }));

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapAuthEndpoints();
    app.MapMusicEndpoints();
}

app.Run();

public partial class Program { }
