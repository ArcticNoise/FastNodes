using System.Windows;
using FastNodes.Core;

namespace FastNodes.Playground
{
    /// <summary><see cref="RerouteGeometry"/> as WPF values for the pin's DataTemplate (x:Static), so XAML has no copies of its numbers.</summary>
    public static class RerouteLook
    {
        public static double Width => RerouteGeometry.Width;

        public static double Height => RerouteGeometry.Height;

        public static double SocketSize => RerouteGeometry.SocketSize;

        public static Thickness SocketStroke => new Thickness(RerouteGeometry.SocketStroke);

        public static CornerRadius BodyCorner => new CornerRadius(RerouteGeometry.BodyCorner);

        public static Thickness BodyStroke => new Thickness(RerouteGeometry.BodyStroke);

        public static Thickness BodyMargin => new Thickness(RerouteGeometry.BodyInsetX, RerouteGeometry.BodyInsetY, RerouteGeometry.BodyInsetX, RerouteGeometry.BodyInsetY);

        /// <summary>Pulls a socket half its size out past the pin edge, so its centre sits on the edge.</summary>
        public static Thickness InputSocketMargin => new Thickness(-RerouteGeometry.SocketSize / 2, 0, 0, 0);

        public static Thickness OutputSocketMargin => new Thickness(0, 0, -RerouteGeometry.SocketSize / 2, 0);
    }
}
