using System;
using System.Collections.Generic;

namespace FastNodes.Core
{
    public enum PointerButton { Left, Middle, Right }

    [Flags]
    public enum InputModifiers { None = 0, Shift = 1, Control = 2, Alt = 4 }

    public enum EditorKey { Delete, Escape, SelectAll }

    public enum InteractionMode
    {
        Idle,
        /// <summary>Button is down on a node but has not moved past the drag threshold.</summary>
        PressingNode,
        DraggingNodes,
        Panning,
        Connecting,
        Selecting,
    }

    /// <summary>Tunables. Distances are in screen pixels so they feel the same at every zoom.</summary>
    public sealed class InteractionOptions
    {
        public double MinZoom { get; set; } = 0.1;
        public double MaxZoom { get; set; } = 4;
        public double DragThreshold { get; set; } = 3;
        public double HitTolerance { get; set; } = 4;
        /// <summary>World-unit grid that dragged nodes snap to. 0 disables snapping.</summary>
        public double GridSnap { get; set; }
        public bool AllowCycles { get; set; } = true;
    }

    /// <summary>The rubber-band curve shown while the user drags from a socket.</summary>
    public readonly struct PendingConnection
    {
        public readonly SocketId Origin;
        public readonly SocketId? Target;
        public readonly ConnectVerdict Verdict;
        public readonly CubicBezier Curve;

        public PendingConnection(SocketId origin, SocketId? target, ConnectVerdict verdict, CubicBezier curve)
        {
            Origin = origin;
            Target = target;
            Verdict = verdict;
            Curve = curve;
        }

        public bool CanDrop => Target.HasValue && Verdict == ConnectVerdict.Allowed;
    }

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

    /// <summary>
    /// Pointer and keyboard state machine. Takes screen-space input, hit-tests against the <see cref="Graph"/>,
    /// and drives viewport, selection, drag, connect, and rubber-band selection. No UI framework types.
    /// </summary>
    public sealed class InteractionController
    {
        private readonly Graph _graph;
        private readonly IInteractionHost _host;
        private readonly HashSet<NodeId> _selectedNodes = new HashSet<NodeId>();
        private readonly HashSet<ConnectionId> _selectedConnections = new HashSet<ConnectionId>();
        private readonly List<NodeId> _dragNodes = new List<NodeId>();
        private readonly List<Vec> _dragStart = new List<Vec>();
        private readonly List<NodeId> _queryScratch = new List<NodeId>();
        private readonly HashSet<NodeId> _selectionBaseline = new HashSet<NodeId>();
        private readonly HashSet<NodeId> _nextSelection = new HashSet<NodeId>();

        private InteractionMode _mode;

        /// <summary>Where each dragged node was when the drag began, in drag order; empty when no drag ran yet.</summary>
        public IReadOnlyList<Vec> DragStartPositions => _dragStart;
        private PointerButton _activeButton;
        private Vec _pressScreen;
        private Vec _pressWorld;
        private Viewport _panStart;
        private SocketId _origin;
        private PendingConnection? _pending;

        public InteractionController(Graph graph, IInteractionHost host, InteractionOptions? options = null)
        {
            _graph = graph;
            _host = host;
            Options = options ?? new InteractionOptions();
        }

        public InteractionOptions Options { get; }
        public Viewport Viewport { get; private set; } = Viewport.Identity;
        public InteractionMode Mode => _mode;
        public IReadOnlyCollection<NodeId> SelectedNodes => _selectedNodes;
        public IReadOnlyCollection<ConnectionId> SelectedConnections => _selectedConnections;
        public PendingConnection? Pending => _pending;

        /// <summary>The nodes being dragged right now; empty unless <see cref="Mode"/> is DraggingNodes.</summary>
        public IReadOnlyList<NodeId> DraggedNodes => _mode == InteractionMode.DraggingNodes ? _dragNodes : (IReadOnlyList<NodeId>)Array.Empty<NodeId>();

