using System.Net.Http.Json;
using System.Text.Json;
using MechanicalCalculatorWeb.Models;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace MechanicalCalculatorWeb.Services;

/// <summary>
/// Talks to Supabase GoTrue (auth) and PostgREST (the delete-account RPC) over plain
/// HttpClient — no Supabase SDK, to keep the WASM download small. Owns the persisted
/// <see cref="UserSession"/>; the AuthenticationStateProvider layers ClaimsPrincipal
/// on top of it.
/// </summary>
public class SupabaseAuthService
{
    private const string SessionStorageKey = "mekanika.session";

    private readonly HttpClient _http;
    private readonly SupabaseConfig _config;
    private readonly NavigationManager _navigation;
    private readonly IJSRuntime _js;

    private UserSession? _session;
    private Task<bool>? _refresh;
    private bool _unreachable;

    public SupabaseAuthService(HttpClient http, SupabaseConfig config, NavigationManager navigation, IJSRuntime js)
    {
        _http = http;
        _config = config;
        _navigation = navigation;
        _js = js;
    }

    /// <summary>
    /// Raised when someone signs in or out, and when the account service answers again after
    /// having been unreachable. Not on an ordinary token refresh: the user is the same, and
    /// the listeners reload the custom libraries under an open form.
    /// </summary>
    public event Action? AuthStateChanged;

    public UserSession? CurrentSession => _session;

    public const string UnreachableMessage =
        "Your account cannot be reached right now. The calculators still work; please try again later.";

    /// <summary>What to tell the user when <see cref="GetValidAccessTokenAsync"/> returned null.</summary>
    public string NoTokenMessage => _session == null
        ? "You are signed out. Sign in and try again."
        : UnreachableMessage;

    /// <summary>
    /// Returns a usable access token, refreshing first if it is at or near expiry. Null
    /// means signed out OR that the account service cannot be reached; the session is kept
    /// in the second case and <see cref="NoTokenMessage"/> tells the two apart. This is what
    /// data services (e.g. cloud save) call before every authenticated request.
    /// </summary>
    public async Task<string?> GetValidAccessTokenAsync()
    {
        if (_session == null) return null;

        if (_session.IsNearExpiry) await RefreshAsync();

        return _session is { IsExpired: false } ? _session.AccessToken : null;
    }

    // ============ SESSION LOAD / PERSIST ============

    /// <summary>
    /// Loads the session from localStorage, refreshing the token if it has expired. Safe to
    /// call repeatedly. The session returned may still be expired: that means the account
    /// service could not be reached, not that the user is signed out.
    /// </summary>
    public async Task<UserSession?> InitializeAsync()
    {
        var stored = await ReadStoredSessionAsync();
        if (stored == null) return null;

        SetSession(stored);

        // A stored-but-expired token is common (tab closed for an hour); refresh silently.
        if (stored.IsExpired) await RefreshAsync();

        return _session;
    }

    private async Task<UserSession?> ReadStoredSessionAsync()
    {
        var raw = await _js.InvokeAsync<string?>("mekanikaAuth.get", SessionStorageKey);
        if (string.IsNullOrEmpty(raw)) return null;

        try { return JsonSerializer.Deserialize<UserSession>(raw); }
        catch (JsonException) { return null; }
    }

    private async Task PersistSessionAsync(UserSession session)
    {
        await _js.InvokeVoidAsync("mekanikaAuth.set", SessionStorageKey,
            JsonSerializer.Serialize(session));

        var recovered = _unreachable;
        _unreachable = false;
        SetSession(session, recovered);
    }

    private async Task ClearSessionAsync()
    {
        await _js.InvokeVoidAsync("mekanikaAuth.remove", SessionStorageKey);
        _unreachable = false;
        SetSession(null);
    }

    private void SetSession(UserSession? session, bool announce = false)
    {
        announce |= _session?.UserId != session?.UserId;
        _session = session;
        if (announce) AuthStateChanged?.Invoke();
    }

    // ============ SIGN IN ============

