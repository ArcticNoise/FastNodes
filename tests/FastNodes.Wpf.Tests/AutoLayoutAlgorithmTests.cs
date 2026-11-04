using System.Collections.ObjectModel;
using FastNodes.Core;
using Xunit;

namespace FastNodes.Wpf.Tests
{
    public class AutoLayoutAlgorithmTests
    {
        [Fact]
        public void LayeredWithReroutes_asks_for_a_two_pin_chain_on_the_layer_skipping_wire_inside_the_Layout_batch() => TEditor.Run(f =>
        {
            var e = f.Editor;
            var skip = new TLink(f.Nodes[0].Outputs[0], f.Nodes[2].Inputs[0]);
            f.Links.Add(new TLink(f.Nodes[0].Outputs[0], f.Nodes[1].Inputs[0]));
            f.Links.Add(new TLink(f.Nodes[1].Outputs[0], f.Nodes[2].Inputs[0]));
            f.Links.Add(skip);
            f.Settle();
            var asked = new System.Collections.Generic.List<RerouteRequest>();
            e.InsertRerouteCommand = new TCommand(o => asked.Add((RerouteRequest)o!));
            var sink = new TUndoSink();
            e.UndoSink = sink;

            Assert.True(e.AutoLayout(options: new LayoutOptions { Algorithm = EAutoLayoutAlgorithm.LayeredWithReroutes }));

            var r = Assert.Single(asked);
            Assert.Same(skip, r.Connection);
            Assert.Equal(2, r.WorldPoints.Count);
            Assert.Equal(r.WorldPoints[0].Y, r.WorldPoints[1].Y);
            Assert.True(r.WorldPoints[0].X < r.WorldPoints[1].X);
            Assert.Equal(new[] { "begin Layout", "end" }, sink.Log);
        });

        [Fact]
        public void LayeredWithZipTies_asks_for_a_tie_on_three_parallel_wires() => TEditor.Run(f =>
        {
            var e = f.Editor;
            for (int i = 0; i < 3; i++)
            {
                f.Links.Add(new TLink(f.Nodes[i].Outputs[0], f.Nodes[3].Inputs[0]));
            }
            f.Settle();
            ZipTieRequest? got = null;
            e.CreateZipTieCommand = new TCommand(o => got = (ZipTieRequest)o!);
            e.ZipTiesSource = new ObservableCollection<TZipTie>();

            Assert.True(e.AutoLayout(options: new LayoutOptions { Algorithm = EAutoLayoutAlgorithm.LayeredWithZipTies }));

            Assert.Equal(3, got!.Connections.Count);
            Assert.True(got.Position.X > e.GetSocketPosition(f.Nodes[0].Outputs[0])!.Value.X);
            Assert.True(got.Position.X < e.GetSocketPosition(f.Nodes[3].Inputs[0])!.Value.X);
        }, nodes: 4);

        [Fact]
        public void Ctrl_L_uses_AutoLayoutOptions() => TEditor.Run(f =>
        {
            var e = f.Editor;
            e.AutoLayoutOptions = new LayoutOptions { Algorithm = EAutoLayoutAlgorithm.Grid, LayerSpacing = 10, NodeSpacing = 10 };
            NodeGraphCommands.AutoLayout.Execute(null, e);
            f.Settle();
            var a = e.GetSocketPosition(f.Nodes[0].Outputs[0])!.Value;
            var b = e.GetSocketPosition(f.Nodes[1].Outputs[0])!.Value;
            Assert.Equal(a.Y, b.Y, 3); // nodes 0 and 1 share the grid's first row
            Assert.True(b.X > a.X);
        }, nodes: 4);
    }
}
