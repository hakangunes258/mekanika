using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Xunit;

namespace Mekanika.Tests;

/// <summary>
/// ModuleIcon draws nothing and reports nothing when it is asked for a name it does not know. The
/// extension spring's page header stood without an icon that way. This reads the sources and checks
/// that every name in use has a drawing, or an alias that leads to one.
/// </summary>
public class IconTests
{
    private static readonly Regex Use = new(@"<ModuleIcon\s+Type=""(?<type>.*?)""\s+(?:Size|Style|CustomStyle)=", RegexOptions.Compiled | RegexOptions.Singleline);
    private static readonly Regex Literal = new(@"""([a-z][a-z0-9&-]*)""", RegexOptions.Compiled);

    private static string Root([CallerFilePath] string thisFile = "")
        => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(thisFile)!, ".."));

    private static string Source(string path) => File.ReadAllText(Path.Combine(Root(), path));

    private static HashSet<string> Drawings()
        => Regex.Matches(Source("Shared/ModuleIcon.razor"), @"^\s*\[""([^""]+)""\] = @""", RegexOptions.Multiline)
            .Select(m => m.Groups[1].Value).ToHashSet();

    private static Dictionary<string, string> Aliases()
        => Regex.Matches(Source("Shared/ModuleIcon.razor"), @"^\s*""([^""]+)""\s*=> ""([^""]+)"",", RegexOptions.Multiline)
            .Where(m => !m.Groups[2].Value.StartsWith("icon-"))
            .ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value);

    /// <summary>Every (file, icon name) the site asks for.</summary>
    private static List<(string File, string Name)> Uses()
    {
        var uses = new List<(string, string)>();
        foreach (var folder in new[] { "Pages", "Shared" })
        foreach (var path in Directory.GetFiles(Path.Combine(Root(), folder), "*.razor"))
        {
            var file = Path.GetFileName(path);
            var text = File.ReadAllText(path);

            foreach (Match use in Use.Matches(text))
            {
                var type = use.Groups["type"].Value;
                if (!type.StartsWith('@'))
                    uses.Add((file, type));
                else if (type.StartsWith("@("))                                         // @(condition ? "one" : "other")
                    uses.AddRange(Literal.Matches(type[type.IndexOf('?')..]).Select(m => (file, m.Groups[1].Value)));
                else if (Regex.Match(text, $@"string {Regex.Escape(type[1..])} =>(.*?);", RegexOptions.Singleline) is { Success: true } property)
                    uses.AddRange(Literal.Matches(property.Groups[1].Value).Select(m => (file, m.Groups[1].Value)));
            }

            uses.AddRange(Regex.Matches(text, @"<DialogButton[^>]*?\bIcon=""([^""@]+)""").Select(m => (file, m.Groups[1].Value)));
        }

        var menu = Source("Shared/NavMenu.razor");
        uses.AddRange(Regex.Matches(menu, @"new\(""[^""]+"",\s*""[^""]+"",\s*""([^""]+)""\)").Select(m => ("NavMenu entry", m.Groups[1].Value)));
        uses.AddRange(Regex.Matches(menu, @"new\(""[^""]+"",\s*""([^""]+)"",\s*new NavEntry").Select(m => ("NavMenu category", m.Groups[1].Value)));
        return uses;
    }

    [Fact]
    public void Every_icon_in_use_has_a_drawing()
    {
        var drawings = Drawings();
        var aliases = Aliases();

        var missing = Uses().Where(u => !drawings.Contains(aliases.GetValueOrDefault(u.Name, u.Name)))
            .Select(u => $"{u.File}: {u.Name}").Distinct();
        Assert.Empty(missing);
    }

    [Fact]
    public void Every_alias_leads_to_a_drawing()
        => Assert.Empty(Aliases().Values.Except(Drawings()));

    /// <summary>The scan itself: a changed markup style must not leave it reading nothing.</summary>
    [Fact]
    public void The_scan_sees_the_whole_site()
    {
        var uses = Uses();
        Assert.True(Drawings().Count > 50, "drawings");
        Assert.True(uses.Count > 200, $"uses: {uses.Count}");
        Assert.True(uses.Count(u => u.File == "NavMenu entry") >= 18, "menu entries");
        Assert.Equal(8, uses.Count(u => u.File == "NavMenu category"));
        Assert.Contains(uses, u => u is { File: "GearPair.razor", Name: "internal-gear" });
        Assert.Contains(uses, u => u is { File: "ORing.razor", Name: "check" });
    }
}
