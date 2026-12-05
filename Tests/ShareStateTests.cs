using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Xunit;

namespace Mekanika.Tests;

/// <summary>
/// The share state of every calculator is written by BuildShareState and read back by
/// ApplyShareState, and the two live a few hundred lines apart in a Razor page that no unit
/// test can render. A key that is read but never written looks like a working field in the
/// source and silently restores the recipient's own default: that is how gear-pair's
/// micropitting load stage and direct lambda_GFP were lost (Nov 2026 gear report, D-01).
///
/// This reads the page sources rather than running them, because the defect is a missing
/// line, and a missing line is exactly what a source scan can see.
/// </summary>
public class ShareStateTests
{
    private static readonly Regex Written = new(@"\.Set\(""([A-Za-z0-9_]+)""", RegexOptions.Compiled);
    private static readonly Regex Read = new(@"state\.Get[A-Za-z]*\(""([A-Za-z0-9_]+)""", RegexOptions.Compiled);

    private static string PagesDirectory([CallerFilePath] string thisFile = "")
        => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(thisFile)!, "..", "Pages"));

    public static IEnumerable<object[]> PagesWithShareState()
    {
        foreach (var path in Directory.GetFiles(PagesDirectory(), "*.razor"))
        {
            var text = File.ReadAllText(path);
            if (Read.IsMatch(text))
                yield return new object[] { Path.GetFileName(path) };
        }
    }

    [Theory]
    [MemberData(nameof(PagesWithShareState))]
    public void Every_key_the_page_restores_is_also_written(string page)
    {
        var text = File.ReadAllText(Path.Combine(PagesDirectory(), page));
        var written = Written.Matches(text).Select(m => m.Groups[1].Value).ToHashSet();
        var read = Read.Matches(text).Select(m => m.Groups[1].Value).ToHashSet();

        Assert.Empty(read.Except(written).OrderBy(k => k));
    }

    [Fact]
    public void The_scan_finds_the_calculators()
    {
        // Guards the test above against passing vacuously after a move or a rename.
        Assert.True(PagesWithShareState().Count() >= 13);
    }
}
