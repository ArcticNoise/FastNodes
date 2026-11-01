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
