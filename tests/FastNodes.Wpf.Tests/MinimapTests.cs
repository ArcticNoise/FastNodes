using System.Windows;
using Xunit;

namespace FastNodes.Wpf.Tests
{
    public class MinimapTests
    {
        private static NodeGraphMinimap Attach(TEditor f)
        {
            var m = new NodeGraphMinimap { Target = f.Editor };
            m.Measure(new Size(200, 100));
            m.Arrange(new Rect(0, 0, 200, 100));
            return m;
        }

        [Fact]
        public void Clicking_the_minimap_centers_the_editor_on_that_world_point() => TEditor.Run(f =>
        {
            var m = Attach(f);
            var area = m.WorldArea;
            Assert.Equal(f.Editor.ContentBounds, area);
            // The minimap's extent joins the graph with the visible view, so its centre is not the graph's centre.
            var center = m.MinimapToWorld(new Point(100, 50))!.Value;

            Assert.True(m.PanTo(new Point(100, 50)));
            f.Settle();
            var v = f.Editor.VisibleWorld;
            Assert.Equal(center.X, v.X + v.Width / 2, 3);
            Assert.Equal(center.Y, v.Y + v.Height / 2, 3);
        });

        [Fact]
        public void Node_boxes_rebuild_on_move_but_not_on_pan() => TEditor.Run(f =>
        {
            var m = Attach(f);
            _ = m.WorldArea;
            int built = m.Rebuilds;
            f.Editor.CenterOnPoint(new Point(0, 0));
            f.Settle();
            _ = m.WorldArea;
            Assert.Equal(built, m.Rebuilds);
            m.Refresh();
            _ = m.WorldArea;
            Assert.Equal(built + 1, m.Rebuilds);
        });

        [Fact]
        public void A_burst_of_adds_and_removes_rebuilds_once_without_Refresh() => TEditor.Run(f =>
        {
            var m = Attach(f);
            _ = m.WorldArea;
            int built = m.Rebuilds;
            for (int i = 0; i < 20; i++)
            {
                f.Nodes.Add(new TNode { Position = new Point(1000 + i * 10, 900) });
            }
            f.Nodes.RemoveAt(0);
            f.Settle();
            var area = m.WorldArea;
            Assert.Equal(built + 1, m.Rebuilds);
            Assert.Equal(f.Editor.ContentBounds, area);
            Assert.True(area.Bottom > 900);
        });

        [Fact]
        public void A_templated_node_shows_once_its_container_has_a_size() => TEditor.Run(f =>
        {
            // A node without a drawn layout (a Playground subgraph) joins the graph with a zero size; its container
            // measures it later. The minimap must not keep the zero-size box from before that.
            var drawer = new TPartDrawer();
            f.Editor.NodeDrawer = drawer;
            var template = new DataTemplate();
            var box = new FrameworkElementFactory(typeof(System.Windows.Controls.Border));
            box.SetValue(FrameworkElement.WidthProperty, 150.0);
            box.SetValue(FrameworkElement.HeightProperty, 80.0);
            template.VisualTree = box;
            f.Editor.ItemTemplate = template;
            f.Settle();
            var m = Attach(f);
            var live = new TNode { Position = new Point(700, 300) };
            drawer.Live.Add(live);

            f.Nodes.Add(live);
            _ = m.WorldArea; // the minimap renders before the container is measured
            f.Settle();

            var measured = f.Editor.GetNodeBounds(live)!.Value;
            Assert.True(measured.Width >= 150 && measured.Height >= 80);
            Assert.Equal(f.Editor.ContentBounds, m.WorldArea);
            Assert.Equal(measured.Bottom, m.WorldArea.Bottom, 3);
        });

        [Fact]
        public void Swapping_the_items_source_maps_the_new_level() => TEditor.Run(f =>
        {
            // A Playground subgraph enter or exit swaps the editor's ItemsSource.
            var m = Attach(f);
            var outer = m.WorldArea;
            var inner = new System.Collections.ObjectModel.ObservableCollection<TNode> { new TNode { Position = new Point(5000, 4000) } };

            f.Editor.ItemsSource = inner;
            f.Settle();
            Assert.Equal(new Point(5000, 4000), f.Editor.ContentBounds!.Value.TopLeft);
            Assert.Equal(f.Editor.ContentBounds, m.WorldArea);

            f.Editor.ItemsSource = f.Nodes;
            f.Settle();
            Assert.Equal(outer, m.WorldArea);
        });

        [Fact]
        public void Without_a_target_nothing_is_mapped() => TEditor.Run(_ =>
        {
            Assert.Null(new NodeGraphMinimap().MinimapToWorld(new Point(1, 1)));
        });
    }
}
