using System.Windows.Media;
using Xunit;

namespace FastNodes.Wpf.Tests
{
    public class GridColorTests
    {
        private static double Luma(Brush? b)
        {
            var c = Assert.IsType<SolidColorBrush>(b).Color;
            return (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) * c.A / 255;
        }

        [Fact]
        public void Default_major_lines_are_clearly_brighter_than_minor_lines() => TEditor.Run(f =>
        {
            var e = new NodeGraphView();
            Assert.True(Luma(e.GridMajorBrush) > Luma(e.GridBrush) + 30);
        });

        [Fact]
        public void Major_brush_stays_settable_and_nullable() => TEditor.Run(f =>
        {
            var e = new NodeGraphView { GridMajorBrush = Brushes.Red };
            Assert.Same(Brushes.Red, e.GridMajorBrush);
            e.GridMajorBrush = null;
            Assert.Null(e.GridMajorBrush);
        });
    }
}
