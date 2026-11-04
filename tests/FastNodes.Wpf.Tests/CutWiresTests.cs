using System.Windows;
using Xunit;

namespace FastNodes.Wpf.Tests
{
    public class CutWiresTests
    {
        [Fact]
        public void A_cut_line_disconnects_every_crossed_wire_in_one_CutWires_batch() => TEditor.Run(f =>
        {
            var e = f.Editor;
            f.Links.Add(new TLink(f.Nodes[0].Outputs[0], f.Nodes[1].Inputs[0]));
            f.Links.Add(new TLink(f.Nodes[0].Outputs[0], f.Nodes[2].Inputs[0]));
            f.Settle();
            e.DisconnectCommand = new TCommand(o => f.Links.Remove((TLink)o!));
            var sink = new TUndoSink();
            e.UndoSink = sink;
            Point a = e.GetSocketPosition(f.Nodes[0].Outputs[0])!.Value;
            // a vertical line just right of the shared output socket crosses both wires
            int n = e.CutConnections(new[] { new Point(a.X + 5, a.Y - 10000), new Point(a.X + 5, a.Y + 10000) });
            f.Settle();

            Assert.Equal(2, n);
            Assert.Empty(f.Links);
            Assert.Equal(new[] { "begin CutWires", "end" }, sink.Log);
        });

        [Fact]
        public void DisconnectSocket_removes_all_links_of_that_socket_in_one_batch() => TEditor.Run(f =>
        {
            var e = f.Editor;
            f.Links.Add(new TLink(f.Nodes[0].Outputs[0], f.Nodes[1].Inputs[0]));
            f.Links.Add(new TLink(f.Nodes[0].Outputs[0], f.Nodes[2].Inputs[0]));
            f.Settle();
            e.DisconnectCommand = new TCommand(o => f.Links.Remove((TLink)o!));
            var sink = new TUndoSink();
            e.UndoSink = sink;

            Assert.Equal(2, e.DisconnectSocket(f.Nodes[0].Outputs[0]));
            Assert.Empty(f.Links);
            Assert.Equal(new[] { "begin Disconnect", "end" }, sink.Log);
            Assert.Equal(0, e.DisconnectSocket(new object()));
        });
    }
}
