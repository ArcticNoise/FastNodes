using System.Collections.Generic;
using System.Windows;
using FastNodes.Core;

namespace FastNodes
{
    public partial class NodeGraphView
    {
        /// <summary>
        /// Arranges nodes with <see cref="LayeredLayout"/> so that connections flow left to right. With
        /// <paramref name="selectedOnly"/> only the selected nodes move, laid out by the connections among them and placed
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
            double left = double.MaxValue, top = double.MaxValue;
            for (int i = 0; i < ids.Count; i++)
            {
                var b = _graph.GetNodeBounds(ids[i]);
                index[ids[i]] = i;
                sizes.Add(new Vec(b.Width, b.Height));
                from.Add(b.Location);
                left = System.Math.Min(left, b.X);
                top = System.Math.Min(top, b.Y);
            }
            var at = LayeredLayout.Arrange(sizes, LayoutEdges(ids, index), options);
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
            var ids = new List<NodeId>();
            if (selectedOnly)
            {
                foreach (var id in _ctl.SelectedNodes)
                {
                    if (_graph.Contains(id))
                    {
                        ids.Add(id);
                    }
                }
                ids.Sort((a, b) => a.Value.CompareTo(b.Value));
                return ids;
            }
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

        private List<LayoutEdge> LayoutEdges(List<NodeId> ids, Dictionary<NodeId, int> index)
        {
            var conns = new HashSet<ConnectionId>();
            _graph.ConnectionsOfNodes(ids, conns);
            var edges = new List<LayoutEdge>(conns.Count);
            foreach (var c in conns)
            {
                if (index.TryGetValue(_graph.GetSocketNode(_graph.GetSource(c)), out int s)
                    && index.TryGetValue(_graph.GetSocketNode(_graph.GetTarget(c)), out int t))
                {
                    edges.Add(new LayoutEdge(s, t));
                }
            }
            edges.Sort((a, b) => a.Source != b.Source ? a.Source.CompareTo(b.Source) : a.Target.CompareTo(b.Target));
            return edges;
        }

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
