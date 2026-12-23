using System.Net;
using System.Text;
using System.Text.Json;
using MechanicalCalculatorWeb.Models;
using MechanicalCalculatorWeb.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using Xunit;

namespace Mekanika.Tests;

/// <summary>
/// The Supabase project is paused whenever nobody has used it for a week, and until Dec 2026
/// every signed-in visitor who opened the site during a pause was signed out for good. What
/// may end a session, and what may not, is checked here against a stand-in server.
/// </summary>
public class SessionTests
{
    private const string Key = "mekanika.session";

    private sealed class Server : HttpMessageHandler
    {
        public Func<HttpRequestMessage, HttpResponseMessage> Answer = _ => throw new HttpRequestException("Failed to fetch");
        public List<string> Calls { get; } = new();
        public TaskCompletionSource? Gate;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls.Add(request.RequestUri!.PathAndQuery);
            if (Gate != null) await Gate.Task;
            return Answer(request);
        }
    }

    private sealed class Browser : IJSRuntime
    {
        public Dictionary<string, string> Storage { get; } = new();
        public bool Reachable = true;

        public ValueTask<T> InvokeAsync<T>(string identifier, object?[]? args)
        {
            object? result = null;
            switch (identifier)
            {
                case "mekanikaAuth.get": result = Storage.GetValueOrDefault((string)args![0]!); break;
                case "mekanikaAuth.set": Storage[(string)args![0]!] = (string)args[1]!; break;
                case "mekanikaAuth.remove": Storage.Remove((string)args![0]!); break;
                case "mekanikaAuth.isReachable": result = Reachable; break;
            }
            return ValueTask.FromResult((T)result!);
        }

        public ValueTask<T> InvokeAsync<T>(string identifier, CancellationToken ct, object?[]? args)
            => InvokeAsync<T>(identifier, args);
    }

    private sealed class Navigation : NavigationManager
    {
        public string? Target;
        public Navigation() => Initialize("https://example.test/", "https://example.test/");
        protected override void NavigateToCore(string uri, NavigationOptions options) => Target = uri;
    }

    private readonly Server _server = new();
    private readonly Browser _browser = new();
    private readonly Navigation _navigation = new();
    private readonly SupabaseConfig _config = new() { Url = "https://db.test", PublishableKey = "k" };
    private readonly HttpClient _http;
    private readonly SupabaseAuthService _auth;
    private int _announced;

    public SessionTests()
    {
        _http = new HttpClient(_server);
        _auth = new SupabaseAuthService(_http, _config, _navigation, _browser);
        _auth.AuthStateChanged += () => _announced++;
    }

    private void Store(string refreshToken, int secondsLeft, string user = "u1")
        => _browser.Storage[Key] = JsonSerializer.Serialize(new UserSession
        {
            AccessToken = "access-" + refreshToken,
            RefreshToken = refreshToken,
            ExpiresAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + secondsLeft,
            UserId = user,
            Email = user + "@example.test"
        });

    private static HttpResponseMessage Json(string body, HttpStatusCode status = HttpStatusCode.OK)
        => new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private static HttpResponseMessage NewTokens(HttpRequestMessage _)
        => Json("""{"access_token":"access-new","refresh_token":"new","expires_in":3600,"user":{"id":"u1","email":"u1@example.test"}}""");

    [Theory]
    [InlineData(null)]
    [InlineData(500)]
    [InlineData(503)]
    [InlineData(540)] // Supabase: project paused
    [InlineData(429)]
    public async Task No_answer_keeps_the_session(int? status)
    {
        Store("old", -10);
        if (status != null) _server.Answer = _ => Json("{}", (HttpStatusCode)status);

        Assert.NotNull(await _auth.InitializeAsync());
        Assert.Null(await _auth.GetValidAccessTokenAsync());
        Assert.True(_browser.Storage.ContainsKey(Key));
        Assert.Equal(SupabaseAuthService.UnreachableMessage, _auth.NoTokenMessage);
    }

    [Theory]
    [InlineData(400)]
    [InlineData(401)]
    [InlineData(403)]
    public async Task A_refusal_ends_the_session(int status)
    {
        Store("old", -10);
        _server.Answer = _ => Json("""{"error":"invalid_grant"}""", (HttpStatusCode)status);

        Assert.Null(await _auth.InitializeAsync());
        Assert.False(_browser.Storage.ContainsKey(Key));
        Assert.NotEqual(SupabaseAuthService.UnreachableMessage, _auth.NoTokenMessage);
    }

    [Fact]
    public async Task The_session_works_again_and_is_announced_when_the_service_returns()
    {
        Store("old", -10);
        await _auth.InitializeAsync();
        var before = _announced;

        _server.Answer = NewTokens;

        Assert.Equal("access-new", await _auth.GetValidAccessTokenAsync());
        Assert.Equal(before + 1, _announced);
    }

    [Fact]
    public async Task A_token_that_is_still_good_is_used_when_the_early_refresh_fails()
    {
        Store("old", 60);
        await _auth.InitializeAsync();

        Assert.Equal("access-old", await _auth.GetValidAccessTokenAsync());
    }

    [Fact]
    public async Task An_ordinary_refresh_is_not_announced()
    {
        Store("old", 60);
        await _auth.InitializeAsync();
        var before = _announced;
        _server.Answer = NewTokens;

        Assert.Equal("access-new", await _auth.GetValidAccessTokenAsync());
        Assert.Equal(before, _announced);
    }

    [Fact]
    public async Task Requests_made_together_share_one_refresh()
    {
        Store("old", 60);
        await _auth.InitializeAsync();
        _server.Answer = NewTokens;
        _server.Gate = new TaskCompletionSource();

        var a = _auth.GetValidAccessTokenAsync();
        var b = _auth.GetValidAccessTokenAsync();
        _server.Gate.SetResult();

        Assert.Equal("access-new", await a);
        Assert.Equal("access-new", await b);
        Assert.Single(_server.Calls);
    }

    [Fact]
    public async Task A_session_refreshed_by_another_tab_is_taken_over()
    {
        Store("old", 60);
        await _auth.InitializeAsync();
        Store("from-other-tab", 3600);

        Assert.Equal("access-from-other-tab", await _auth.GetValidAccessTokenAsync());
        Assert.Empty(_server.Calls);
    }

    [Fact]
    public async Task Another_tab_refreshing_first_does_not_end_this_session()
    {
        Store("old", 60);
        await _auth.InitializeAsync();
        _server.Answer = _ =>
        {
            Store("from-other-tab", 3600);
            return Json("{}", HttpStatusCode.BadRequest);
        };

        Assert.Equal("access-from-other-tab", await _auth.GetValidAccessTokenAsync());
    }

    [Fact]
    public async Task Signing_out_during_a_refresh_stays_signed_out()
    {
        Store("old", 60);
        await _auth.InitializeAsync();
        _server.Gate = new TaskCompletionSource();
        _server.Answer = NewTokens;

        var refresh = _auth.RefreshAsync();
        var signOut = _auth.SignOutAsync();
        _server.Gate.SetResult();
        await Task.WhenAll(refresh, signOut);

        Assert.Null(_auth.CurrentSession);
        Assert.False(_browser.Storage.ContainsKey(Key));
    }

    [Fact]
    public async Task An_account_can_be_deleted_from_a_tab_left_open_past_the_hour()
    {
        Store("old", -10);
        await _auth.InitializeAsync(); // no answer yet, so the token stays expired
        string? bearer = null;
        _server.Answer = r =>
        {
            if (!r.RequestUri!.AbsolutePath.EndsWith("delete_current_user")) return NewTokens(r);
            bearer = r.Headers.Authorization?.ToString();
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        };

        var (ok, _) = await _auth.DeleteAccountAsync();

        Assert.True(ok);
        Assert.Equal("Bearer access-new", bearer);
        Assert.Null(_auth.CurrentSession);
    }

    [Fact]
    public async Task Google_sign_in_does_not_leave_the_site_when_the_service_is_down()
    {
        _browser.Reachable = false;
        Assert.Equal(SupabaseAuthService.UnreachableMessage, await _auth.SignInWithGoogleAsync());
        Assert.Null(_navigation.Target);

        _browser.Reachable = true;
        Assert.Null(await _auth.SignInWithGoogleAsync());
        Assert.StartsWith("https://db.test/auth/v1/authorize", _navigation.Target);
    }

    [Fact]
    public async Task A_failed_list_is_not_an_empty_list()
    {
        Store("old", 3600);
        await _auth.InitializeAsync();
        var storage = new CalculationStorageService(_http, _config, _auth);

        Assert.Null(await storage.ListAsync());

        _server.Answer = _ => Json("[]");
        Assert.Empty((await storage.ListAsync())!);
    }

    [Fact]
    public async Task Library_entries_survive_a_failed_reload_but_not_a_sign_out()
    {
        // Not a name another test looks for: the material list is shared by the whole run.
        const string name = "Session test steel";
        Store("old", 3600);
        await _auth.InitializeAsync();
        var library = new CustomLibraryService(_http, _config, _auth);
        bool Listed() => MaterialService.CustomMaterials.Any(m => m.Name == name);

        _server.Answer = _ => Json("[{\"id\":\"1\",\"kind\":\"material\",\"name\":\"" + name + "\",\"data\":{\"yieldStrength\":300}}]");
        await library.RefreshAsync();
        Assert.True(Listed());
        Assert.Single(_server.Calls);

        _server.Answer = _ => throw new HttpRequestException();
        await library.RefreshAsync();
        Assert.True(Listed());

        await _auth.SignOutAsync();
        await library.RefreshAsync();
        Assert.False(Listed());
    }
}
