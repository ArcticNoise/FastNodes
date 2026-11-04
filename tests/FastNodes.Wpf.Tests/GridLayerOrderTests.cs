using System.Windows;
using System.Windows.Media;
using FastNodes.Core;
using Xunit;

namespace FastNodes.Wpf.Tests
{
    public class GridLayerOrderTests
    {
        /// <summary>The connection layer: the five-slot DrawingLayer whose bottom slot holds the grid.</summary>
        private static DrawingLayer Layer(DependencyObject root)
        {
            var stack = new Stack<DependencyObject>();
            stack.Push(root);
            while (stack.Count > 0)
            {
                var d = stack.Pop();
                if (d is DrawingLayer l && VisualTreeHelper.GetChildrenCount(l) == 5 && Drawn(l, 0))
                {
                    return l;
                }
                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++)
                {
                    stack.Push(VisualTreeHelper.GetChild(d, i));
                }
            }
            throw new Xunit.Sdk.XunitException("no connection layer with a grid");
        }

        private static bool Drawn(DrawingLayer l, int z)
        {
            var host = (ContainerVisual)VisualTreeHelper.GetChild(l, z);
            return host.Children.Count > 0 && host.Children[0] is DrawingVisual v && v.Drawing != null && v.Drawing.Children.Count > 0;
        }

        [Theory]
        [InlineData(EGridStyle.Lines)]
        [InlineData(EGridStyle.Dots)]
        public void The_grid_is_the_bottom_layer_and_groups_draw_over_it(EGridStyle style) => TEditor.Run(f =>
        {
            var e = f.Editor;
            e.GridSpacing = 16;
            e.GridStyle = style;
            e.GroupDrawer = new TGroupDrawer();
            e.GroupsSource = new[] { new object() };
            f.Settle();
            var layer = Layer(e);
            // z 0: the grid alone; z 1: the groups; wires above. Before the fix the groups sat in their own element under the
            // whole connection layer, so the grid (in that layer) drew over their translucent fill.
            Assert.True(Drawn(layer, 0));
            Assert.True(Drawn(layer, 1));
            foreach (DependencyObject sibling in LogicalOrVisualSiblings(layer))
            {
                Assert.False(sibling is DrawingLayer other && other != layer && Drawn(other, 0) && VisualTreeHelper.GetChildrenCount(other) == 1);
            }
        });

        private static IEnumerable<DependencyObject> LogicalOrVisualSiblings(DependencyObject d)
        {
            var parent = VisualTreeHelper.GetParent(d);
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                yield return VisualTreeHelper.GetChild(parent, i);
            }
        }
    }
}
