using System.Net.Http.Json;
using System.Text.Json;
using MechanicalCalculatorWeb.Models;

namespace MechanicalCalculatorWeb.Services;

/// <summary>
/// The signed-in user's own additions to the built-in reference libraries, over
/// Supabase PostgREST. Every request carries the user's access token; Row Level
/// Security scopes all reads and writes to that user, so there is no user filter in
/// the queries here — the database enforces it.
///
/// <see cref="RefreshAsync"/> pushes the loaded items into the static providers
/// (<see cref="MaterialService"/>, <see cref="BearingService"/> and
/// <see cref="GearMaterial"/>), so every calculator sees the merged list
/// through the accessor it already uses. It runs once at startup — before the first
/// render — and again whenever the auth state changes, which keeps every consumer
/// synchronous. Signed out, it clears the custom items rather than leaving another
/// user's entries in the dropdowns.
/// </summary>
public class CustomLibraryService
{
    /// <summary>
    /// Pinned to BOTH ends of the `data` round-trip, because the two defaults do not
    /// agree: JsonContent.Create writes with JsonSerializerDefaults.Web (camelCase),
    /// while JsonElement.Deserialize&lt;T&gt;() with no options matches property names
    /// case-SENSITIVELY against PascalCase. Nothing errors — every property just
    /// silently reads back as its default. That shipped once: standards came back
    /// blank and every number came back 0. Do not let the two ends drift again.
    /// </summary>
    private static readonly JsonSerializerOptions LibraryJson = new(JsonSerializerDefaults.Web);

    private readonly HttpClient _http;
    private readonly SupabaseConfig _config;
    private readonly SupabaseAuthService _auth;

    /// <summary>Whose entries the static providers hold now. Null when they hold none.</summary>
    private string? _loadedFor;

    public CustomLibraryService(HttpClient http, SupabaseConfig config, SupabaseAuthService auth)
    {
        _http = http;
        _config = config;
        _auth = auth;
    }

    /// <summary>Raised after the custom items change, so an open page can re-render.</summary>
    public event Action? Changed;

    /// <summary>
    /// Reloads every library from the server and republishes it. Safe to call at any
    /// time; signed out it just clears. If the entries cannot be read, the ones already
    /// loaded for this same user stay: pages hold a material by its position in the list,
    /// so emptying it under an open form would change the calculation. Another user's
    /// entries are always cleared.
    /// </summary>
    public async Task RefreshAsync()
    {
        var items = await ListAsync();
        var userId = _auth.CurrentSession?.UserId;
        if (items == null && userId != null && userId == _loadedFor) return;

        _loadedFor = items == null ? null : userId;
        items ??= new();

        var materials = items.Where(i => i.Kind == LibraryItem.KindMaterial);
        MaterialService.SetCustomMaterials(materials.Select(ToMaterial).Where(m => m != null)!);

        var bearings = items.Where(i => i.Kind == LibraryItem.KindBearing).ToList();
        BearingService.SetCustomBearings(
            bearings.Where(i => TypeOf(i) is BearingService.TypeDeepGroove or BearingService.TypeCylindrical)
                    .Select(i => To<Bearing>(i, (b, id) => { b.CustomId = id; b.Designation = i.Name; }))
                    .Where(b => b != null)!,
            bearings.Where(i => TypeOf(i) == BearingService.TypeTapered)
                    .Select(i => To<TaperedBearing>(i, (b, id) => { b.CustomId = id; b.Designation = i.Name; }))
                    .Where(b => b != null)!,
            bearings.Where(i => TypeOf(i) == BearingService.TypeAngular)
                    .Select(i => To<AngularContactBearing>(i, (b, id) => { b.CustomId = id; b.Designation = i.Name; }))
                    .Where(b => b != null)!);

        var gearMaterials = items.Where(i => i.Kind == LibraryItem.KindGearMaterial);
        GearMaterial.SetCustomGearMaterials(
            gearMaterials.Select(ToGearMaterial).Where(m => m != null)!);

        Changed?.Invoke();
    }

    // ============ MATERIALS ============

    /// <summary>
    /// Creates or updates one custom material and republishes the merged library.
    /// A non-null <see cref="Material.CustomId"/> means update. Returns (ok, error).
    /// </summary>
    public async Task<(bool ok, string? error)> SaveMaterialAsync(Material material)
    {
        var name = material.Name.Trim();
        if (string.IsNullOrEmpty(name))
            return (false, "Give the material a name.");

        if (MaterialService.IsBuiltInName(name))
            return (false, $"“{name}” is already a built-in material. Choose another name.");

        material.Name = name;
        material.Standard = material.Standard.Trim();

        var result = material.CustomId == null
            ? await InsertAsync(LibraryItem.KindMaterial, name, material)
            : await UpdateAsync(material.CustomId, name, material);

        if (result.ok) await RefreshAsync();
        return result;
    }

