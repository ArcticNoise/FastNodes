using System;
using System.Collections.Generic;
using Xunit;

namespace FastNodes.Core.Tests
{
    /// <summary>V's sequence: Auto Layout (LayeredWithReroutes) on a selection, then Auto Layout again with the same selection.</summary>
    public class LayoutSelectionTests
    {
        private readonly Graph _g = new Graph();
        private readonly HashSet<NodeId> _pins = new HashSet<NodeId>();
        private readonly LayoutOptions _o = new LayoutOptions { Algorithm = EAutoLayoutAlgorithm.LayeredWithReroutes };

        private (NodeId Node, SocketId In, SocketId Out) Node(double x, double y, double w = 120, double h = 60, bool pin = false)
        {
            var n = _g.AddNode(new Box(x, y, w, h));
            if (pin)
            {
                _pins.Add(n);
            }
            return (n, _g.AddSocket(n, ESocketDirection.Input, new Vec(0, h / 2), 5), _g.AddSocket(n, ESocketDirection.Output, new Vec(w, h / 2), 5));
        }

        // What NodeGraphView.AutoLayout does with ids: plan, move, insert the suggested pins. Returns the plan and the new pins.
        private (LayoutPlan Plan, List<NodeId> Added) Layout(List<NodeId> ids)
        {
            var index = new Dictionary<NodeId, int>();
            var sizes = new List<Vec>();
            var from = new List<Vec>();
            var pins = new List<bool>();
            double left = double.MaxValue, top = double.MaxValue;
            for (int i = 0; i < ids.Count; i++)
            {
                var b = _g.GetNodeBounds(ids[i]);
                index[ids[i]] = i;
                sizes.Add(new Vec(b.Width, b.Height));
                from.Add(b.Location);
                pins.Add(_pins.Contains(ids[i]));
                if (!pins[i])
                {
                    left = Math.Min(left, b.X);
                    top = Math.Min(top, b.Y);
                }
            }
            var all = new HashSet<ConnectionId>();
            _g.ConnectionsOfNodes(ids, all);
            var found = new List<(LayoutEdge Edge, ConnectionId Id)>();
            foreach (var c in all)
            {
                if (index.TryGetValue(_g.GetSocketNode(_g.GetSource(c)), out int s) && index.TryGetValue(_g.GetSocketNode(_g.GetTarget(c)), out int t))
                {
                    found.Add((new LayoutEdge(s, t), c));
                }
            }
            found.Sort((a, b) => a.Edge.Source != b.Edge.Source ? a.Edge.Source.CompareTo(b.Edge.Source)
                : a.Edge.Target != b.Edge.Target ? a.Edge.Target.CompareTo(b.Edge.Target) : a.Id.Value.CompareTo(b.Id.Value));
            var plan = AutoLayoutPlanner.Plan(sizes, found.ConvertAll(f => f.Edge), _o, pins, from);
            for (int i = 0; i < ids.Count; i++)
            {
                _g.MoveNode(ids[i], new Vec(plan.Positions[i].X + left, plan.Positions[i].Y + top));
            }
            var added = new List<NodeId>();
            foreach (var r in plan.Reroutes)
            {
                var conn = found[r.Edge].Id;
                var source = _g.GetSource(conn);
                var target = _g.GetTarget(conn);
                _g.Disconnect(conn);
                var prev = source;
                foreach (var p in r.Points)
                {
                    var pin = Node(p.X + left - RerouteGeometry.Width / 2, p.Y + top - RerouteGeometry.Height / 2, RerouteGeometry.Width, RerouteGeometry.Height, pin: true);
                    added.Add(pin.Node);
                    _g.Connect(prev, pin.In);
                    prev = pin.Out;
                }
                _g.Connect(prev, target);
            }
            return (plan, added);
        }

        // Random DAG: n selected nodes with layer-skipping wires (so the first layout inserts pins), plus one unselected node.
        private List<NodeId> Scene(int seed)
        {
            var rng = new Random(seed);
            const int n = 12;
            var nodes = new List<(NodeId Node, SocketId In, SocketId Out)>();
            for (int i = 0; i < n; i++)
            {
                nodes.Add(Node(rng.Next(800), rng.Next(600), 90 + rng.Next(50), 40 + rng.Next(50)));
            }
            for (int i = 0; i < 22; i++)
            {
                int x = rng.Next(n), y = rng.Next(n);
                if (x < y)
                {
                    _g.Connect(nodes[x].Out, nodes[y].In);
                }
            }
            var u = Node(1500, 900);
            _g.Connect(nodes[n - 1].Out, u.In);
            return nodes.ConvertAll(t => t.Node);
        }

        private int Overlaps()
        {
            int n = 0;
            for (int i = 0; i < _g.NodeCount; i++)
            {
                var node = new NodeId(i);
                if (!_g.Contains(node) || _pins.Contains(node))
                {
                    continue;
                }
                var box = _g.GetNodeBounds(node);
                foreach (var pin in _pins)
                {
                    if (box.Intersects(_g.GetNodeBounds(pin).Inflate(-1e-6)))
                    {
                        n++;
                    }
                }
            }
            return n;
        }

        [Theory]
        [InlineData(2)]
        [InlineData(5)]
        public void Pins_between_selected_nodes_join_the_layout(int seed)
        {
            var selected = Scene(seed);
            var (_, added) = Layout(LayoutSelection.Expand(_g, selected, _pins.Contains));
            Assert.NotEmpty(added);
            var ids = LayoutSelection.Expand(_g, selected, _pins.Contains);
            foreach (var pin in added)
            {
                Assert.Contains(pin, ids);
            }
        }

        [Theory]
        [InlineData(2)]
        [InlineData(5)]
        public void Second_layout_on_the_same_selection_changes_nothing_and_covers_no_pin(int seed)
        {
            var selected = Scene(seed);
            Layout(LayoutSelection.Expand(_g, selected, _pins.Contains));
            var after1 = Snapshot();
            Assert.Equal(0, Overlaps());

            // V re-ran Auto Layout with the original nodes still selected and the new pins not.
            var (plan2, added2) = Layout(LayoutSelection.Expand(_g, selected, _pins.Contains));
            Assert.Empty(added2);
            Assert.Empty(plan2.Reroutes);
            Assert.Equal(0, Overlaps());
            Assert.Equal(after1, Snapshot());
        }

        [Theory]
        [InlineData(2)]
        [InlineData(5)]
        public void Without_the_pins_the_second_layout_moves_nodes_onto_them(int seed)
        {
            // The input before the fix (selected nodes only, no pins): the scene really reproduces V's overlap.
            var selected = Scene(seed);
            Layout(new List<NodeId>(selected));
            var after1 = Snapshot();
            Layout(new List<NodeId>(selected));
            Assert.True(Overlaps() > 0);
            Assert.NotEqual(after1, Snapshot());
        }

        private string Snapshot()
        {
            var parts = new List<string>();
            for (int i = 0; i < _g.NodeCount; i++)
            {
                if (_g.Contains(new NodeId(i)))
                {
                    parts.Add(_g.GetNodeBounds(new NodeId(i)).ToString());
                }
            }
            return string.Join(";", parts);
        }
    }
}
