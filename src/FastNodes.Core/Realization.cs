using System;
using System.Collections.Generic;

namespace FastNodes.Core
{
    /// <summary>Why a drawn node needs its real control.</summary>
    [Flags]
    public enum RealizeReason
    {
        None = 0,
        Hovered = 1,
        NearSocket = 2,
        Selected = 4,
        Dragged = 8,
        Focused = 16,
        Zoom = 32,
        /// <summary>The node has no drawing; it is always a control.</summary>
        Pinned = 64,
    }

    /// <summary>
    /// Which nodes want a control now. Reasons come and go per node; a node whose last reason went away keeps its
    /// control for <see cref="LingerMs"/>, so a cursor sweeping across nodes does not create and drop a control per pass.
    /// </summary>
    public sealed class RealizationTracker
    {
        private struct Entry
        {
            public RealizeReason Reasons;
            public double ReleasedMs;
        }

        private readonly Dictionary<int, Entry> _entries = new Dictionary<int, Entry>();
        private readonly List<int> _scratch = new List<int>();

        public double LingerMs { get; set; } = 400;

        public int Count => _entries.Count;

        public RealizeReason ReasonsOf(NodeId node) => _entries.TryGetValue(node.Value, out var e) ? e.Reasons : RealizeReason.None;

        public void Set(NodeId node, RealizeReason reason, bool on, double nowMs)
        {
            bool exists = _entries.TryGetValue(node.Value, out var e);
            if (!exists && !on) return;
            var next = on ? e.Reasons | reason : e.Reasons & ~reason;
            if (exists && next == e.Reasons) return;
            if (e.Reasons != RealizeReason.None && next == RealizeReason.None) e.ReleasedMs = nowMs;
            else if (!exists) e.ReleasedMs = double.NegativeInfinity;
            e.Reasons = next;
            _entries[node.Value] = e;
        }

        /// <summary>Drops <paramref name="reason"/> from every node, for example Zoom when the zoom falls below the threshold.</summary>
        public void ClearReason(RealizeReason reason, double nowMs)
        {
            _scratch.Clear();
            foreach (var kv in _entries) if ((kv.Value.Reasons & reason) != 0) _scratch.Add(kv.Key);
            foreach (int id in _scratch) Set(new NodeId(id), reason, false, nowMs);
        }

        public void Forget(NodeId node) => _entries.Remove(node.Value);

        public bool Wants(NodeId node, double nowMs) =>
            _entries.TryGetValue(node.Value, out var e) && (e.Reasons != RealizeReason.None || nowMs - e.ReleasedMs < LingerMs);

        /// <summary>Adds every node that wants a control at <paramref name="nowMs"/> and drops entries whose linger ended.</summary>
        /// <returns>The time of the next linger expiry, or null when none is pending.</returns>
        public double? Collect(double nowMs, ICollection<NodeId> wanted)
        {
            _scratch.Clear();
            double? next = null;
            foreach (var kv in _entries)
            {
                var e = kv.Value;
                if (e.Reasons != RealizeReason.None) { wanted.Add(new NodeId(kv.Key)); continue; }
                double end = e.ReleasedMs + LingerMs;
                if (nowMs < end)
                {
                    wanted.Add(new NodeId(kv.Key));
                    next = next.HasValue ? Math.Min(next.Value, end) : end;
                }
                else _scratch.Add(kv.Key);
            }
            foreach (int id in _scratch) _entries.Remove(id);
            return next;
        }
    }

    public static class NodeHover
    {
        /// <summary>
        /// The node the pointer at <paramref name="world"/> is over, or whose socket is within <paramref name="socketReach"/>.
        /// A socket wins over the node under it, as in <see cref="Graph.HitTest"/>, so the node owning a socket just
        /// outside its own edge realizes before the press.
        /// </summary>
        public static NodeId? Target(Graph graph, Vec world, double socketReach, out RealizeReason reason)
        {
            SocketId? near = graph.SocketAt(world, socketReach);
            if (near.HasValue)
            {
                reason = RealizeReason.NearSocket;
                return graph.GetSocketNode(near.Value);
            }
            HitResult hit = graph.HitTest(world, 0);
            if (hit.Kind == HitKind.Node)
            {
                reason = RealizeReason.Hovered;
                return hit.Node;
            }
            reason = RealizeReason.None;
            return null;
        }
    }
}