    /// <summary>Deletes one custom material and republishes the merged library.</summary>
    public async Task<(bool ok, string? error)> DeleteMaterialAsync(string id)
    {
        var result = await DeleteAsync(id);
        if (result.ok) await RefreshAsync();
        return result;
    }

    private static Material? ToMaterial(LibraryItem item)
        => To<Material>(item, (m, id) => { m.CustomId = id; m.Name = item.Name; });

    // ============ GEAR MATERIALS ============

    /// <summary>
    /// Creates or updates one custom gear grade and republishes the merged library.
    /// A non-null <see cref="GearMaterial.CustomId"/> means update.
    /// </summary>
    public async Task<(bool ok, string? error)> SaveGearMaterialAsync(GearMaterial material)
    {
        var name = material.Name.Trim();
        var heat = material.HeatTreatment.Trim();

        if (string.IsNullOrEmpty(name))
            return (false, "Give the gear material a name.");
        if (string.IsNullOrEmpty(heat))
            return (false, "Give the gear material a heat treatment.");

        material.Name = name;
        material.HeatTreatment = heat;

        // The key is the "name - heat treatment" pair, not the name alone: C45 legitimately
        // appears twice among the built-ins with different treatments, and every stored
        // reference (share links, saved calculations) resolves by the pair.
        var label = material.Label;
        if (GearMaterial.IsBuiltInLabel(label))
            return (false, $"“{label}” is already a built-in gear material. Change the name or the heat treatment.");

        if (material.SurfaceHardnessIso <= 0)
            return (false, "Give a surface hardness — the allowable stresses are derived from it.");

        var result = material.CustomId == null
            ? await InsertAsync(LibraryItem.KindGearMaterial, label, material)
            : await UpdateAsync(material.CustomId, label, material);

        if (result.ok) await RefreshAsync();
        return result;
    }

    /// <summary>Deletes one custom gear grade and republishes the merged library.</summary>
    public async Task<(bool ok, string? error)> DeleteGearMaterialAsync(string id)
    {
        var result = await DeleteAsync(id);
        if (result.ok) await RefreshAsync();
        return result;
    }

    /// <summary>
    /// The `name` column holds the "Name - HeatTreatment" label, so it is split back apart
    /// on the way in. A row saved before the label convention, or one with no separator,
    /// keeps whatever the jsonb carried rather than losing its heat treatment.
    /// </summary>
    private static GearMaterial? ToGearMaterial(LibraryItem item)
        => To<GearMaterial>(item, (m, id) =>
        {
            m.CustomId = id;

            int split = item.Name.LastIndexOf(" - ", StringComparison.Ordinal);
            if (split > 0)
            {
                m.Name = item.Name[..split];
                m.HeatTreatment = item.Name[(split + 3)..];
            }
            else if (!string.IsNullOrWhiteSpace(item.Name))
            {
                m.Name = item.Name;
            }
        });

    // ============ BEARINGS ============

    /// <summary>
    /// Creates or updates one custom bearing and republishes the merged library.
    /// A non-null <see cref="CustomBearingDraft.CustomId"/> means update.
    /// </summary>
    public async Task<(bool ok, string? error)> SaveBearingAsync(CustomBearingDraft draft)
    {
        var designation = draft.Designation.Trim();
        if (string.IsNullOrEmpty(designation))
            return (false, "Give the bearing a designation.");

        if (BearingService.IsBuiltInDesignation(designation))
            return (false, $"“{designation}” is already in the catalogue. Choose another designation.");

        draft.Designation = designation;

        var result = draft.CustomId == null
            ? await InsertAsync(LibraryItem.KindBearing, designation, draft.ToPayload())
            : await UpdateAsync(draft.CustomId, designation, draft.ToPayload());

        if (result.ok) await RefreshAsync();
        return result;
    }

    /// <summary>Deletes one custom bearing and republishes the merged library.</summary>
    public async Task<(bool ok, string? error)> DeleteBearingAsync(string id)
    {
        var result = await DeleteAsync(id);
        if (result.ok) await RefreshAsync();
        return result;
    }

    /// <summary>
    /// The stored payload's own `type` field decides which model a bearing row maps
    /// to. Rows written before a type existed, or with an unknown one, fall back to
    /// deep groove rather than disappearing silently.
    /// </summary>
    private static string TypeOf(LibraryItem item)
    {
        if (item.Data.ValueKind == JsonValueKind.Object &&
            item.Data.TryGetProperty("type", out var t) &&
            t.ValueKind == JsonValueKind.String)
        {
            var value = t.GetString();
            if (!string.IsNullOrEmpty(value)) return value;
        }
        return BearingService.TypeDeepGroove;
    }

