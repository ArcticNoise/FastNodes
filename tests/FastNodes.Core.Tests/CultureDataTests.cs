using System.Globalization;
using System.Runtime.CompilerServices;
using FastNodes.Core;
using FastNodes.Demo;
using Xunit;

namespace FastNodes.Core.Tests;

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
