using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Xunit;

namespace Mekanika.Tests;

/// <summary>
/// The calculators drifted apart because each page restyled the shared parts in its own style
/// block: three field heights, four hint styles, a teal PDF button on eleven pages and a white one
/// on the rest. Those parts are styled in app.css and modern-icons.css only, and this keeps it so.
/// </summary>
public class LayoutTests
{
    private static readonly string[] Shared =
        { "form-grid", "card-wide", "input-group", "field-note", "card-intro", "card-note", "card-subhead", "material-info", "btn-info", "btn-outline", "alert", "form-group" };

    private static IEnumerable<(string Name, string Text)> Calculators([CallerFilePath] string thisFile = "")
        => Directory.GetFiles(Path.GetFullPath(Path.Combine(Path.GetDirectoryName(thisFile)!, "..", "Pages")), "*.razor")
            .Select(p => (Path.GetFileName(p), File.ReadAllText(p)))
            .Where(p => p.Item2.Contains("id=\"results-content\""));

    [Fact]
    public void No_calculator_restyles_a_shared_part()
    {
        var pages = Calculators().ToList();
        Assert.True(pages.Count >= 17, $"{pages.Count} calculators read");

        var own = from page in pages
                  from name in Shared
                  where Regex.IsMatch(page.Text, $@"^\s*\.{name}(?::[\w-]+)?\s*(?:,|\{{)", RegexOptions.Multiline)
                  select $"{page.Name}: .{name}";
        Assert.Empty(own);
    }

    [Fact]
    public void No_hint_is_styled_by_hand()
        => Assert.Empty(Calculators().Where(p => p.Text.Contains("<small style=")).Select(p => p.Name));

    /// <summary>An alert is an icon and one block of text beside it. Loose text falls into columns.</summary>
    [Fact]
    public void Every_alert_keeps_its_text_in_one_block()
    {
        var loose = from page in Calculators()
                    from Match alert in Regex.Matches(page.Text, @"<div class=""alert(?:@\((?:[^()]|\([^()]*\))*\)|[^>])*>\s*(?:<ModuleIcon[^>]*/>\s*)?(?<next>\S.{0,40})", RegexOptions.Singleline)
                    where !Regex.IsMatch(alert.Groups["next"].Value, @"^<(?:div|span)\b")
                    select $"{page.Name}: {alert.Groups["next"].Value}";
        Assert.Empty(loose);
    }
}
