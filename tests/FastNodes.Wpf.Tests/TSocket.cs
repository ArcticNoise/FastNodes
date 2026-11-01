using System.Windows.Media.Imaging;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using Xunit;

namespace FastNodes.Wpf.Tests
{
    // Consumer-style view models with no library base class.
    public sealed class TSocket
    {
        public TSocket(string name) { Name = name; }
        public string Name { get; }
    }
}
