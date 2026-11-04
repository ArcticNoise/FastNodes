using System.Collections.ObjectModel;
using System.Windows;
using FastNodes.Core;
using Xunit;

namespace FastNodes.Wpf.Tests
{
    public class ZipTieTests
    {
        private static (TLink A, TLink B) TwoWires(TEditor f)
        {
            f.Nodes[2].Position = new Point(440, 200);
            var a = new TLink(f.Nodes[0].Outputs[0], f.Nodes[1].Inputs[0]);
            var b = new TLink(f.Nodes[0].Outputs[0], f.Nodes[2].Inputs[0]);
            f.Links.Add(a);
            f.Links.Add(b);
            f.Settle();
            return (a, b);
        }

        private static object? Wire(NodeGraphView e, Point world) => e.HitTest(e.WorldToScreen(world)).Connection;

        [Fact]
        public void Ties_added_one_by_one_route_their_wires_as_a_whole_source_does() => TEditor.Run(f =>
        {
            // Adds are applied on the next frame in one refresh; the result must match a full resync of the same ties.
            var e = f.Editor;
            var (a, b) = TwoWires(f);
            var one = new TZipTie { Position = new Point(250, 90), Angle = 0 };
            one.Wires.Add(a);
            var two = new TZipTie { Position = new Point(300, 140), Angle = 30 };
            two.Wires.Add(a);
            two.Wires.Add(b);
            var ties = new ObservableCollection<TZipTie>();
            e.ZipTiesSource = ties;
            f.Settle();
            ties.Add(one);
            ties.Add(two);
            f.Settle();
            var viaA = e.WaypointsOf(a)!.ToList();
            var viaB = e.WaypointsOf(b)!.ToList();
            Assert.Equal(2, viaA.Count);
            Assert.Single(viaB);

            e.ZipTiesSource = new ObservableCollection<TZipTie> { one, two };
            f.Settle();
            Assert.Equal(viaA, e.WaypointsOf(a)!);
            Assert.Equal(viaB, e.WaypointsOf(b)!);
        });

        [Fact]
        public void A_stroke_across_wires_asks_for_a_tie_holding_them_in_one_AddZipTie_batch() => TEditor.Run(f =>
        {
            var e = f.Editor;
            var (a, b) = TwoWires(f);
            var ties = new ObservableCollection<TZipTie>();
            e.ZipTiesSource = ties;
            ZipTieRequest? got = null;
            e.CreateZipTieCommand = new TCommand(o =>
            {
                got = (ZipTieRequest)o!;
                var t = new TZipTie { Position = got.Position, Angle = got.Angle };
                foreach (var c in got.Connections)
                {
                    t.Wires.Add(c);
                }
                ties.Add(t);
            });
            var sink = new TUndoSink();
            e.UndoSink = sink;
            Point s = e.GetSocketPosition(f.Nodes[0].Outputs[0])!.Value;

            int n = e.ZipTieStroke(new[] { new Point(s.X + 5, s.Y - 10000), new Point(s.X + 5, s.Y + 10000) });
            f.Settle();

            Assert.Equal(2, n);
            Assert.Equal(new object[] { a, b }.OrderBy(x => x.GetHashCode()), got!.Connections.OrderBy(x => x.GetHashCode()));
            Assert.Equal(0, got.Angle % 15);
            Assert.Equal(new[] { "begin AddZipTie", "end" }, sink.Log);
            Assert.Same(ties[0], e.ZipTieAt(ties[0].Position));
        });

        [Fact]
        public void A_stroke_across_a_tie_removes_it_instead() => TEditor.Run(f =>
        {
            var e = f.Editor;
            var (a, b) = TwoWires(f);
            var tie = new TZipTie { Position = new Point(300, 120), Angle = 0 };
            tie.Wires.Add(a);
            tie.Wires.Add(b);
            var ties = new ObservableCollection<TZipTie> { tie };
            e.ZipTiesSource = ties;
            e.CreateZipTieCommand = new TCommand(_ => Assert.Fail("should remove, not create"));
            e.RemoveZipTieCommand = new TCommand(o => ties.Remove((TZipTie)o!));
            f.Settle();

            // a horizontal stroke through the tie center crosses the (vertical) tie
            Assert.Equal(1, e.ZipTieStroke(new[] { new Point(280, 120), new Point(320, 120) }));
            Assert.Empty(ties);
        });

        [Fact]
        public void Deleting_a_tied_wire_drops_it_from_the_tie_and_keeps_a_tie_with_two_left() => TEditor.Run(f =>
        {
            var e = f.Editor;
            var (a, b) = TwoWires(f);
            var c = new TLink(f.Nodes[1].Outputs[0], f.Nodes[2].Inputs[0]);
            f.Links.Add(c);
            var tie = new TZipTie { Position = new Point(300, 120), Angle = 0 };
            tie.Wires.Add(a);
            tie.Wires.Add(b);
            tie.Wires.Add(c);
            var ties = new ObservableCollection<TZipTie> { tie };
            e.ZipTiesSource = ties;
            e.RemoveZipTieCommand = new TCommand(_ => Assert.Fail("two wires remain; the tie stays"));
            f.Settle();

            f.Links.Remove(a);
            Assert.Equal(new object[] { b, c }, tie.Wires);
            Assert.Single(ties);
        }, nodes: 3);

