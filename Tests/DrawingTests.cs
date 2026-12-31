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

    /// <summary>
    /// Most drawings belong to one page and name its fields themselves. Fields that come from a list or from
    /// a helper have no id in the source; the browser tests check those on the running page.
    /// </summary>
    [Fact]
    public void Every_field_named_inside_a_drawing_is_on_a_page_that_shows_it()
    {
        var pages = Directory.GetFiles(Pages(), "*.razor").ToDictionary(p => Path.GetFileNameWithoutExtension(p), File.ReadAllText);
        string[] madeByHelper = ["MomentOfInertia", "ORing", "Shaft", "ToleranceStackUp"];
        var links = 0;
        foreach (var path in Directory.GetFiles(Path.Combine(Pages(), "..", "Shared"), "*Drawing.razor"))
        {
            var name = Path.GetFileNameWithoutExtension(path);
            if (name == "InputDrawing") continue;
            var users = pages.Where(p => Regex.IsMatch(p.Value, $@"<{name}\s")).ToList();
            Assert.True(users.Count > 0, $"no page shows {name}");
            if (users.Any(u => madeByHelper.Contains(u.Key))) continue;
            foreach (Match field in Regex.Matches(File.ReadAllText(path), @"\b(?:Field|data-field)=""([a-z][\w -]*)"""))
            foreach (var id in field.Groups[1].Value.Split(' '))
            {
                links++;
                Assert.True(users.Any(u => u.Value.Contains($" id=\"{id}\"", StringComparison.OrdinalIgnoreCase) || u.Value.Contains(Regex.Replace(id, @"-\d-", "-{index + 1}-") + "\")\"")), $"{name}: no field \"{id}\" on {string.Join(", ", users.Select(u => u.Key))}");
            }
        }
        Assert.True(links >= 60, $"only {links} links read");
    }

    [Fact]
    public void Hatch_and_clip_ids_are_used_by_one_drawing_only()
    {
        var ids = Directory.GetFiles(Path.Combine(Pages(), "..", "Shared"), "*Drawing.razor")
            .SelectMany(p => Regex.Matches(File.ReadAllText(p), @"<(?:HatchPattern Id|pattern id|clipPath id)=""([\w-]+)""").Select(m => m.Groups[1].Value)).ToList();
        Assert.Empty(ids.GroupBy(i => i).Where(g => g.Count() > 1).Select(g => g.Key));
    }
}
