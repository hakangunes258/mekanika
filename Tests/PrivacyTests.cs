using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using MechanicalCalculatorWeb.Services;
using Xunit;

namespace Mekanika.Tests;

/// <summary>
/// The privacy page promises that nothing is collected before the visitor accepts and that
/// inputs and results are never part of it. Both promises were broken for months without
/// anything on the site looking wrong (Dec 2026), so they are checked here.
/// </summary>
public class PrivacyTests
{
    private static string Root([CallerFilePath] string thisFile = "")
        => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(thisFile)!, ".."));

    [Fact]
    public void The_page_loads_no_tracker_of_its_own()
    {
        var html = File.ReadAllText(Path.Combine(Root(), "wwwroot", "index.html"));

        Assert.DoesNotMatch(new Regex("googletagmanager|googlesyndication|doubleclick"), html);
        Assert.Contains("js/consent.js", html);
    }

    [Fact]
    public void An_event_can_carry_only_names()
    {
        // Numbers and dictionaries are how inputs got out. The feedback rating (1-5) is the
        // one number that is not an engineering value.
        var offenders = typeof(AnalyticsService).GetMethods()
            .Where(m => m.Name.StartsWith("Track") && m.Name != nameof(AnalyticsService.TrackFeedbackSubmitted))
            .SelectMany(m => m.GetParameters().Select(p => (m.Name, p)))
            .Where(x => x.p.ParameterType != typeof(string) && x.p.ParameterType != typeof(bool)
                        || x.p.Name!.Contains("message", StringComparison.OrdinalIgnoreCase))
            .Select(x => $"{x.Name}({x.p.Name})");

        Assert.Empty(offenders);
    }
}
