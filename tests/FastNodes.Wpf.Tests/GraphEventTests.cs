using System.Collections;
using System.Collections.ObjectModel;
using System.Windows;
using FastNodes.Core;
using Xunit;

namespace FastNodes.Wpf.Tests
{
    public class GraphEventTests
    {
        [Fact]
        public void Item_adds_removes_and_resets_raise_node_and_connection_events() => TEditor.Run(f =>
        {
            var log = new List<string>();
            f.Editor.NodeAdded += (_, e) => log.Add(f.Nodes.IndexOf((TNode)e.Item) == 3 ? "+n3" : "+n?");
            f.Editor.NodeRemoved += (_, e) => log.Add("-n");
            f.Editor.ConnectionAdded += (_, e) => log.Add("+c");
            f.Editor.ConnectionRemoved += (_, e) => log.Add("-c");

            f.Nodes.Add(new TNode());
            f.Links.Add(new TLink(f.Nodes[0].Outputs[0], f.Nodes[1].Inputs[0]));
            f.Links.RemoveAt(0);
            f.Nodes.RemoveAt(3);
            Assert.Equal(new[] { "+n3", "+c", "-c", "-n" }, log);

            log.Clear();
            f.Nodes.Clear();
            Assert.Equal(new[] { "-n", "-n", "-n" }, log);

            log.Clear();
            f.Editor.ConnectionsSource = new ObservableCollection<TLink> { new TLink(new TSocket("a"), new TSocket("b")) };
            Assert.Equal(new[] { "+c" }, log);
        });

        [Fact]
        public void A_drop_raises_one_start_one_move_and_one_undo_batch() => TEditor.Run(f =>
        {
            var sink = new TUndoSink();
            f.Editor.UndoSink = sink;
            int starts = 0;
            NodeDragEventArgs? moved = null, completed = null;
            f.Editor.DragStarted += (_, e) => starts++;
            f.Editor.NodesMoved += (_, e) => moved = e;
            f.Editor.DragCompleted += (_, e) => completed = e;

            var c = f.Ctl;
            var p = f.Screen(90, 70);
            c.PointerDown(p, EPointerButton.Left, EInputModifiers.None);
            c.PointerMove(p + new Vec(10, 0));
            c.PointerMove(p + new Vec(30, 20));
            Assert.Equal(new[] { "begin Move" }, sink.Log);
            c.PointerUp(p + new Vec(30, 20), EPointerButton.Left);

            Assert.Equal(1, starts);
            Assert.Same(moved, completed);
            Assert.False(moved!.Cancelled);
            Assert.Same(f.Nodes[0], Assert.Single(moved.Items));
            Assert.Equal(new Point(40, 40), moved.From[0]);
            Assert.Equal(new Point(70, 60), moved.To[0]);
            Assert.Equal(new Point(70, 60), f.Nodes[0].Position);
            Assert.Equal(new[] { "begin Move", "end" }, sink.Log);
        });

        [Fact]
        public void A_cancelled_drag_completes_without_a_move() => TEditor.Run(f =>
        {
            var sink = new TUndoSink();
            f.Editor.UndoSink = sink;
            int moves = 0;
            NodeDragEventArgs? completed = null;
            f.Editor.NodesMoved += (_, e) => moves++;
            f.Editor.DragCompleted += (_, e) => completed = e;

            var c = f.Ctl;
            var p = f.Screen(90, 70);
            c.PointerDown(p, EPointerButton.Left, EInputModifiers.None);
            c.PointerMove(p + new Vec(50, 50));
            Assert.True(f.Key(System.Windows.Input.Key.Escape));

            Assert.Equal(0, moves);
            Assert.True(completed!.Cancelled);
            Assert.Equal(new Point(40, 40), completed.To[0]);
            Assert.Equal(new Point(40, 40), f.Nodes[0].Position);
            Assert.Equal(new[] { "begin Move", "end" }, sink.Log);
        });

        [Fact]
        public void Delete_runs_the_disconnects_and_the_node_delete_in_one_batch() => TEditor.Run(f =>
        {
            var sink = new TUndoSink();
            f.Editor.UndoSink = sink;
            f.Links.Add(new TLink(f.Nodes[0].Outputs[0], f.Nodes[1].Inputs[0]));
            f.Editor.DisconnectCommand = new TCommand(o => f.Links.Remove((TLink)o!));
            f.Editor.DeleteNodesCommand = new TCommand(o =>
            {
                foreach (var n in ((IList)o!).Cast<TNode>().ToList())
                {
                    f.Nodes.Remove(n);
                }
            });
            f.Settle();
            f.Editor.SelectAll();
            f.Ctl.SetSelected(new ConnectionId(0), true);

            Assert.True(f.Key(System.Windows.Input.Key.Delete));
            Assert.Empty(f.Nodes);
            Assert.Empty(f.Links);
            Assert.Equal(new[] { "begin Delete", "end" }, sink.Log);

            sink.Log.Clear();
            Assert.False(f.Key(System.Windows.Input.Key.Delete));
            Assert.Empty(sink.Log);
        });

        [Fact]
        public void Selection_and_viewport_changes_are_reported() => TEditor.Run(f =>
        {
            int sel = 0, vp = 0;
            f.Editor.SelectionChanged += (_, e) => sel++;
            f.Editor.ViewportChanged += (_, e) => vp++;

            f.Editor.SelectAll();
            Assert.Equal(1, sel);
            Assert.Equal(3, f.Editor.GetSelectedItems().Count);
            Assert.Empty(f.Editor.GetSelectedConnections());
            f.Editor.ClearSelection();
            Assert.Equal(2, sel);
            Assert.Empty(f.Editor.GetSelectedItems());

            f.Editor.Zoom = 2;
            Assert.True(vp >= 1);
        });
    }
}