        private double WorldTolerance => Options.HitTolerance / Viewport.Zoom;

        public void SetViewport(Viewport viewport)
        {
            if (viewport == Viewport) return;
            Viewport = viewport;
            _host.OnViewportChanged();
        }

        // ---- selection API (also used by the host when a bound IsSelected changes) ----

        public bool IsSelected(NodeId node) => _selectedNodes.Contains(node);
        public bool IsSelected(ConnectionId connection) => _selectedConnections.Contains(connection);

        public void SetSelected(NodeId node, bool selected)
        {
            if (selected ? _selectedNodes.Add(node) : _selectedNodes.Remove(node)) _host.OnSelectionChanged();
        }

        public void SetSelected(ConnectionId connection, bool selected)
        {
            if (selected ? _selectedConnections.Add(connection) : _selectedConnections.Remove(connection)) _host.OnSelectionChanged();
        }

        public void ClearSelection()
        {
            if (_selectedNodes.Count == 0 && _selectedConnections.Count == 0) return;
            _selectedNodes.Clear();
            _selectedConnections.Clear();
            _host.OnSelectionChanged();
        }

        /// <summary>Drops handles the graph no longer contains, e.g. after the consumer removed items.</summary>
        public void Forget(NodeId node)
        {
            if (_selectedNodes.Remove(node)) _host.OnSelectionChanged();
        }

        public void Forget(ConnectionId connection)
        {
            if (_selectedConnections.Remove(connection)) _host.OnSelectionChanged();
        }

        // ---- input ----

        /// <returns>True when the editor consumed the press and should capture the pointer.</returns>
        public bool PointerDown(Vec screen, PointerButton button, InputModifiers mods)
        {
            if (_mode != InteractionMode.Idle) return true;
            _activeButton = button;
            _pressScreen = screen;
            _pressWorld = Viewport.ScreenToWorld(screen);
            if (button != PointerButton.Left)
            {
                _panStart = Viewport;
                _mode = InteractionMode.Panning;
                return true;
            }

            HitResult hit = _graph.HitTest(_pressWorld, WorldTolerance);
            switch (hit.Kind)
            {
                case HitKind.Socket:
                    if ((mods & InputModifiers.Alt) != 0)
                    {
                        var conns = new List<int>(_graph.ConnectionsOfSocketRaw(hit.Socket));
                        foreach (int c in conns) _host.OnDisconnectRequested(new ConnectionId(c));
                        return true;
                    }
                    BeginConnecting(hit.Socket);
                    return true;
                case HitKind.Node:
                    PressNode(hit.Node, mods);
                    return true;
                case HitKind.Connection:
                    if ((mods & InputModifiers.Alt) != 0)
                    {
                        _host.OnDisconnectRequested(hit.Connection);
                        return true;
                    }
                    PressConnection(hit.Connection, mods);
                    return true;
                default:
                    BeginSelecting(mods);
                    return true;
            }
        }

        public void PointerMove(Vec screen)
        {
            Vec world = Viewport.ScreenToWorld(screen);
            switch (_mode)
            {
                case InteractionMode.Panning:
                    SetViewport(_panStart.PanBy(screen - _pressScreen));
                    break;
                case InteractionMode.PressingNode:
                    if ((screen - _pressScreen).LengthSquared >= Options.DragThreshold * Options.DragThreshold)
                    {
                        _mode = InteractionMode.DraggingNodes;
                        DragTo(world);
                    }
                    break;
                case InteractionMode.DraggingNodes:
                    DragTo(world);
                    break;
                case InteractionMode.Connecting:
                    UpdatePending(world);
                    break;
                case InteractionMode.Selecting:
                    UpdateSelectionRect(world);
                    break;
            }
        }

