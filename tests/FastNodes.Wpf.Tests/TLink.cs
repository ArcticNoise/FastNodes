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
    public sealed class TLink
    {
        public TLink(TSocket from, TSocket to) { From = from; To = to; }
        public TSocket From { get; }
        public TSocket To { get; }
    }
}
