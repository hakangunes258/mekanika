using System.Net;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using MechanicalCalculatorWeb.Services;
using Xunit;

namespace Mekanika.Tests;

/// <summary>
/// The head tags exist twice: in the static HTML a crawler reads and in the running app. For
/// months the app replaced a correct canonical with an address that redirects, and no page
/// looked wrong. These tests keep the two sides the same.
/// </summary>
public class SeoTests
{
    private static readonly SeoService Seo = new(null!, new ModuleMetadataService());

    private static string Read(params string[] path) => File.ReadAllText(Path.Combine(Root(), Path.Combine(path)));

    private static string Root([CallerFilePath] string thisFile = "")
        => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(thisFile)!, ".."));

    [Fact]
    public void Every_sitemap_address_is_its_own_canonical()
    {
        var addresses = Regex.Matches(Read("wwwroot", "sitemap.xml"), @"<loc>\s*(\S+?)\s*</loc>")
            .Select(m => m.Groups[1].Value).ToList();

        Assert.NotEmpty(addresses);
        Assert.All(addresses, a =>
        {
            var path = new Uri(a).AbsolutePath;
            Assert.Equal(a, Seo.For(path).Url);
            Assert.Equal(a, Seo.For(path.TrimEnd('/')).Url); // the form the app runs on
        });
    }

    [Theory]
    [InlineData("/login")]
    [InlineData("/account")]
    [InlineData("/my-calculations")]
    [InlineData("/auth/callback")]
    [InlineData("/no-such-page")]
    public void Pages_that_are_not_public_are_not_offered(string path) => Assert.Null(Seo.For(path).Url);

    [Fact]
    public void The_old_spring_address_points_at_the_current_one()
        => Assert.Equal("https://mekanika.org/compression-spring/", Seo.For("/spring").Url);

    [Fact]
    public void The_home_page_says_the_same_as_its_html_file()
    {
        var html = Read("wwwroot", "index.html");
        string Tag(string pattern) => WebUtility.HtmlDecode(Regex.Match(html, pattern).Groups[1].Value);
        string Meta(string attribute, string name) => Tag($"<meta {attribute}=\"{name}\" content=\"([^\"]*)\"");
        var home = Seo.For("/");

        Assert.Equal(home.Title, Tag("<title>([^<]*)</title>"));
        Assert.Equal(home.Title, Meta("name", "title"));
        Assert.Equal(home.Description, Meta("name", "description"));
        Assert.Equal(home.Keywords, Meta("name", "keywords"));
        Assert.Equal(home.Url, Tag("<link rel=\"canonical\" href=\"([^\"]*)\""));
        foreach (var network in new[] { "og", "twitter" })
        {
            Assert.Equal(home.Heading, Meta("property", network + ":title"));
            Assert.Equal(home.Description, Meta("property", network + ":description"));
            Assert.Equal(home.Url, Meta("property", network + ":url"));
        }
    }

    [Theory]
    [InlineData("Information")]
    [InlineData("Reference")]
    [InlineData("Springs")]
    public void The_page_generator_ends_titles_the_same_way(string category)
    {
        var ending = SeoService.TitleOf(new ModuleInfo { Name = "", Category = category });
        Assert.Contains($"'{ending}'", Read("tools", "generate-static-pages.mjs"));
    }

    [Fact]
    public void No_page_claims_a_rating_or_sets_its_own_tags()
    {
        var pages = Directory.GetFiles(Path.Combine(Root(), "Pages"), "*.razor");
        Assert.All(pages, p => Assert.DoesNotMatch(new Regex("aggregateRating|ratingValue|SeoService"), File.ReadAllText(p)));
        Assert.DoesNotMatch(new Regex("aggregateRating|ratingValue"), Read("tools", "generate-static-pages.mjs"));
    }

    [Fact]
    public void The_about_page_lists_every_calculator()
    {
        var about = File.ReadAllText(Path.Combine(Root(), "Pages", "About.razor"));

        Assert.Equal(new ModuleMetadataService().CalculatorCount, Regex.Matches(about, "class=\"module-row\"").Count);
    }
}