        public void PointerUp(Vec screen, PointerButton button)
        {
            if (_mode == InteractionMode.Idle || button != _activeButton) return;
            PointerMove(screen);
            switch (_mode)
            {
                case InteractionMode.Connecting:
                    PendingConnection? p = _pending;
                    EndConnecting();
                    if (p.HasValue && p.Value.CanDrop)
                    {
                        _graph.CanConnect(p.Value.Origin, p.Value.Target!.Value, Options.AllowCycles, out var s, out var t);
                        _host.OnConnectRequested(s, t);
                    }
                    break;
                case InteractionMode.Selecting:
                    _host.OnSelectionRectChanged(null);
                    break;
            }
            _mode = InteractionMode.Idle;
        }

        public void Wheel(Vec screen, double delta)
        {
            SetViewport(Viewport.ZoomAt(screen, Viewport.WheelFactor(delta), Options.MinZoom, Options.MaxZoom));
        }

        /// <returns>True when the key did something.</returns>
        public bool KeyDown(EditorKey key)
        {
            switch (key)
            {
                case EditorKey.Escape:
                    return Cancel();
                case EditorKey.SelectAll:
                    if (_mode != InteractionMode.Idle) return false;
                    Box? all = _graph.ContentBounds();
                    if (!all.HasValue) return false;
                    _queryScratch.Clear();
                    _graph.QueryNodes(all.Value, _queryScratch);
                    int before = _selectedNodes.Count;
                    _selectedNodes.UnionWith(_queryScratch);
                    if (_selectedNodes.Count != before) _host.OnSelectionChanged();
                    return true;
                case EditorKey.Delete:
                    if (_mode != InteractionMode.Idle) return false;
                    bool any = false;
                    if (_selectedConnections.Count > 0)
                    {
                        foreach (var c in new List<ConnectionId>(_selectedConnections)) _host.OnDisconnectRequested(c);
                        any = true;
                    }
                    if (_selectedNodes.Count > 0)
                    {
                        _host.OnDeleteNodesRequested(new List<NodeId>(_selectedNodes));
                        any = true;
                    }
                    return any;
            }
            return false;
        }

        /// <summary>Aborts the current gesture and restores what it changed. Returns false when idle.</summary>
        public bool Cancel()
        {
            switch (_mode)
            {
                case InteractionMode.Idle:
                    return false;
                case InteractionMode.DraggingNodes:
                    for (int i = 0; i < _dragNodes.Count; i++) _graph.MoveNode(_dragNodes[i], _dragStart[i]);
                    _host.OnNodesMoved(_dragNodes);
                    break;
                case InteractionMode.Panning:
                    SetViewport(_panStart);
                    break;
                case InteractionMode.Connecting:
                    EndConnecting();
                    break;
                case InteractionMode.Selecting:
                    _selectedNodes.Clear();
                    _selectedNodes.UnionWith(_selectionBaseline);
                    _host.OnSelectionChanged();
                    _host.OnSelectionRectChanged(null);
                    break;
            }
            _mode = InteractionMode.Idle;
            return true;
        }

        // ---- gestures ----

        private void PressNode(NodeId node, InputModifiers mods)
        {
            bool toggle = (mods & InputModifiers.Control) != 0;
            bool add = (mods & InputModifiers.Shift) != 0;
            if (toggle)
            {
                if (!_selectedNodes.Remove(node)) _selectedNodes.Add(node);
                _host.OnSelectionChanged();
            }
            else if (!_selectedNodes.Contains(node))
            {
                if (!add)
                {
                    _selectedNodes.Clear();
                    _selectedConnections.Clear();
                }
                _selectedNodes.Add(node);
                _host.OnSelectionChanged();
            }

            _dragNodes.Clear();
            _dragStart.Clear();
            if (!_selectedNodes.Contains(node))
            {
                _mode = InteractionMode.Idle;
                return;
            }
            _graph.BringToFront(node);
            foreach (NodeId n in _selectedNodes)
            {
                _dragNodes.Add(n);
                _dragStart.Add(_graph.GetNodeBounds(n).Location);
            }
            // The pressed node leads snapping, so keep it first.
            int lead = _dragNodes.IndexOf(node);
            (_dragNodes[0], _dragNodes[lead]) = (_dragNodes[lead], _dragNodes[0]);
            (_dragStart[0], _dragStart[lead]) = (_dragStart[lead], _dragStart[0]);
            _mode = InteractionMode.PressingNode;
        }