    /// <summary>
    /// Redirects the browser into Google's consent flow. Google returns to
    /// {origin}/auth/callback, where <see cref="CompleteFromCallbackAsync"/> finishes.
    /// Returns an error message if the account service is down: the redirect would leave the
    /// visitor on the browser's own "site cannot be reached" page.
    /// </summary>
    public async Task<string?> SignInWithGoogleAsync()
    {
        try
        {
            if (!await _js.InvokeAsync<bool>("mekanikaAuth.isReachable", $"{_config.AuthUrl}/health"))
                return UnreachableMessage;
        }
        catch (JSException)
        {
            // an old cached auth.js without the check: go ahead as before
        }

        var redirectTo = Uri.EscapeDataString($"{Origin()}/auth/callback");
        var url = $"{_config.AuthUrl}/authorize?provider=google&redirect_to={redirectTo}";
        _navigation.NavigateTo(url, forceLoad: true);
        return null;
    }

    /// <summary>
    /// Sends a magic-link / OTP email. The link lands on {origin}/auth/callback with
    /// the session in the fragment. Returns (ok, error) so the page can show a message.
    /// </summary>
    public async Task<(bool ok, string? error)> SendMagicLinkAsync(string email)
    {
        // GoTrue takes the post-click destination as the `redirect_to` query param,
        // not a body field — putting it in the body would silently fall back to the
        // project's Site URL.
        var redirectTo = Uri.EscapeDataString($"{Origin()}/auth/callback");
        var request = new HttpRequestMessage(HttpMethod.Post, $"{_config.AuthUrl}/otp?redirect_to={redirectTo}");
        AddApiKey(request);
        request.Content = JsonContent.Create(new
        {
            email,
            create_user = true
        });

        try
        {
            var response = await _http.SendAsync(request);
            if (response.IsSuccessStatusCode) return (true, null);

            var body = await response.Content.ReadAsStringAsync();
            return (false, ExtractError(body) ?? $"Request failed ({(int)response.StatusCode}).");
        }
        catch (Exception)
        {
            return (false, UnreachableMessage);
        }
    }

    /// <summary>
    /// Consumes the tokens Supabase left in the URL fragment after a redirect, loads
    /// the user, and persists the session. Returns (ok, error).
    /// </summary>
    public async Task<(bool ok, string? error)> CompleteFromCallbackAsync()
    {
        var hash = await _js.InvokeAsync<Dictionary<string, string>>("mekanikaAuth.readHashParams");
        await _js.InvokeVoidAsync("mekanikaAuth.clearHash");

        if (hash.TryGetValue("error_description", out var errDesc))
            return (false, Uri.UnescapeDataString(errDesc));
        if (hash.TryGetValue("error", out var err))
            return (false, Uri.UnescapeDataString(err));

        if (!hash.TryGetValue("access_token", out var accessToken) ||
            !hash.TryGetValue("refresh_token", out var refreshToken))
            return (false, "No session was returned. The link may have expired.");

        long expiresAt = hash.TryGetValue("expires_at", out var eaRaw) && long.TryParse(eaRaw, out var ea)
            ? ea
            : DateTimeOffset.UtcNow.ToUnixTimeSeconds()
              + (hash.TryGetValue("expires_in", out var eiRaw) && long.TryParse(eiRaw, out var ei) ? ei : 3600);

        var user = await FetchUserAsync(accessToken);
        if (user == null) return (false, "Could not read the user profile.");

        await PersistSessionAsync(new UserSession
        {
            AccessToken = accessToken,
            RefreshToken = refreshToken,
            ExpiresAt = expiresAt,
            UserId = user.Value.id,
            Email = user.Value.email
        });

        return (true, null);
    }

    // ============ REFRESH / SIGN OUT / DELETE ============

    /// <summary>
    /// Exchanges the refresh token for a new access token. Only a refusal by the server ends
    /// the session. No answer (offline, timeout, a paused Supabase project, a 5xx) keeps it:
    /// clearing on those signed people out for a dropped connection. Callers that arrive while
    /// a refresh is running share it.
    /// </summary>
    public Task<bool> RefreshAsync()
        => _refresh is { IsCompleted: false } ? _refresh : _refresh = RefreshCoreAsync();

    private async Task<bool> RefreshCoreAsync()
    {
        if (_session == null) return false;

        // Another tab may have refreshed already, which replaces the refresh token this tab
        // holds. Its session is the current one.
        if (await AdoptStoredSessionAsync()) return true;

        var used = _session;
        var request = new HttpRequestMessage(HttpMethod.Post, $"{_config.AuthUrl}/token?grant_type=refresh_token");
        AddApiKey(request);
        request.Content = JsonContent.Create(new { refresh_token = used.RefreshToken });

        UserSession fresh;
        try
        {
            var response = await _http.SendAsync(request);

            if ((int)response.StatusCode is 400 or 401 or 403)
            {
                if (await AdoptStoredSessionAsync()) return true;
                await ClearSessionAsync();
                return false;
            }

            response.EnsureSuccessStatusCode();
            fresh = ReadSession(await response.Content.ReadAsStringAsync(), used);
        }
        catch (Exception)
        {
            _unreachable = true;
            return false;
        }

        // Signed out while the answer was on its way: do not bring the session back.
        if (_session == null) return false;

        await PersistSessionAsync(fresh);
        return true;
    }

