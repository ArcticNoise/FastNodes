using System.Globalization;
using System.Runtime.CompilerServices;
using FastNodes.Core;
using FastNodes.Demo;
using Xunit;

namespace FastNodes.Core.Tests;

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
