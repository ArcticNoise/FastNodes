using System;
using System.Collections.Generic;

namespace FastNodes.Core
{
    /// <summary>Which nodes a "selected only" auto-layout arranges.</summary>
    public static class LayoutSelection
    {
        /// <summary>
        /// <paramref name="selected"/> plus every reroute pin on a chain that touches a selected node. A chain of
        /// unselected pins between two selected nodes is part of that wire, so it moves with them. Left out, the layout
        /// would lose the wire (its pins are not in the input), plan new pins for it, and place nodes over the old ones.
        /// Ascending id order, so the result does not depend on selection order.
        /// </summary>
        public static List<NodeId> Expand(Graph graph, IEnumerable<NodeId> selected, Func<NodeId, bool> isReroute)
        {
            if (graph == null)
            {
                throw new ArgumentNullException(nameof(graph));
            }
            if (isReroute == null)
            {
                throw new ArgumentNullException(nameof(isReroute));
            }
            var result = new HashSet<NodeId>();
            var stack = new Stack<NodeId>();
            foreach (var id in selected)
            {
                if (graph.Contains(id) && result.Add(id))
                {
                    stack.Push(id);
                }
            }
            while (stack.Count > 0)
            {
                var node = stack.Pop();
                foreach (int s in graph.SocketsOfNodeRaw(node))
                {
                    var socket = new SocketId(s);
                    bool input = graph.GetSocketDirection(socket) == ESocketDirection.Input;
                    foreach (int c in graph.ConnectionsOfSocketRaw(socket))
                    {
                        var conn = new ConnectionId(c);
                        var far = graph.GetSocketNode(input ? graph.GetSource(conn) : graph.GetTarget(conn));
                        if (isReroute(far) && result.Add(far))
                        {
                            stack.Push(far);
                        }
                    }
                }
            }
            var list = new List<NodeId>(result);
            list.Sort((a, b) => a.Value.CompareTo(b.Value));
            return list;
        }
    }
}