        [Fact]
        public void Deleting_a_wire_that_leaves_a_tie_with_one_removes_the_tie_through_the_command() => TEditor.Run(f =>
        {
            var e = f.Editor;
            var (a, b) = TwoWires(f);
            var tie = new TZipTie { Position = new Point(300, 120), Angle = 0 };
            tie.Wires.Add(a);
            tie.Wires.Add(b);
            var ties = new ObservableCollection<TZipTie> { tie };
            e.ZipTiesSource = ties;
            e.RemoveZipTieCommand = new TCommand(o => ties.Remove((TZipTie)o!));
            f.Settle();

            f.Links.Remove(a);
            Assert.Empty(ties);
        }, nodes: 3);

        [Fact]
        public void Without_a_remove_command_a_one_wire_tie_just_loses_the_deleted_wire() => TEditor.Run(f =>
        {
            var e = f.Editor;
            var (a, b) = TwoWires(f);
            var tie = new TZipTie { Position = new Point(300, 120), Angle = 0 };
            tie.Wires.Add(a);
            tie.Wires.Add(b);
            e.ZipTiesSource = new ObservableCollection<TZipTie> { tie };
            f.Settle();

            f.Links.Remove(b);
            Assert.Equal(new object[] { a }, tie.Wires);
        }, nodes: 3);

        [Fact]
        public void A_reset_of_the_connections_leaves_ties_alone() => TEditor.Run(f =>
        {
            var e = f.Editor;
            var (a, b) = TwoWires(f);
            var tie = new TZipTie { Position = new Point(300, 120), Angle = 0 };
            tie.Wires.Add(a);
            tie.Wires.Add(b);
            e.ZipTiesSource = new ObservableCollection<TZipTie> { tie };
            e.RemoveZipTieCommand = new TCommand(_ => Assert.Fail("reset must not prune"));
            f.Settle();

            f.Links.Clear();
            Assert.Equal(2, tie.Wires.Count);
        }, nodes: 3);

        [Fact]
        public void Tied_wires_pass_through_the_tie_and_are_released_when_it_goes() => TEditor.Run(f =>
        {
            var e = f.Editor;
            var (a, b) = TwoWires(f);
            var tie = new TZipTie { Position = new Point(300, 400), Angle = 0 };
            tie.Wires.Add(a);
            var ties = new ObservableCollection<TZipTie> { tie };
            e.ZipTiesSource = ties;
            f.Settle();

            // the wire was pulled down to the tie, so it is hittable there
            Assert.Same(a, Wire(e, new Point(300, 400)));
            tie.Position = new Point(300, 500);
            f.Settle();
            Assert.Same(a, Wire(e, new Point(300, 500)));

            ties.Clear();
            f.Settle();
            Assert.Null(Wire(e, new Point(300, 500)));
        });

        [Fact]
        public void A_tie_whose_wires_all_move_follows_the_drag_live_and_a_cancel_puts_it_back() => TEditor.Run(f =>
        {
            var e = f.Editor;
            var (a, b) = TwoWires(f);
            var tie = new TZipTie { Position = new Point(300, 120), Angle = 0 };
            tie.Wires.Add(a);
            tie.Wires.Add(b);
            e.ZipTiesSource = new ObservableCollection<TZipTie> { tie };
            f.Settle();
            System.Windows.Input.ApplicationCommands.SelectAll.Execute(null, e);

            var press = f.Screen(60, 50);
            Assert.True(f.Ctl.PointerDown(press, EPointerButton.Left, EInputModifiers.None));
            f.Ctl.PointerMove(press + new Vec(20, 0));
            f.Ctl.PointerMove(press + new Vec(50, 30));
            // live: no drag end yet
            Assert.Equal(new Point(350, 150), tie.Position);
            Assert.NotNull(Wire(e, new Point(350, 150)));

            f.Ctl.Cancel();
            f.Settle();
            Assert.Equal(new Point(300, 120), tie.Position);
        });

        [Fact]
        public void A_tie_with_one_end_outside_the_drag_stays_put_but_its_wires_follow_the_moved_end() => TEditor.Run(f =>
        {
            var e = f.Editor;
            var (a, _) = TwoWires(f);
            var tie = new TZipTie { Position = new Point(300, 300), Angle = 0 };
            tie.Wires.Add(a);
            e.ZipTiesSource = new ObservableCollection<TZipTie> { tie };
            f.Settle();

            var press = f.Screen(60, 50); // node 0 only
            Assert.True(f.Ctl.PointerDown(press, EPointerButton.Left, EInputModifiers.None));
            f.Ctl.PointerMove(press + new Vec(0, 40));
            f.Ctl.PointerUp(press + new Vec(0, 40), EPointerButton.Left);
            f.Settle();

            Assert.Equal(new Point(300, 300), tie.Position);
            Assert.Same(a, Wire(e, new Point(300, 300)));
        });
    }
}
