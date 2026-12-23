using Microsoft.JSInterop;

namespace MechanicalCalculatorWeb.Services;

/// <summary>What the document head says about one page. A null Url marks a page that search engines should skip.</summary>
public sealed record SeoHead(string Title, string Heading, string Description, string Keywords, string? Url);

/// <summary>
/// The head tags of every page, worked out from its address alone. Shared/PageHead.razor in the
/// layout applies them, so no page sets its own: when each page did, the pages that forgot kept the
/// previous page's canonical, and the ones that remembered pointed it at an address that redirects.
///
/// tools/generate-static-pages.mjs writes the same tags into the HTML files. Tests/SeoTests.cs
/// keeps the two in step.
/// </summary>
public class SeoService
{
    public const string Origin = "https://mekanika.org";

    /// <summary>The same words as wwwroot/index.html.</summary>
    public static readonly SeoHead Home = new(
        "Mekanika - Free Engineering Calculations | DIN & ISO Standards",
        "Mekanika - Free Engineering Calculations | DIN & ISO Standards",
        "Professional mechanical engineering calculations online. Interference fit (DIN 7190), taper fit, parallel key (DIN 6885), bearing life (ISO 281), compression spring (EN 13906) calculators. Free, accurate, and easy to use.",
        "engineering calculator, mechanical engineering, interference fit, press fit, shrink fit, DIN 7190, taper fit, parallel key, DIN 6885, bearing life, ISO 281, compression spring, EN 13906, online calculator, free engineering tools",
        Origin + "/");

    private readonly IJSRuntime _js;
    private readonly ModuleMetadataService _modules;

    public SeoService(IJSRuntime js, ModuleMetadataService modules)
    {
        _js = js;
        _modules = modules;
    }

    public static string TitleOf(ModuleInfo module) => module.Name + module.Category switch
    {
        "Information" => " | Mekanika",
        "Reference" => " - Free Engineering Reference | Mekanika",
        _ => " - Free Online Tool | Mekanika"
    };

    /// <param name="path">The path of the address, with or without a trailing slash.</param>
    public SeoHead For(string path)
    {
        path = path.TrimEnd('/').ToLowerInvariant();
        if (path == "") return Home;
        if (path == "/spring") path = "/compression-spring"; // the old address of the same page

        // Sign-in, account and unknown addresses have no entry; the first two set their own title.
        var module = _modules.FindByRoute(path);
        return module == null
            ? Home with { Title = "Page Not Found - Mekanika", Heading = "Mekanika", Url = null }
            // The slash is part of the address: GitHub Pages redirects the form without it.
            : new SeoHead(TitleOf(module), module.Name, module.Description, module.Keywords, $"{Origin}{module.Route}/");
    }

    public async Task ApplyAsync(SeoHead head)
    {
        try
        {
            await _js.InvokeVoidAsync("mekanikaSetPageHead", head);
        }
        catch
        {
            // An old cached seo.js must not break the page.
        }
    }
}
