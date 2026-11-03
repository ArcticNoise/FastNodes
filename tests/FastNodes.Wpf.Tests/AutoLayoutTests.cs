using System.Windows;
using Xunit;

namespace FastNodes.Wpf.Tests
{
    public class AutoLayoutTests
    {
        [Fact]
        public void Lays_out_along_the_links_in_one_undo_batch() => TEditor.Run(f =>
        {
            var e = f.Editor;
            // 2 -> 1 -> 0, the reverse of the starting order
            f.Links.Add(new TLink(f.Nodes[2].Outputs[0], f.Nodes[1].Inputs[0]));
            f.Links.Add(new TLink(f.Nodes[1].Outputs[0], f.Nodes[0].Inputs[0]));
            f.Settle();
            var sink = new TUndoSink();
            e.UndoSink = sink;
            int moved = 0;
            e.NodesMoved += (_, a) => moved = a.Items.Count;

            NodeGraphCommands.AutoLayout.Execute(null, e);
            f.Settle();

            Assert.True(f.Nodes[2].Position.X < f.Nodes[1].Position.X);
            Assert.True(f.Nodes[1].Position.X < f.Nodes[0].Position.X);
            Assert.Equal(40, f.Nodes[2].Position.X);
            Assert.Equal(new[] { "begin Layout", "end" }, sink.Log);
            Assert.Equal(3, moved);
        });

        [Fact]
        public void Selected_only_leaves_the_rest_in_place() => TEditor.Run(f =>
        {
            var e = f.Editor;
            f.Links.Add(new TLink(f.Nodes[2].Outputs[0], f.Nodes[1].Inputs[0]));
            f.Settle();
            f.Nodes[1].IsSelected = true;
            f.Nodes[2].IsSelected = true;
            f.Settle();
            var before = f.Nodes[0].Position;

            Assert.True(e.AutoLayout(selectedOnly: true));
            f.Settle();

            Assert.Equal(before, f.Nodes[0].Position);
            Assert.True(f.Nodes[2].Position.X < f.Nodes[1].Position.X);
            Assert.Equal(240, f.Nodes[2].Position.X); // the selection's old left edge
        }, nodes: 3);

        [Fact]
        public void Repeating_a_layout_changes_nothing() => TEditor.Run(f =>
        {
            var e = f.Editor;
            f.Links.Add(new TLink(f.Nodes[0].Outputs[0], f.Nodes[1].Inputs[0]));
            f.Links.Add(new TLink(f.Nodes[0].Outputs[0], f.Nodes[2].Inputs[0]));
            f.Settle();
            e.AutoLayout();
            f.Settle();
            var first = new List<Point>();
            foreach (var n in f.Nodes)
            {
                first.Add(n.Position);
            }
            e.AutoLayout();
            f.Settle();
            for (int i = 0; i < f.Nodes.Count; i++)
            {
                Assert.Equal(first[i], f.Nodes[i].Position);
            }
        });
    }
}