    /// <summary>
    /// Deserializes a row's `data` and stamps the row identity onto it. The
    /// <paramref name="stamp"/> callback is where the id and the authoritative `name`
    /// column are applied — the column, not the copy inside the jsonb, is what the
    /// unique index and every stored reference agree on.
    /// </summary>
    private static T? To<T>(LibraryItem item, Action<T, string> stamp) where T : class
    {
        try
        {
            var value = item.Data.Deserialize<T>(LibraryJson);
            if (value == null) return null;
            stamp(value, item.Id);
            return value;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // ============ GENERIC CRUD (one table, kind-tagged) ============

    /// <summary>Every entry the user has, of all kinds, in one request. Null if it failed.</summary>
    private async Task<List<LibraryItem>?> ListAsync()
    {
        var token = await _auth.GetValidAccessTokenAsync();
        if (token == null) return null;

        var url = $"{_config.RestUrl}/library_items" +
                  "?select=id,kind,name,data,created_at,updated_at" +
                  "&order=name.asc";

        var request = new HttpRequestMessage(HttpMethod.Get, url);
        AddAuth(request, token);

        try
        {
            var response = await _http.SendAsync(request);
            if (!response.IsSuccessStatusCode) return null;

            return await response.Content.ReadFromJsonAsync<List<LibraryItem>>(LibraryJson);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// user_id is sent explicitly to satisfy the RLS insert check (auth.uid() =
    /// user_id); the check is what makes it un-spoofable.
    /// </summary>
    private async Task<(bool ok, string? error)> InsertAsync(string kind, string name, object data)
    {
        var token = await _auth.GetValidAccessTokenAsync();
        var userId = _auth.CurrentSession?.UserId;
        if (token == null || string.IsNullOrEmpty(userId))
            return (false, _auth.NoTokenMessage);

        var request = new HttpRequestMessage(HttpMethod.Post, $"{_config.RestUrl}/library_items");
        AddAuth(request, token);
        request.Headers.Add("Prefer", "return=minimal");
        request.Content = JsonContent.Create(new
        {
            user_id = userId,
            kind,
            name,
            data
        }, options: LibraryJson);

        return await SendAsync(request, "Could not save");
    }

    private async Task<(bool ok, string? error)> UpdateAsync(string id, string name, object data)
    {
        var token = await _auth.GetValidAccessTokenAsync();
        if (token == null) return (false, _auth.NoTokenMessage);

        var request = new HttpRequestMessage(HttpMethod.Patch,
            $"{_config.RestUrl}/library_items?id=eq.{Uri.EscapeDataString(id)}");
        AddAuth(request, token);
        request.Headers.Add("Prefer", "return=minimal");
        request.Content = JsonContent.Create(new { name, data }, options: LibraryJson);

        return await SendAsync(request, "Could not save");
    }

    private async Task<(bool ok, string? error)> DeleteAsync(string id)
    {
        var token = await _auth.GetValidAccessTokenAsync();
        if (token == null) return (false, _auth.NoTokenMessage);

        var request = new HttpRequestMessage(HttpMethod.Delete,
            $"{_config.RestUrl}/library_items?id=eq.{Uri.EscapeDataString(id)}");
        AddAuth(request, token);

        return await SendAsync(request, "Could not delete");
    }

    private async Task<(bool ok, string? error)> SendAsync(HttpRequestMessage request, string failureVerb)
    {
        try
        {
            var response = await _http.SendAsync(request);
            if (response.IsSuccessStatusCode) return (true, null);

            var body = await response.Content.ReadAsStringAsync();

            // 23505 = unique violation, i.e. the user already has an item by this name.
            if (body.Contains("23505", StringComparison.Ordinal))
                return (false, "You already have an entry with this name.");

            // A rejected token surfaces as PostgREST's own JWT complaint, which means
            // nothing to the user. Say what they can actually do about it.
            if (response.StatusCode is System.Net.HttpStatusCode.Unauthorized
                                    or System.Net.HttpStatusCode.Forbidden)
                return (false, "Your session has expired. Sign in again and retry.");

            return (false, ExtractError(body) ?? $"{failureVerb} ({(int)response.StatusCode}).");
        }
        catch (Exception)
        {
            return (false, SupabaseAuthService.UnreachableMessage);
        }
    }

    private void AddAuth(HttpRequestMessage request, string token)
    {
        request.Headers.Add("apikey", _config.PublishableKey);
        request.Headers.Add("Authorization", $"Bearer {token}");
    }

    private static string? ExtractError(string body)
    {
        if (string.IsNullOrWhiteSpace(body)) return null;
        try
        {
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            foreach (var key in new[] { "message", "error_description", "error", "hint" })
            {
                if (root.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String)
                    return v.GetString();
            }
        }
        catch (JsonException) { }
        return null;
    }
}
