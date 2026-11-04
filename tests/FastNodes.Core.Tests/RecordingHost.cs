using System;
using System.Collections.Generic;
using System.Linq;
namespace FastNodes.Core.Tests;

public sealed class RecordingHost : IInteractionHost
{
    public int ViewportChanges, SelectionChanges;
    public List<NodeId> LastMoved = new();
    public List<(SocketId Source, SocketId Target)> ConnectRequests = new();
    public List<ConnectionId> DisconnectRequests = new();
    public List<NodeId> DeleteRequests = new();
    public PendingConnection? Pending;
    public int PendingUpdates;
    public Box? SelectionRect;
    public List<(string Kind, int Count, Vec From)> Drags = new();
    public List<(Vec Screen, HitResult Hit)> ContextRequests = new();
    public Func<SocketId, SocketId, bool> Rule = (_, _) => true;

    public void OnViewportChanged() => ViewportChanges++;
    public void OnNodesMoved(IReadOnlyList<NodeId> nodes) => LastMoved = nodes.ToList();
    public void OnSelectionChanged() => SelectionChanges++;
    public bool CanConnect(SocketId source, SocketId target) => Rule(source, target);
    public void OnConnectRequested(SocketId source, SocketId target) => ConnectRequests.Add((source, target));
    public void OnDisconnectRequested(ConnectionId connection) => DisconnectRequests.Add(connection);
    public void OnDeleteNodesRequested(IReadOnlyList<NodeId> nodes) => DeleteRequests.AddRange(nodes);
    public void OnPendingConnectionChanged(PendingConnection? pending) { Pending = pending; PendingUpdates++; }
    public void OnSelectionRectChanged(Box? worldRect) => SelectionRect = worldRect;
    public void OnDragStarted(IReadOnlyList<NodeId> nodes, IReadOnlyList<Vec> from) => Drags.Add(("start", nodes.Count, from[0]));
    public void OnDragEnded(IReadOnlyList<NodeId> nodes, IReadOnlyList<Vec> from, bool cancelled) => Drags.Add((cancelled ? "cancel" : "end", nodes.Count, from[0]));
    public void OnContextRequested(Vec screen, HitResult hit) => ContextRequests.Add((screen, hit));
    public List<Vec>? CutPath;
    public int CutPathUpdates;
    public void OnCutPathChanged(IReadOnlyList<Vec>? path) { CutPath = path?.ToList(); CutPathUpdates++; }
}
