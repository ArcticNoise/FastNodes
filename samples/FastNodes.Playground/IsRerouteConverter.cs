using System;
using System.Globalization;
using System.Windows.Data;

namespace FastNodes.Playground
{
    /// <summary>True for a <see cref="RerouteNode"/>: the container style drops its chrome for pins.</summary>
    public sealed class IsRerouteConverter : IValueConverter
    {
        public static readonly IsRerouteConverter Instance = new IsRerouteConverter();

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is RerouteNode;

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
    }
}
