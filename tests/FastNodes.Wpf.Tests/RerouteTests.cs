using System.Collections;
using System.Windows;
using System.Windows.Input;
using Xunit;

namespace FastNodes.Wpf.Tests
{
    public class RerouteTests
    {
        private static void Split(TEditor f, RerouteRequest r)
        {
            var pin = new TReroute { Position = r.WorldPoint };
            f.Nodes.Add(pin);
            f.Links.Remove((TLink)r.Connection);
            f.Links.Add(new TLink((TSocket)r.Source, pin.Inputs[0]));
            f.Links.Add(new TLink(pin.Outputs[0], (TSocket)r.Target));
        }

        private static void Delete(TEditor f, object? p)
        {
            foreach (var n in ((IEnumerable)p!).Cast<TNode>().ToList())
            {
                f.Nodes.Remove(n);
                foreach (var l in f.Links.Where(l => n.Inputs.Contains(l.To) || n.Outputs.Contains(l.From)).ToList())
                {
                    f.Links.Remove(l);
                }
            }
        }

        [Fact]
        public void InsertReroute_splits_the_wire_in_one_InsertReroute_batch() => TEditor.Run(f =>
        {
            var e = f.Editor;
            var link = new TLink(f.Nodes[0].Outputs[0], f.Nodes[1].Inputs[0]);
            f.Links.Add(link);
            f.Settle();
            RerouteRequest? got = null;
            e.InsertRerouteCommand = new TCommand(o => { got = (RerouteRequest)o!; Split(f, got); });
            var sink = new TUndoSink();
            e.UndoSink = sink;

            Assert.True(e.InsertReroute(link, new Point(150, 60)));
            f.Settle();

            Assert.Same(link, got!.Connection);
            Assert.Same(f.Nodes[0], got.SourceNode);
            Assert.Same(f.Nodes[1], got.TargetNode);
            Assert.Equal(new Point(150, 60), got.WorldPoint);
            Assert.Equal(2, f.Links.Count);
            Assert.Equal(new[] { "begin InsertReroute", "end" }, sink.Log);
            Assert.False(e.InsertReroute(new object(), default));
        });

        [Fact]
        public void Deleting_a_reroute_reconnects_its_wires_in_the_same_batch() => TEditor.Run(f =>
        {
            var e = f.Editor;
            var pin = new TReroute { Position = new Point(150, 200) };
            f.Nodes.Add(pin);
            f.Links.Add(new TLink(f.Nodes[0].Outputs[0], pin.Inputs[0]));
            f.Links.Add(new TLink(pin.Outputs[0], f.Nodes[1].Inputs[0]));
            f.Links.Add(new TLink(pin.Outputs[0], f.Nodes[2].Inputs[0]));
            f.Settle();
            e.DeleteNodesCommand = new TCommand(o => Delete(f, o));
            e.ConnectCommand = new TCommand(o => { var r = (ConnectionRequest)o!; f.Links.Add(new TLink((TSocket)r.Source, (TSocket)r.Target)); });
            var sink = new TUndoSink();
            e.UndoSink = sink;

            pin.IsSelected = true;
            f.Settle();
            f.Key(Key.Delete);
            f.Settle();

            Assert.DoesNotContain(pin, f.Nodes);
            Assert.Equal(2, f.Links.Count);
            Assert.All(f.Links, l => Assert.Same(f.Nodes[0].Outputs[0], l.From));
            Assert.Equal(new[] { f.Nodes[1].Inputs[0], f.Nodes[2].Inputs[0] }, f.Links.Select(l => l.To).OrderBy(s => f.Nodes.IndexOf(f.Nodes.First(n => n.Inputs.Contains(s)))));
            Assert.Single(sink.Log, s => s.StartsWith("begin", System.StringComparison.Ordinal));
        });

        [Fact]
        public void A_selection_with_a_reroute_round_trips_through_copy_and_paste() => TEditor.Run(f =>
        {
            var e = f.Editor;
            var pin = new TReroute { Position = new Point(150, 200) };
            f.Nodes.Add(pin);
            f.Links.Add(new TLink(f.Nodes[0].Outputs[0], pin.Inputs[0]));
            f.Links.Add(new TLink(pin.Outputs[0], f.Nodes[1].Inputs[0]));
            f.Settle();
            // A toy view-model serializer: node kind and position, links as (node index, node index).
            e.CopyRequested += (_, a) =>
            {
                var nodes = a.Nodes.Cast<TNode>().ToList();
                var links = a.Connections.Cast<TLink>().Select(l => (nodes.FindIndex(n => n.Outputs.Contains(l.From)), nodes.FindIndex(n => n.Inputs.Contains(l.To)))).ToList();
                a.Data = (nodes.Select(n => (n is TReroute, n.Position)).ToList(), links);
                a.Handled = true;
            };
            object? clip = null;
            e.CopyRequested += (_, a) => clip = a.Data;
            int pasted = 0;
            e.PasteRequested += (_, a) =>
            {
                var (nodes, links) = ((List<(bool, Point)>, List<(int, int)>))clip!;
                var made = nodes.Select(n => n.Item1 ? new TReroute() : new TNode()).ToList();
                for (int i = 0; i < made.Count; i++)
                {
                    made[i].Position = nodes[i].Item2 + new Vector(0, 400);
                    f.Nodes.Add(made[i]);
                }
                foreach (var (s, t) in links)
                {
                    f.Links.Add(new TLink(made[s].Outputs[0], made[t].Inputs[0]));
                }
                pasted = made.Count;
                a.Handled = true;
            };

            ApplicationCommands.SelectAll.Execute(null, e);
            ApplicationCommands.Copy.Execute(null, e);
            ApplicationCommands.Paste.Execute(null, e);
            f.Settle();

            Assert.Equal(4, pasted);
            var copy = f.Nodes.Skip(4).ToList();
            var copyPin = Assert.Single(copy.OfType<TReroute>());
            Assert.Contains(f.Links, l => l.From == copy[0].Outputs[0] && l.To == copyPin.Inputs[0]);
            Assert.Contains(f.Links, l => l.From == copyPin.Outputs[0] && l.To == copy[1].Inputs[0]);
            Assert.Equal(4, f.Links.Count);
            Assert.NotNull(e.GetSocketPosition(copyPin.Inputs[0]));
        });
    }
}
