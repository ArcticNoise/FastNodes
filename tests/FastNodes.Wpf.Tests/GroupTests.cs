using System.Reflection;
using System.Windows;
using FastNodes.Core;
using Xunit;

namespace FastNodes.Wpf.Tests
{
    public class GroupTests
    {
        [Fact]
        public void Dragging_a_frame_header_drags_the_nodes_inside_and_reports_the_offset() => TEditor.Run(f =>
        {
            var e = f.Editor;
            var drawer = new TGroupDrawer();
            var group = new object();
            e.GroupDrawer = drawer;
            e.GroupsSource = new[] { group };
            f.Settle();
            Assert.Equal(2, e.GetGroupNodes(group).Count);
            Assert.Same(group, e.GroupHeaderAt(new Point(10, 10)));
            Assert.Null(e.GroupHeaderAt(new Point(10, 100)));
            GroupMovedEventArgs? moved = null;
            e.GroupMoved += (_, a) => { moved = a; drawer.Bounds.Offset(a.Offset); e.InvalidateGroups(); };

            var press = f.Screen(10, 10);
            bool began = (bool)typeof(NodeGraphView).GetMethod("TryPressGroup", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(e, new object[] { new Point(press.X, press.Y), EPointerButton.Left })!;
            Assert.True(began);
            f.Ctl.PointerMove(press + new Vec(25, 10));
            Assert.Equal(new Rect(25, 10, 400, 300), drawer.LastDrawn);
            f.Ctl.PointerUp(press + new Vec(50, 20), EPointerButton.Left);

            Assert.Equal(new Vector(50, 20), moved!.Offset);
            Assert.Equal(new Point(90, 60), f.Nodes[0].Position);
            Assert.Equal(new Point(290, 60), f.Nodes[1].Position);
            Assert.Equal(new Point(440, 40), f.Nodes[2].Position);
            Assert.Equal(new Rect(50, 20, 400, 300), drawer.LastDrawn);
        });

        [Fact]
        public void No_group_drawer_leaves_the_tree_untouched() => TEditor.Run(f =>
        {
            Assert.Equal(0, f.Editor.Diagnostics.GroupDraws);
            Assert.Null(f.Editor.GroupHeaderAt(new Point(10, 10)));
        });

        [Fact]
        public void An_empty_frame_drags_on_its_own_and_reports_the_offset() => TEditor.Run(f =>
        {
            var e = f.Editor;
            var drawer = new TGroupDrawer { Bounds = new Rect(600, 200, 150, 100) };
            var group = new object();
            e.GroupDrawer = drawer;
            e.GroupsSource = new[] { group };
            f.Settle();
            Assert.Empty(e.GetGroupNodes(group));
            GroupMovedEventArgs? moved = null;
            e.GroupMoved += (_, a) => moved = a;

            var press = f.Screen(610, 210);
            bool began = (bool)typeof(NodeGraphView).GetMethod("TryPressGroup", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(e, new object[] { new Point(press.X, press.Y), EPointerButton.Left })!;
            Assert.True(began);
            f.Ctl.PointerMove(f.Screen(630, 220));
            Assert.Equal(new Rect(620, 210, 150, 100), drawer.LastDrawn);
            f.Ctl.PointerUp(f.Screen(640, 250), EPointerButton.Left);

            Assert.Equal(new Vector(30, 40), moved!.Offset);
            Assert.Equal(EInteractionMode.Idle, f.Ctl.Mode);
            Assert.Equal(new Point(40, 40), f.Nodes[0].Position);
        });

        [Fact]
        public void Escape_cancels_an_empty_frame_drag_without_GroupMoved() => TEditor.Run(f =>
        {
            var e = f.Editor;
            var drawer = new TGroupDrawer { Bounds = new Rect(600, 200, 150, 100) };
            e.GroupDrawer = drawer;
            e.GroupsSource = new[] { new object() };
            f.Settle();
            bool raised = false;
            e.GroupMoved += (_, _) => raised = true;
            var press = f.Screen(610, 210);
            typeof(NodeGraphView).GetMethod("TryPressGroup", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(e, new object[] { new Point(press.X, press.Y), EPointerButton.Left });
            f.Ctl.PointerMove(f.Screen(650, 260));
            Assert.True(f.Ctl.Cancel());
            Assert.False(raised);
            Assert.Equal(new Rect(600, 200, 150, 100), drawer.LastDrawn);
        });
    }
}