    /// <summary>Takes over the stored session if it is newer than ours and still good.</summary>
    private async Task<bool> AdoptStoredSessionAsync()
    {
        var stored = await ReadStoredSessionAsync();
        if (stored == null || stored.IsNearExpiry || stored.RefreshToken == _session?.RefreshToken)
            return false;

        SetSession(stored);
        return true;
    }

    private static UserSession ReadSession(string json, UserSession previous)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        var session = new UserSession
        {
            AccessToken = root.GetProperty("access_token").GetString() ?? "",
            RefreshToken = root.GetProperty("refresh_token").GetString() ?? "",
            ExpiresAt = root.TryGetProperty("expires_at", out var ea)
                ? ea.GetInt64()
                : DateTimeOffset.UtcNow.ToUnixTimeSeconds()
                  + (root.TryGetProperty("expires_in", out var ei) ? ei.GetInt64() : 3600),
            UserId = previous.UserId,
            Email = previous.Email
        };

        if (root.TryGetProperty("user", out var user))
        {
            session.UserId = user.GetProperty("id").GetString() ?? session.UserId;
            session.Email = user.GetProperty("email").GetString() ?? session.Email;
        }

        return session;
    }

    public async Task SignOutAsync()
    {
        // An expired token cannot revoke the session on the server, so it is refreshed first.
        var token = await GetValidAccessTokenAsync();
        if (token != null)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, $"{_config.AuthUrl}/logout");
            AddApiKey(request);
            request.Headers.Add("Authorization", $"Bearer {token}");
            try { await _http.SendAsync(request); }
            catch { /* clear locally regardless of the server response */ }
        }

        await ClearSessionAsync();
    }

    /// <summary>
    /// Deletes the account and all its data via the delete_current_user() RPC. On
    /// success the session is cleared. Returns (ok, error).
    /// </summary>
    public async Task<(bool ok, string? error)> DeleteAccountAsync()
    {
        var token = await GetValidAccessTokenAsync();
        if (token == null) return (false, NoTokenMessage);

        var request = new HttpRequestMessage(HttpMethod.Post, $"{_config.RestUrl}/rpc/delete_current_user");
        AddApiKey(request);
        request.Headers.Add("Authorization", $"Bearer {token}");
        request.Content = JsonContent.Create(new { });

        try
        {
            var response = await _http.SendAsync(request);
            if (!response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadAsStringAsync();
                return (false, ExtractError(body) ?? $"Deletion failed ({(int)response.StatusCode}).");
            }

            await ClearSessionAsync();
            return (true, null);
        }
        catch (Exception)
        {
            return (false, UnreachableMessage);
        }
    }

    // ============ HELPERS ============

    private async Task<(string id, string email)?> FetchUserAsync(string accessToken)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, $"{_config.AuthUrl}/user");
        AddApiKey(request);
        request.Headers.Add("Authorization", $"Bearer {accessToken}");

        try
        {
            var response = await _http.SendAsync(request);
            if (!response.IsSuccessStatusCode) return null;

            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var root = doc.RootElement;
            return (
                root.GetProperty("id").GetString() ?? "",
                root.TryGetProperty("email", out var e) ? e.GetString() ?? "" : ""
            );
        }
        catch
        {
            return null;
        }
    }

    private void AddApiKey(HttpRequestMessage request)
        => request.Headers.Add("apikey", _config.PublishableKey);

    private string Origin()
    {
        // BaseUri always ends with '/'; the callback route must not double it.
        var baseUri = _navigation.BaseUri.TrimEnd('/');
        return baseUri;
    }

    private static string? ExtractError(string body)
    {
        if (string.IsNullOrWhiteSpace(body)) return null;
        try
        {
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            foreach (var key in new[] { "error_description", "msg", "message", "error" })
            {
                if (root.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String)
                    return v.GetString();
            }
        }
        catch (JsonException) { /* not JSON — fall through */ }
        return null;
    }
}
