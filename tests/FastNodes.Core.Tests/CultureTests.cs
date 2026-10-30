using System.Globalization;
using System.Runtime.CompilerServices;
using FastNodes.Core;
using FastNodes.Demo;
using Xunit;

namespace FastNodes.Core.Tests;

/// <summary>
/// Runs this whole test assembly under ru-RU, a comma-decimal culture, on every machine.
/// A culture-sensitive format anywhere a test looks at text then fails here first, not on a user's PC.
/// </summary>
internal static class CommaDecimalCultureForAllTests
{
    public const string Name = "ru-RU";

    [ModuleInitializer]
    internal static void Apply()
    {
        var c = CultureInfo.GetCultureInfo(Name);
        CultureInfo.DefaultThreadCurrentCulture = c;
        CultureInfo.DefaultThreadCurrentUICulture = c;
        CultureInfo.CurrentCulture = c;
        CultureInfo.CurrentUICulture = c;
    }
}

/// <summary>Sets the current culture for one block and restores it.</summary>
internal sealed class CultureScope : IDisposable
{
    private readonly CultureInfo _culture, _ui;

    public CultureScope(string name)
    {
        _culture = CultureInfo.CurrentCulture;
        _ui = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(name);
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(name);
    }

    public void Dispose()
    {
        CultureInfo.CurrentCulture = _culture;
        CultureInfo.CurrentUICulture = _ui;
    }
}

public class CultureDataTests
{
    // If the runtime has no ICU data (InvariantGlobalization or a missing libicu), every culture
    // behaves like the invariant one and the culture tests below would pass without testing anything.
    // These fail loudly in that case.
    [Theory]
    [InlineData("ru-RU", ",")]
    [InlineData("de-DE", ",")]
    [InlineData("fr-FR", ",")]
    [InlineData("en-US", ".")]
    public void Real_culture_data_is_loaded(string name, string decimalSeparator)
    {
        Assert.Equal(decimalSeparator, CultureInfo.GetCultureInfo(name).NumberFormat.NumberDecimalSeparator);
        Assert.Equal("1,5", 1.5.ToString(CultureInfo.GetCultureInfo("de-DE")));
    }

    [Fact]
    public void Tests_run_under_a_comma_decimal_culture()
    {
        Assert.Equal(CommaDecimalCultureForAllTests.Name, CultureInfo.CurrentCulture.Name);
        Assert.Equal(",", CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator);
    }

    [Fact]
    public void Swedish_minus_sign_differs_from_ascii()
    {
        // sv-SE writes negative numbers with U+2212, which breaks naive parsers. Used by the tests below.
        Assert.NotEqual("-1", (-1).ToString(CultureInfo.GetCultureInfo("sv-SE")));
    }
}

/// <summary>Every text the library or the verification run produces must read the same in every culture.</summary>
public class CultureInvariantTextTests
{
    public static TheoryData<string> Cultures => new() { "ru-RU", "de-DE", "fr-FR", "sv-SE", "ar-SA", "en-US" };

    private static FrameTimeStats Stats()
    {
        var s = new FrameTimeStats(100);
        for (int i = 1; i <= 100; i++) s.Add(i + 0.25);
        return s;
    }

    private static string Invariant(Func<string> f)
    {
        using (new CultureScope(""))
            return f();
    }

    private static void SameInEveryCulture(string culture, Func<string> f)
    {
        string expected = Invariant(f);
        using (new CultureScope(culture))
            Assert.Equal(expected, f());
    }

    [Theory, MemberData(nameof(Cultures))]
    public void FrameTimeStats_summary(string culture)
    {
        SameInEveryCulture(culture, () => Stats().ToString());
        using (new CultureScope(culture))
            Assert.Contains("mean=50.75ms p50=50.25 p95=95.25", Stats().ToString(), StringComparison.Ordinal);
    }

    [Theory, MemberData(nameof(Cultures))]
    public void Geometry_ids_and_viewport(string culture)
    {
        SameInEveryCulture(culture, () => new Vec(-1.5, 2.25).ToString());
        SameInEveryCulture(culture, () => new Box(-1.5, 2.25, 10.125, 3).ToString());
        SameInEveryCulture(culture, () => new Viewport(1.25, new Vec(-3.5, 4)).ToString());
        SameInEveryCulture(culture, () => new NodeId(-7).ToString() + new SocketId(3) + new ConnectionId(12));
        using (new CultureScope(culture))
            Assert.Equal("(-1.5, 2.25)", new Vec(-1.5, 2.25).ToString());
    }

    [Theory, MemberData(nameof(Cultures))]
    public void Perf_csv_rows_parse_back_with_the_invariant_culture(string culture)
    {
        using (new CultureScope(culture))
        {
            var stats = Stats();
            string row = ScenarioReport.PerfRow(ScenarioReport.Preset(1000, 10000), true, "idle", stats, stats, 1234, 56, 789);
            string timing = ScenarioReport.TimingRow("100/1000", false, "load_first_frame", 1, 12.5, 300);
            int columns = ScenarioReport.CsvHeader.Split(',').Length;

            string[] f = row.Split(',');
            Assert.Equal(columns, f.Length);
            Assert.Equal("1000/10000", f[0]);
            Assert.Equal(50.75, double.Parse(f[4], NumberStyles.Float, CultureInfo.InvariantCulture), 9);
            Assert.Equal(95.25, double.Parse(f[6], NumberStyles.Float, CultureInfo.InvariantCulture), 9);
            Assert.Equal("1234", f[12]);

            string[] t = timing.Split(',');
            Assert.Equal(columns, t.Length);
            Assert.Equal("12.500", t[4]);
        }
        SameInEveryCulture(culture, () => ScenarioReport.PerfRow("p", false, "x", Stats(), Stats(), -1, 2, 3));
    }

    [Theory, MemberData(nameof(Cultures))]
    public void Scenario_log_lines(string culture)
    {
        SameInEveryCulture(culture, () => ScenarioReport.PerfLine("100/1000", true, "pan", Stats(), Stats(), 10, 20));
        double z = 1.5, drift = -0.25;
        SameInEveryCulture(culture, () => ScenarioReport.Line($"wheel zooms (zoom {z:F2}, drift {drift:F2} DIP, n={-3})"));
        using (new CultureScope(culture))
            Assert.Equal("zoom 1.50 drift -0.25", ScenarioReport.Line($"zoom {z:F2} drift {drift:F2}"));
    }
}
