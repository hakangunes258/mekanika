using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Xunit;

namespace Mekanika.Tests;

/// <summary>
/// The drawings on the input forms point at fields by id. An id comes from a label's text, so
/// renaming a label breaks the link without an error: the field is then no longer marked in the drawing.
/// </summary>
public class DrawingTests
{
    private static string Pages([CallerFilePath] string thisFile = "")
        => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(thisFile)!, "..", "Pages"));

    [Fact]
    public void Every_field_named_by_a_drawing_is_on_its_page()
    {
        var links = 0;
        foreach (var path in Directory.GetFiles(Pages(), "*.razor"))
        {
            var text = File.ReadAllText(path);
            foreach (Match drawing in Regex.Matches(text, @"<\w+Drawing\s.*?/>", RegexOptions.Singleline))
            foreach (Match field in Regex.Matches(drawing.Value, @"\b\w*Field=""((?:@\([^)]*\))|[^""]*)"""))
            {
                var value = field.Groups[1].Value;
                var ids = value.StartsWith('@')      // @(condition ? "one" : "other")
                    ? Regex.Matches(value[value.IndexOf('?')..], @"""([^""]+)""").Select(m => m.Groups[1].Value)
                    : new[] { value };
                foreach (var id in ids)
                {
                    links++;
                    Assert.True(text.Contains($" id=\"{id}\""), $"{Path.GetFileName(path)}: no field \"{id}\"");
                }
            }
        }
        Assert.True(links >= 9, $"only {links} links read");
    }
}
