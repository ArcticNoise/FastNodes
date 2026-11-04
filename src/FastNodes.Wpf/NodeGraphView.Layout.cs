using System.Collections.Generic;
using System.Windows;
using FastNodes.Core;

namespace FastNodes
{
    public partial class NodeGraphView
    {
        public static readonly DependencyProperty AutoLayoutOptionsProperty = DependencyProperty.Register(
            nameof(AutoLayoutOptions), typeof(LayoutOptions), typeof(NodeGraphView), new PropertyMetadata(null));

        /// <summary>Options <see cref="NodeGraphCommands.AutoLayout"/> (Ctrl+L) passes to <see cref="AutoLayout"/>, including the
        /// <see cref="LayoutOptions.Algorithm"/>. Null uses the defaults (plain layered).</summary>
        public LayoutOptions? AutoLayoutOptions
        {
            get => (LayoutOptions?)GetValue(AutoLayoutOptionsProperty);
            set => SetValue(AutoLayoutOptionsProperty, value);
        }

        /// <summary>
        /// Arranges nodes with <see cref="AutoLayoutPlanner"/> (by default <see cref="LayeredLayout"/>, so connections flow left to right; see <see cref="LayoutOptions.Algorithm"/>). The reroute pins and zip ties the algorithm suggests go through <see cref="InsertRerouteCommand"/> and <see cref="CreateZipTieCommand"/> inside the same batch. With
        /// <paramref name="selectedOnly"/> only the selected nodes (and the reroute pins on their chains, see
        /// <see cref="LayoutSelection.Expand"/>) move, and the pins the layout inserts join the selection; laid out by the connections among them and placed
        /// at their old top-left corner (they may then cover unselected nodes); otherwise every node moves and the layout
        /// keeps the old content's top-left corner. The location writes form one <see cref="UndoBatch.Layout"/> batch and
        /// raise <see cref="NodesMoved"/>. Returns false when fewer than two nodes take part.
        /// </summary>
        public bool AutoLayout(bool selectedOnly = false, LayoutOptions? options = null)
        {
            var ids = LayoutNodes(selectedOnly);
            if (ids.Count < 2)
            {
                return false;
            }
            var index = new Dictionary<NodeId, int>(ids.Count);
            var sizes = new List<Vec>(ids.Count);
            var from = new List<Vec>(ids.Count);
            var pins = new List<bool>(ids.Count);
            double left = double.MaxValue, top = double.MaxValue;
            for (int i = 0; i < ids.Count; i++)
            {
                var b = _graph.GetNodeBounds(ids[i]);
                index[ids[i]] = i;
                sizes.Add(new Vec(b.Width, b.Height));
                from.Add(b.Location);
                pins.Add(IsReroute(ids[i]));
                // The plan's (0, 0) is the top-left of the nodes it lays out; pins are placed around them.
                if (!pins[i])
                {
                    left = System.Math.Min(left, b.X);
                    top = System.Math.Min(top, b.Y);
                }
            }
            if (left == double.MaxValue)
            {
                return false;
            }
            var conns = new List<ConnectionId>();
            // Ties are checked against the wires as this view draws them.
            var o = (options ?? AutoLayoutOptions)?.Clone() ?? new LayoutOptions();
            o.Curvature = Curvature;
            o.ZipTieSpacing = ZipTieSpacing;
            var plan = AutoLayoutPlanner.Plan(sizes, LayoutEdges(ids, index, conns), o, pins, from);
            var at = plan.Positions;
            var sink = ActiveUndoSink;
            bool batch = sink != null && !_batchOpen && !_moveBatchOpen;
            if (batch)
            {
                sink!.BeginBatch(UndoBatch.Layout);
            }
            try
            {
                for (int i = 0; i < ids.Count; i++)
                {
                    WriteLocation(ids[i], new Point(at[i].X + left, at[i].Y + top));
                }
                var before = selectedOnly ? new HashSet<NodeId>(LayoutNodes(false)) : null;
                ApplySuggestions(plan, conns, new Vec(left, top));
                if (before != null)
                {
                    SelectNew(before);
                }
            }
            finally
            {
                if (batch)
                {
                    sink!.EndBatch();
                }
            }
            MarkAllConnectionsDirty();
            _cullDirty = true;
            InvalidateGroups();
            Schedule();
            if (NodesMoved != null)
            {
                var to = new List<Point>(ids.Count);
                for (int i = 0; i < ids.Count; i++)
                {
                    to.Add(_graph.GetNodeBounds(ids[i]).Location.ToPoint());
                }
                NodesMoved(this, new NodeDragEventArgs(ItemsOf(ids), Points(from), to, false));
            }
            return true;
        }

