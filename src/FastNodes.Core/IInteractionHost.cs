using System.Collections.Generic;

namespace FastNodes.Core
{
    /// <summary>Receives the controller's effects. The WPF editor implements it; tests use a recorder.</summary>
    public interface IInteractionHost
    {
        void OnViewportChanged();
        /// <summary>Positions are already updated in the graph.</summary>
        void OnNodesMoved(IReadOnlyList<NodeId> nodes);
        void OnSelectionChanged();
        /// <summary>Consumer rule on top of the built-in ones. Endpoints are oriented Output → Input.</summary>
        bool CanConnect(SocketId source, SocketId target);
        void OnConnectRequested(SocketId source, SocketId target);
        void OnDisconnectRequested(ConnectionId connection);
        void OnDeleteNodesRequested(IReadOnlyList<NodeId> nodes);
        void OnPendingConnectionChanged(PendingConnection? pending);
        void OnSelectionRectChanged(Box? worldRect);
        /// <summary>A node drag passed the drag threshold. Raised once per drag, before the first move.</summary>
        void OnDragStarted(IReadOnlyList<NodeId> nodes, IReadOnlyList<Vec> from);
        /// <summary>
        /// A node drag ended. <paramref name="from"/> holds the start positions in the order of <paramref name="nodes"/>; the
        /// graph already holds the end positions (the start ones again when <paramref name="cancelled"/>).
        /// </summary>
        void OnDragEnded(IReadOnlyList<NodeId> nodes, IReadOnlyList<Vec> from, bool cancelled);
        /// <summary>A right click (press and release without a pan) at a screen point; <paramref name="hit"/> is what lies there.</summary>
        void OnContextRequested(Vec screen, HitResult hit);

        /// <summary>The cut line changed (world space), or null when the cut ended.</summary>
        void OnCutPathChanged(IReadOnlyList<Vec>? path);
    }
}
