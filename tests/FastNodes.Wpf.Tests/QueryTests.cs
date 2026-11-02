using System.Windows;
using System.Windows.Controls;
using FastNodes.Core;
using Xunit;

namespace FastNodes.Wpf.Tests
{
    public class QueryTests
    {
        [Fact]
        public void HitTest_names_the_node_socket_connection_or_canvas_items() => TEditor.Run(f =>
        {
            var link = new TLink(f.Nodes[0].Outputs[0], f.Nodes[1].Inputs[0]);
            f.Links.Add(link);
            f.Settle();
            var e = f.Editor;

            var node = e.HitTest(e.WorldToScreen(new Point(90, 70)));
            Assert.Equal(EHitKind.Node, node.Kind);
            Assert.Same(f.Nodes[0], node.Node);
            Assert.Equal(90, node.World.X, 6);

            var sock = e.HitTest(e.WorldToScreen(new Point(40 + TNodeDrawer.OutCenter.X, 40 + TNodeDrawer.OutCenter.Y)));
            Assert.Equal(EHitKind.Socket, sock.Kind);
            Assert.Same(f.Nodes[0].Outputs[0], sock.Socket);
            Assert.Same(f.Nodes[0], sock.Node);

            var conn = e.HitTest(e.WorldToScreen(new Point(200, 40 + TNodeDrawer.OutCenter.Y)));
            Assert.Equal(EHitKind.Connection, conn.Kind);
            Assert.Same(link, conn.Connection);

            var none = e.HitTest(e.WorldToScreen(new Point(300, 300)));
            Assert.Equal(EHitKind.None, none.Kind);
            Assert.Null(none.Node);
        });

        [Fact]
        public void NodesIn_returns_the_items_a_world_rect_touches() => TEditor.Run(f =>
        {
            var hits = f.Editor.NodesIn(new Rect(0, 0, 260, 100));
            Assert.Equal(2, hits.Count);
            Assert.Contains(f.Nodes[0], hits);
            Assert.Contains(f.Nodes[1], hits);
            Assert.Empty(f.Editor.NodesIn(new Rect(0, 500, 100, 100)));
        });

        [Fact]
        public void CenterOn_and_FitToSelection_move_the_viewport_to_the_nodes() => TEditor.Run(f =>
        {
            var e = f.Editor;
            Assert.True(e.CenterOn(f.Nodes[2]));
            var b = e.GetNodeBounds(f.Nodes[2])!.Value;
            var c = e.WorldToScreen(new Point(b.X + b.Width / 2, b.Y + b.Height / 2));
            Assert.Equal(e.ActualWidth / 2, c.X, 3);
            Assert.Equal(e.ActualHeight / 2, c.Y, 3);
            Assert.False(e.CenterOn(new object()));

            Assert.False(e.FitToSelection());
            f.Ctl.SetSelected(f.Ctl.HitTest(f.Screen(90, 70)).Node, true);
            double before = e.Zoom;
            Assert.True(e.FitToSelection(10));
            Assert.True(e.Zoom > before);
            var tl = e.WorldToScreen(new Point(40, 40));
            Assert.True(tl.X >= 0 && tl.Y >= 0);
            var br = e.WorldToScreen(new Point(40 + b.Width, 40 + b.Height));
            Assert.True(br.X <= e.ActualWidth + 0.5 && br.Y <= e.ActualHeight + 0.5);
        });

        [Fact]
        public void A_right_click_raises_ContextRequested_and_opens_the_matching_menu() => TEditor.Run(f =>
        {
            var e = f.Editor;
            ContextRequestedEventArgs? got = null;
            bool handle = true;
            e.ContextRequested += (_, a) =>
            {
                got = a;
                a.Handled = handle;
            };
            var menu = new ContextMenu();
            menu.Items.Add(new MenuItem { Header = "x" });
            e.NodeContextMenu = menu;
            var p = f.Screen(290, 70);

            f.Ctl.PointerDown(p, EPointerButton.Right, EInputModifiers.None);
            f.Ctl.PointerUp(p, EPointerButton.Right);
            Assert.Equal(EHitKind.Node, got!.Hit.Kind);
            Assert.Same(f.Nodes[1], got.Hit.Node);
            Assert.True(f.Nodes[1].IsSelected);
            Assert.Equal(new Point(290, 70), e.LastContextWorldPoint);
            Assert.False(menu.IsOpen);

            handle = false;
            f.Ctl.PointerDown(p, EPointerButton.Right, EInputModifiers.None);
            f.Ctl.PointerUp(p, EPointerButton.Right);
            Assert.True(menu.IsOpen);
            Assert.Same(f.Nodes[1], menu.DataContext);
            menu.IsOpen = false;
        });
    }
}