        private void DragTo(Vec world)
        {
            Vec delta = world - _pressWorld;
            double snap = Options.GridSnap;
            if (snap > 0)
            {
                Vec lead = _dragStart[0] + delta;
                Vec snapped = new Vec(Math.Round(lead.X / snap) * snap, Math.Round(lead.Y / snap) * snap);
                delta = snapped - _dragStart[0];
            }
            bool moved = false;
            for (int i = 0; i < _dragNodes.Count; i++) moved |= _graph.MoveNode(_dragNodes[i], _dragStart[i] + delta);
            if (moved) _host.OnNodesMoved(_dragNodes);
        }

        private void PressConnection(ConnectionId connection, InputModifiers mods)
        {
            if ((mods & InputModifiers.Control) != 0)
            {
                if (!_selectedConnections.Remove(connection)) _selectedConnections.Add(connection);
            }
            else
            {
                if ((mods & InputModifiers.Shift) == 0)
                {
                    _selectedNodes.Clear();
                    _selectedConnections.Clear();
                }
                _selectedConnections.Add(connection);
            }
            _host.OnSelectionChanged();
            _mode = InteractionMode.Idle;
        }

        private void BeginSelecting(InputModifiers mods)
        {
            _selectionBaseline.Clear();
            if ((mods & (InputModifiers.Shift | InputModifiers.Control)) != 0) _selectionBaseline.UnionWith(_selectedNodes);
            else ClearSelection();
            _mode = InteractionMode.Selecting;
        }

        private void UpdateSelectionRect(Vec world)
        {
            Box rect = Box.FromCorners(_pressWorld, world);
            _queryScratch.Clear();
            _graph.QueryNodes(rect, _queryScratch);
            _nextSelection.Clear();
            _nextSelection.UnionWith(_selectionBaseline);
            _nextSelection.UnionWith(_queryScratch);
            if (!_selectedNodes.SetEquals(_nextSelection))
            {
                _selectedNodes.Clear();
                _selectedNodes.UnionWith(_nextSelection);
                _host.OnSelectionChanged();
            }
            _host.OnSelectionRectChanged(rect);
        }

        private void BeginConnecting(SocketId origin)
        {
            _origin = origin;
            _mode = InteractionMode.Connecting;
            UpdatePending(_pressWorld);
        }

        private void UpdatePending(Vec world)
        {
            SocketId? target = _graph.SocketAt(world, WorldTolerance);
            if (target == _origin) target = null;
            ConnectVerdict verdict = ConnectVerdict.Allowed;
            Vec end = world;
            bool originIsInput = _graph.GetSocketDirection(_origin) == SocketDirection.Input;
            if (target.HasValue)
            {
                verdict = _graph.CanConnect(_origin, target.Value, Options.AllowCycles, out var s, out var t);
                if (verdict == ConnectVerdict.Allowed && !_host.CanConnect(s, t)) verdict = ConnectVerdict.RejectedByHost;
                end = _graph.GetSocketPosition(target.Value);
                originIsInput = t == _origin;
            }
            Vec start = _graph.GetSocketPosition(_origin);
            CubicBezier curve = originIsInput
                ? CubicBezier.Connection(end, start, _graph.Curvature)
                : CubicBezier.Connection(start, end, _graph.Curvature);
            _pending = new PendingConnection(_origin, target, verdict, curve);
            _host.OnPendingConnectionChanged(_pending);
        }

        private void EndConnecting()
        {
            _pending = null;
            _host.OnPendingConnectionChanged(null);
        }
    }
}
