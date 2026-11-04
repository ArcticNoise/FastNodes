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
        public void Default_major_lines_are_brighter_than_minor_lines() => TEditor.Run(f =>
        {
            var e = new NodeGraphView();
            // V asked for darker majors (#3A3E48 over #2A2D34 minors): about 17 luma apart, still visibly brighter.
            Assert.True(Luma(e.GridMajorBrush) > Luma(e.GridBrush) + 10);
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
