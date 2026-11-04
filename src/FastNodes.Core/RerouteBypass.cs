using System;
using System.Collections.Generic;

namespace FastNodes.Core
{
    /// <summary>
    /// Which wires to add so that deleting reroute nodes keeps the signal flowing: every output that fed a chain of deleted
    /// reroutes is joined to every input that chain fed. Chains of several reroutes collapse into one wire.
    /// </summary>
    public static class RerouteBypass
    {
        /// <summary>
        /// Returns (output, input) socket pairs to connect after <paramref name="deleted"/> are removed. Only deleted nodes for
        /// which <paramref name="isReroute"/> is true are bypassed; a chain that ends at a deleted ordinary node is dropped there.
        /// The order is deterministic: by component, then source, then target socket id.
        /// </summary>
        public static List<(SocketId Source, SocketId Target)> Plan(Graph graph, IReadOnlyCollection<NodeId> deleted, Func<NodeId, bool> isReroute)
        {
            if (graph == null)
            {
                throw new ArgumentNullException(nameof(graph));
            }
            var gone = new HashSet<NodeId>(deleted);
            var seen = new HashSet<NodeId>();
            var result = new List<(SocketId, SocketId)>();
            var sources = new SortedSet<int>();
            var targets = new SortedSet<int>();
            var stack = new Stack<NodeId>();
            var order = new List<NodeId>(deleted);
            order.Sort((a, b) => a.Value.CompareTo(b.Value));
            foreach (var start in order)
            {
                if (!graph.Contains(start) || !isReroute(start) || !seen.Add(start))
                {
                    continue;
                }
                sources.Clear();
                targets.Clear();
                stack.Push(start);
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
                            var far = input ? graph.GetSource(conn) : graph.GetTarget(conn);
                            var farNode = graph.GetSocketNode(far);
                            if (!gone.Contains(farNode))
                            {
                                (input ? sources : targets).Add(far.Value);
                            }
                            else if (isReroute(farNode) && seen.Add(farNode))
                            {
                                stack.Push(farNode);
                            }
                        }
                    }
                }
                foreach (int s in sources)
                {
                    foreach (int t in targets)
                    {
                        result.Add((new SocketId(s), new SocketId(t)));
                    }
                }
            }
            return result;
        }
    }
}
