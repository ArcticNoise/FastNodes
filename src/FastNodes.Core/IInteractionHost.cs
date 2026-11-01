using System;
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
    }
}
