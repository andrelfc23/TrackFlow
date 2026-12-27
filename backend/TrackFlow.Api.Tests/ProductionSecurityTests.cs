
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication.OAuth;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;

namespace TrackFlow.Api.Tests;

public sealed class ProductionSecurityTests
{
    // Test 1 – Kontrollera att backend fungerar i Production.
    [Fact]
    public async Task Health_ReturnsOk()
    {
        using var factory = new ProductionFactory();
        using var client = factory.NewClient();

        var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    // Test 2 – HTTPS och korrekt domän accepteras.
    [Fact]
    public async Task ValidHttpsRequest_IsAccepted()
    {
        using var factory = new ProductionFactory();
        using var client = factory.NewClient();

        var response = await client.GetAsync("/api/auth/status");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    // Test 3 – HTTP istället för HTTPS blockeras.
    [Fact]
    public async Task HttpRequest_IsRejected()
    {
        using var factory = new ProductionFactory();
        using var client = factory.NewClient(
            "http://trackflow.example.test");

        var response = await client.GetAsync("/api/auth/status");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    // Test 4 – Felaktig domän blockeras.
    [Fact]
    public async Task InvalidHost_IsRejected()
    {
        using var factory = new ProductionFactory();
        using var client = factory.NewClient(
            "https://invalid.example.test");

        var response = await client.GetAsync("/api/auth/status");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    // Test 5 – Felaktigt portnummer blockeras.
    [Fact]
    public async Task InvalidPort_IsRejected()
    {
        using var factory = new ProductionFactory();
        using var client = factory.NewClient(
            "https://trackflow.example.test:8080");

        var response = await client.GetAsync("/api/auth/status");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    // Test 6 – Känsliga svar får inte cachelagras.
    [Fact]
    public async Task AuthenticationResponse_IsNotCached()
    {
        using var factory = new ProductionFactory();
        using var client = factory.NewClient();

        var response = await client.GetAsync("/api/auth/status");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore == true);
    }

    // Test 7 – Obehöriga användare får inte tillgång till musik-API:t.
    [Fact]
    public async Task AnonymousMusicRequest_IsUnauthorized()
    {
        using var factory = new ProductionFactory();
        using var client = factory.NewClient();

        var response = await client.GetAsync("/api/music/tracks");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    // Test 8 – Spotify-endpoints finns inte när Feature Flag är av.
    [Fact]
    public async Task DisabledSpotify_ReturnsNotFound()
    {
        using var factory = new ProductionFactory(false);
        using var client = factory.NewClient();

        var response = await client.GetAsync("/api/auth/status");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);

        var health = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, health.StatusCode);
    }

    // Test 9 – OAuth använder rätt callback-adress.
    [Fact]
    public async Task OAuthRedirect_UsesCorrectHttpsAddress()
    {
        using var factory = new ProductionFactory();
        using var client = factory.NewClient();

        var response = await client.GetAsync(
            "/api/auth/spotify/login");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        var location = response.Headers.Location!;

        Assert.Equal("accounts.spotify.com", location.Host);

        var query = QueryHelpers.ParseQuery(location.Query);

        Assert.Equal(
            "https://trackflow.example.test/api/auth/spotify/callback",
            query["redirect_uri"].ToString());

        Assert.Equal(
            "S256",
            query["code_challenge_method"].ToString());

        Assert.False(query.ContainsKey("client_secret"));
    }

    // Test 10 – Ogiltiga och saknade CSRF-tokens blockeras.
    [Theory]
    [InlineData(null)]
    [InlineData("invalid-token")]
    public async Task InvalidCsrfToken_IsRejected(string? token)
    {
        using var factory = new ProductionFactory();
        using var client = factory.NewClient();

        await SignIn(client);

        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            "/api/auth/logout");

        if (token is not null)
        {
            request.Headers.Add("X-CSRF-TOKEN", token);
        }

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        // Kontrollera att användaren fortfarande är inloggad.
        var status = await client.GetFromJsonAsync<JsonElement>(
            "/api/auth/status");

        Assert.True(status.GetProperty("authenticated").GetBoolean());
    }

    // Test 11 – Sessionscookien har rätt säkerhetsinställningar.
    [Fact]
    public async Task SessionCookie_IsSecure()
    {
        using var factory = new ProductionFactory();
        using var client = factory.NewClient();

        var cookie = await SignIn(client);

        Assert.Contains("secure", cookie.ToLowerInvariant());
        Assert.Contains("httponly", cookie.ToLowerInvariant());
        Assert.Contains("samesite=lax", cookie.ToLowerInvariant());
    }

    // Test 12 – En giltig CSRF-token tillåter utloggning.
    [Fact]
    public async Task ValidCsrfToken_AllowsLogout()
    {
        using var factory = new ProductionFactory();
        using var client = factory.NewClient();

        await SignIn(client);

        var status = await client.GetFromJsonAsync<JsonElement>(
            "/api/auth/status");

        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            "/api/auth/logout");

        request.Headers.Add(
            "X-CSRF-TOKEN",
            status.GetProperty("csrfToken").GetString());

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        status = await client.GetFromJsonAsync<JsonElement>(
            "/api/auth/status");

        Assert.False(status.GetProperty("authenticated").GetBoolean());
    }

    // Test 13 – En osäker produktionsadress accepteras inte.
    [Fact]
    public void InvalidPublicOrigin_PreventsStartup()
    {
        using var factory = new ProductionFactory(
            true,
            "http://trackflow.example.test");

        var exception = Record.Exception(() => factory.CreateClient());

        Assert.NotNull(exception);
        Assert.Contains("App:PublicOrigin", exception.ToString());
    }

    // Hjälpmetod för att simulera en Spotify-inloggning.
    private static async Task<string> SignIn(HttpClient client)
    {
        var login = await client.GetAsync("/api/auth/spotify/login");

        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);

        var state = QueryHelpers.ParseQuery(
            login.Headers.Location!.Query)["state"].ToString();

        var callback = await client.GetAsync(
            QueryHelpers.AddQueryString(
                "/api/auth/spotify/callback",
                new Dictionary<string, string?>
                {
                    ["code"] = "test-code",
                    ["state"] = state
                }));

        Assert.Equal(HttpStatusCode.Redirect, callback.StatusCode);

        Assert.Equal(
            "https://trackflow.example.test/?spotify=connected",
            callback.Headers.Location!.ToString());

        return callback.Headers.GetValues("Set-Cookie")
            .Single(cookie => cookie.StartsWith("TrackFlow.Session="));
    }
}

// Skapar en separat testinstans av TrackFlow i Production.
internal sealed class ProductionFactory(
    bool enableSpotify = true,
    string publicOrigin = "https://trackflow.example.test")
    : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Production");

        builder.UseSetting(
            "App:EnableSpotify",
            enableSpotify ? "true" : "false");

        builder.UseSetting(
            "App:PublicOrigin",
            publicOrigin);

        builder.UseSetting(
            "Spotify:ClientId",
            "integration-test-client");

        builder.UseSetting(
            "Spotify:ClientSecret",
            "integration-test-secret");

        builder.ConfigureServices(services =>
        {
            services.PostConfigure<OAuthOptions>("Spotify", options =>
            {
                options.Backchannel =
                    new HttpClient(new FakeSpotifyHandler());
            });
        });
    }

    public HttpClient NewClient(
        string address = "https://trackflow.example.test")
    {
        return CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri(address),
            AllowAutoRedirect = false,
            HandleCookies = true
        });
    }
}
