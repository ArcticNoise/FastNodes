using System;
using System.Collections.Generic;

namespace FastNodes.Core
{
    public static class NodeHover
    {
        /// <summary>
        /// The node the pointer at <paramref name="world"/> is over, or whose socket is within <paramref name="socketReach"/>.
        /// A socket wins over the node under it, as in <see cref="Graph.HitTest"/>, so the node owning a socket just
        /// outside its own edge realizes before the press.
        /// </summary>
        public static NodeId? Target(Graph graph, Vec world, double socketReach, out ERealizeReason reason)
        {
            SocketId? near = graph.SocketAt(world, socketReach);
            if (near.HasValue)
            {
                reason = ERealizeReason.NearSocket;
                return graph.GetSocketNode(near.Value);
            }
            HitResult hit = graph.HitTest(world, 0);
            if (hit.Kind == EHitKind.Node)
            {
                reason = ERealizeReason.Hovered;
                return hit.Node;
            }
            reason = ERealizeReason.None;
            return null;
        }
    }
}