        // Node ids in ascending order, so the layout input (and so its result) does not depend on selection order.
        private List<NodeId> LayoutNodes(bool selectedOnly)
        {
            if (selectedOnly)
            {
                return LayoutSelection.Expand(_graph, _ctl.SelectedNodes, IsReroute);
            }
            var ids = new List<NodeId>();
            int count = System.Math.Max(_nodes.Count, _recs.Count);
            for (int i = 0; i < count; i++)
            {
                var id = new NodeId(i);
                if ((ContainerOf(id) != null || RecOf(id) != null) && _graph.Contains(id))
                {
                    ids.Add(id);
                }
            }
            return ids;
        }

        // Edges sorted by (source, target, connection id); conns receives the connection of each edge, in the same order.
        private List<LayoutEdge> LayoutEdges(List<NodeId> ids, Dictionary<NodeId, int> index, List<ConnectionId> conns)
        {
            var all = new HashSet<ConnectionId>();
            _graph.ConnectionsOfNodes(ids, all);
            var found = new List<(LayoutEdge Edge, ConnectionId Id)>(all.Count);
            foreach (var c in all)
            {
                if (index.TryGetValue(_graph.GetSocketNode(_graph.GetSource(c)), out int s)
                    && index.TryGetValue(_graph.GetSocketNode(_graph.GetTarget(c)), out int t))
                {
                    found.Add((new LayoutEdge(s, t), c));
                }
            }
            found.Sort((a, b) => a.Edge.Source != b.Edge.Source ? a.Edge.Source.CompareTo(b.Edge.Source)
                : a.Edge.Target != b.Edge.Target ? a.Edge.Target.CompareTo(b.Edge.Target) : a.Id.Value.CompareTo(b.Id.Value));
            var edges = new List<LayoutEdge>(found.Count);
            foreach (var (e, id) in found)
            {
                edges.Add(e);
                conns.Add(id);
            }
            return edges;
        }

        // Ties first: they hold the original connection items, which a reroute pin replaces (the planner never ties a
        // rerouted edge). A missing or refusing command skips that kind of suggestion.
        private void ApplySuggestions(LayoutPlan plan, List<ConnectionId> conns, Vec offset)
        {
            var create = CreateZipTieCommand;
            if (create != null)
            {
                foreach (var tie in plan.Ties)
                {
                    var items = new List<object>(tie.Edges.Count);
                    foreach (int e in tie.Edges)
                    {
                        var item = ConnItem(conns[e]);
                        if (item != null)
                        {
                            items.Add(item);
                        }
                    }
                    var req = new ZipTieRequest(items, (tie.Position + offset).ToPoint(), tie.Angle);
                    if (items.Count > 0 && create.CanExecute(req))
                    {
                        create.Execute(req);
                    }
                }
            }
            var reroute = InsertRerouteCommand;
            if (reroute != null)
            {
                foreach (var r in plan.Reroutes)
                {
                    var points = new List<Point>(r.Points.Count);
                    foreach (var p in r.Points)
                    {
                        points.Add((p + offset).ToPoint());
                    }
                    var req = points.Count > 0 ? RerouteRequestFor(conns[r.Edge], points) : null;
                    if (req != null && reroute.CanExecute(req))
                    {
                        reroute.Execute(req);
                    }
                }
            }
        }

        // A layout run on a selection keeps it whole: the pins it inserted join the selection, so a drag or a second
        // layout carries them (and the ties on their wires, which follow wire ends) with the rest.
        private void SelectNew(HashSet<NodeId> before)
        {
            foreach (var id in LayoutNodes(false))
            {
                if (!before.Contains(id) && !_ctl.IsSelected(id))
                {
                    _ctl.SetSelected(id, true);
                }
            }
        }

        private object? ConnItem(ConnectionId id) => id.Value < _connItems.Count ? _connItems[id.Value] : null;

        // The same paths a drag writes: a container's Location (bound to the item) and, for a drawn node (realized or
        // not), the item's location member.
        private void WriteLocation(NodeId id, Point p)
        {
            var c = ContainerOf(id);
            if (c != null)
            {
                c.Location = p;
            }
            _graph.MoveNode(id, p.ToVec());
            if (RecOf(id) != null)
            {
                MoveDrawn(id);
            }
        }
    }
}
