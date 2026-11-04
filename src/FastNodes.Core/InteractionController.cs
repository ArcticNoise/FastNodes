using System;
using System.Collections.Generic;

namespace FastNodes.Core
{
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

        private readonly List<IInteractionTool> _tools = new List<IInteractionTool>();
        private IInteractionTool? _tool;
        private Vec _toolWorld;
        private EInteractionMode _mode;

        /// <summary>Where each dragged node was when the drag began, in drag order; empty when no drag ran yet.</summary>
        public IReadOnlyList<Vec> DragStartPositions => _dragStart;
        private EPointerButton _activeButton;
        private Vec _pressScreen;
        private Vec _pressWorld;
        private Viewport _panStart;
        private bool _panTravelled;
        private SocketId _origin;
        private PendingConnection? _pending;
        private readonly List<Vec> _cutPath = new List<Vec>();
        private readonly List<ConnectionId> _cutScratch = new List<ConnectionId>();

        public InteractionController(Graph graph, IInteractionHost host, InteractionOptions? options = null)
        {
            _graph = graph;
            _host = host;
            Options = options ?? new InteractionOptions();
        }

        public InteractionOptions Options { get; }
        public Viewport Viewport { get; private set; } = Viewport.Identity;
        public EInteractionMode Mode => _mode;

        /// <summary>Custom gestures, asked in order before the built-in ones on each press.</summary>
        public IList<IInteractionTool> Tools => _tools;

        /// <summary>The tool owning the current gesture, or null.</summary>
        public IInteractionTool? ActiveTool => _mode == EInteractionMode.Tool ? _tool : null;
        public IReadOnlyCollection<NodeId> SelectedNodes => _selectedNodes;
        public IReadOnlyCollection<ConnectionId> SelectedConnections => _selectedConnections;
        public PendingConnection? Pending => _pending;

        /// <summary>The nodes being dragged right now; empty unless <see cref="Mode"/> is DraggingNodes.</summary>
        public IReadOnlyList<NodeId> DraggedNodes => _mode == EInteractionMode.DraggingNodes ? _dragNodes : (IReadOnlyList<NodeId>)Array.Empty<NodeId>();

        private double WorldTolerance => Options.HitTolerance / Viewport.Zoom;

        public void SetViewport(Viewport viewport)
        {
            if (viewport == Viewport)
            {
                return;
            }
            Viewport = viewport;
            _host.OnViewportChanged();
        }

        // ---- selection API (also used by the host when a bound IsSelected changes) ----

        public bool IsSelected(NodeId node) => _selectedNodes.Contains(node);
        public bool IsSelected(ConnectionId connection) => _selectedConnections.Contains(connection);

        public void SetSelected(NodeId node, bool selected)
        {
            if (selected ? _selectedNodes.Add(node) : _selectedNodes.Remove(node))
            {
                _host.OnSelectionChanged();
            }
        }

        public void SetSelected(ConnectionId connection, bool selected)
        {
            if (selected ? _selectedConnections.Add(connection) : _selectedConnections.Remove(connection))
            {
                _host.OnSelectionChanged();
            }
        }

        public void ClearSelection()
        {
            if (_selectedNodes.Count == 0 && _selectedConnections.Count == 0)
            {
                return;
            }
            _selectedNodes.Clear();
            _selectedConnections.Clear();
            _host.OnSelectionChanged();
        }

        /// <summary>Drops handles the graph no longer contains, e.g. after the consumer removed items.</summary>
        public void Forget(NodeId node)
        {
            if (_selectedNodes.Remove(node))
            {
                _host.OnSelectionChanged();
            }
        }

        public void Forget(ConnectionId connection)
        {
            if (_selectedConnections.Remove(connection))
            {
                _host.OnSelectionChanged();
            }
        }

        // ---- input ----

        /// <returns>True when the editor consumed the press and should capture the pointer.</returns>
        public bool PointerDown(Vec screen, EPointerButton button, EInputModifiers mods)
        {
            if (_mode != EInteractionMode.Idle)
            {
                return true;
            }
            _activeButton = button;
            _pressScreen = screen;
            _pressWorld = Viewport.ScreenToWorld(screen);
            if (_tools.Count > 0 && TryBeginTool(button, mods))
            {
                return true;
            }
            // A cut starts only on empty canvas or over a wire, so Alt+click on a socket and Ctrl/Alt clicks on nodes keep working.
            if (Options.CutModifiers != EInputModifiers.None && button == Options.CutButton && (mods & Options.CutModifiers) == Options.CutModifiers
                && _graph.HitTest(_pressWorld, WorldTolerance).Kind is EHitKind.None or EHitKind.Connection)
            {
                _cutPath.Clear();
                _cutPath.Add(_pressWorld);
                _mode = EInteractionMode.Cutting;
                _host.OnCutPathChanged(_cutPath);
                return true;
            }
            if (button != EPointerButton.Left)
            {
                _panStart = Viewport;
                _panTravelled = false;
                _mode = EInteractionMode.Panning;
                return true;
            }

            HitResult hit = _graph.HitTest(_pressWorld, WorldTolerance);
            switch (hit.Kind)
            {
                case EHitKind.Socket:
                    if ((mods & EInputModifiers.Alt) != 0)
                    {
                        DisconnectSocket(hit.Socket);
                        return true;
                    }
                    BeginConnecting(hit.Socket);
                    return true;
                case EHitKind.Node:
                    PressNode(hit.Node, mods);
                    return true;
                case EHitKind.Connection:
                    if ((mods & EInputModifiers.Alt) != 0)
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

        /// <summary>
        /// Starts <paramref name="tool"/> as the active gesture without asking <see cref="Tools"/>, for example a host
        /// gesture that is not hit-tested by the graph. Returns false when another gesture is running.
        /// </summary>
        public bool BeginTool(IInteractionTool tool, Vec screen)
        {
            if (tool == null || _mode != EInteractionMode.Idle)
            {
                return false;
            }
            _pressScreen = screen;
            _pressWorld = Viewport.ScreenToWorld(screen);
            _tool = tool;
            _toolWorld = _pressWorld;
            _mode = EInteractionMode.Tool;
            return true;
        }

        /// <summary>
        /// Selects exactly <paramref name="nodes"/> and starts pressing them as a node press does, so moving the pointer
        /// drags them. Used for gestures such as dragging a group frame. Returns false when busy or given no nodes.
        /// </summary>
        public bool BeginNodeDrag(IReadOnlyList<NodeId> nodes, Vec screen, EPointerButton button)
        {
            if (_mode != EInteractionMode.Idle || nodes.Count == 0)
            {
                return false;
            }
            _activeButton = button;
            _pressScreen = screen;
            _pressWorld = Viewport.ScreenToWorld(screen);
            _selectedNodes.Clear();
            _selectedConnections.Clear();
            _dragNodes.Clear();
            _dragStart.Clear();
            for (int i = 0; i < nodes.Count; i++)
            {
                if (_selectedNodes.Add(nodes[i]))
                {
                    _dragNodes.Add(nodes[i]);
                    _dragStart.Add(_graph.GetNodeBounds(nodes[i]).Location);
                }
            }
            _host.OnSelectionChanged();
            _mode = EInteractionMode.PressingNode;
            return true;
        }

        private bool TryBeginTool(EPointerButton button, EInputModifiers mods)
        {
            HitResult hit = _graph.HitTest(_pressWorld, WorldTolerance);
            for (int i = 0; i < _tools.Count; i++)
            {
                if (_tools[i].TryBegin(hit, _pressWorld, button, mods))
                {
                    _tool = _tools[i];
                    _toolWorld = _pressWorld;
                    _mode = EInteractionMode.Tool;
                    return true;
                }
            }
            return false;
        }

        public void PointerMove(Vec screen)
        {
            Vec world = Viewport.ScreenToWorld(screen);
            switch (_mode)
            {
                case EInteractionMode.Tool:
                    _toolWorld = world;
                    _tool!.Move(world);
                    break;
                case EInteractionMode.Cutting:
                    double step = Options.DragThreshold / Viewport.Zoom;
                    if ((world - _cutPath[_cutPath.Count - 1]).LengthSquared >= step * step)
                    {
                        _cutPath.Add(world);
                        _host.OnCutPathChanged(_cutPath);
                    }
                    break;
                case EInteractionMode.Panning:
                    SetViewport(_panStart.PanBy(screen - _pressScreen));
                    if (!_panTravelled && (screen - _pressScreen).LengthSquared >= Options.DragThreshold * Options.DragThreshold)
                    {
                        _panTravelled = true;
                    }
                    break;
                case EInteractionMode.PressingNode:
                    if ((screen - _pressScreen).LengthSquared >= Options.DragThreshold * Options.DragThreshold)
                    {
                        _mode = EInteractionMode.DraggingNodes;
                        _host.OnDragStarted(_dragNodes, _dragStart);
                        DragTo(world);
                    }
                    break;
                case EInteractionMode.DraggingNodes:
                    DragTo(world);
                    break;
                case EInteractionMode.Connecting:
                    UpdatePending(world);
                    break;
                case EInteractionMode.Selecting:
                    UpdateSelectionRect(world);
                    break;
            }
        }

        public void PointerUp(Vec screen, EPointerButton button)
        {
            if (_mode == EInteractionMode.Idle || button != _activeButton)
            {
                return;
            }
            PointerMove(screen);
            switch (_mode)
            {
                case EInteractionMode.Tool:
                    EndTool(false);
                    break;
                case EInteractionMode.Cutting:
                    _mode = EInteractionMode.Idle;
                    _cutPath.Add(Viewport.ScreenToWorld(screen));
                    _host.OnCutPathChanged(null);
                    Cut(_cutPath);
                    _cutPath.Clear();
                    break;
                case EInteractionMode.Connecting:
                    PendingConnection? p = _pending;
                    EndConnecting();
                    if (p.HasValue && p.Value.CanDrop)
                    {
                        _graph.CanConnect(p.Value.Origin, p.Value.Target!.Value, Options.AllowCycles, out var s, out var t);
                        _host.OnConnectRequested(s, t);
                    }
                    break;
                case EInteractionMode.Selecting:
                    _host.OnSelectionRectChanged(null);
                    break;
                case EInteractionMode.DraggingNodes:
                    _mode = EInteractionMode.Idle;
                    _host.OnDragEnded(_dragNodes, _dragStart, false);
                    break;
                case EInteractionMode.Panning:
                    _mode = EInteractionMode.Idle;
                    if (button == EPointerButton.Right && !_panTravelled)
                    {
                        if (Viewport.Offset != _panStart.Offset)
                        {
                            SetViewport(_panStart);
                        }
                        RequestContext(screen);
                    }
                    break;
            }
            _mode = EInteractionMode.Idle;
        }

        /// <summary>
        /// Raises a context request for what lies at a screen point, as a right click there does. A node that is not selected
        /// becomes the only selection first, so a command run from its menu acts on it.
        /// </summary>
        public void RequestContext(Vec screen)
        {
            HitResult hit = _graph.HitTest(Viewport.ScreenToWorld(screen), WorldTolerance);
            if (hit.Kind == EHitKind.Node && !_selectedNodes.Contains(hit.Node))
            {
                _selectedNodes.Clear();
                _selectedConnections.Clear();
                _selectedNodes.Add(hit.Node);
                _host.OnSelectionChanged();
            }
            else if (hit.Kind == EHitKind.Connection && !_selectedConnections.Contains(hit.Connection))
            {
                _selectedNodes.Clear();
                _selectedConnections.Clear();
                _selectedConnections.Add(hit.Connection);
                _host.OnSelectionChanged();
            }
            _host.OnContextRequested(screen, hit);
        }

        /// <summary>What lies at a screen point, with the same tolerance a press uses.</summary>
        public HitResult HitTest(Vec screen) => _graph.HitTest(Viewport.ScreenToWorld(screen), WorldTolerance);

        public void Wheel(Vec screen, double delta)
        {
            SetViewport(Viewport.ZoomAt(screen, Viewport.WheelFactor(delta), Options.MinZoom, Options.MaxZoom));
        }

        /// <returns>True when the key did something.</returns>
        public bool KeyDown(EEditorKey key)
        {
            switch (key)
            {
                case EEditorKey.Escape:
                    return Cancel();
                case EEditorKey.SelectAll:
                    if (_mode != EInteractionMode.Idle)
                    {
                        return false;
                    }
                    Box? all = _graph.ContentBounds();
                    if (!all.HasValue)
                    {
                        return false;
                    }
                    _queryScratch.Clear();
                    _graph.QueryNodes(all.Value, _queryScratch);
                    int before = _selectedNodes.Count;
                    _selectedNodes.UnionWith(_queryScratch);
                    if (_selectedNodes.Count != before)
                    {
                        _host.OnSelectionChanged();
                    }
                    return true;
                case EEditorKey.Delete:
                    if (_mode != EInteractionMode.Idle)
                    {
                        return false;
                    }
                    bool any = false;
                    if (_selectedConnections.Count > 0)
                    {
                        foreach (var c in new List<ConnectionId>(_selectedConnections))
                        {
                            _host.OnDisconnectRequested(c);
                        }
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

        private void EndTool(bool cancelled)
        {
            var tool = _tool!;
            _tool = null;
            _mode = EInteractionMode.Idle;
            tool.End(_toolWorld, cancelled);
        }

        /// <summary>
        /// Disconnects every connection the world-space polyline <paramref name="worldPath"/> crosses, through
        /// <see cref="IInteractionHost.OnDisconnectRequested"/>. Returns how many were requested.
        /// </summary>
        public int Cut(IReadOnlyList<Vec> worldPath)
        {
            _cutScratch.Clear();
            _graph.ConnectionsCrossing(worldPath, _cutScratch);
            var found = new List<ConnectionId>(_cutScratch);
            foreach (var c in found)
            {
                _selectedConnections.Remove(c);
                _host.OnDisconnectRequested(c);
            }
            return found.Count;
        }

        /// <summary>Requests a disconnect of every connection of <paramref name="socket"/>. Returns how many.</summary>
        public int DisconnectSocket(SocketId socket)
        {
            var conns = new List<int>(_graph.ConnectionsOfSocketRaw(socket));
            foreach (int c in conns)
            {
                _selectedConnections.Remove(new ConnectionId(c));
                _host.OnDisconnectRequested(new ConnectionId(c));
            }
            return conns.Count;
        }

        /// <summary>Aborts the current gesture and restores what it changed. Returns false when idle.</summary>
        public bool Cancel()
        {
            switch (_mode)
            {
                case EInteractionMode.Idle:
                    return false;
                case EInteractionMode.Tool:
                    EndTool(true);
                    break;
                case EInteractionMode.Cutting:
                    _cutPath.Clear();
                    _host.OnCutPathChanged(null);
                    break;
                case EInteractionMode.DraggingNodes:
                    for (int i = 0; i < _dragNodes.Count; i++)
                    {
                        _graph.MoveNode(_dragNodes[i], _dragStart[i]);
                    }
                    _host.OnNodesMoved(_dragNodes);
                    _mode = EInteractionMode.Idle;
                    _host.OnDragEnded(_dragNodes, _dragStart, true);
                    break;
                case EInteractionMode.Panning:
                    SetViewport(_panStart);
                    break;
                case EInteractionMode.Connecting:
                    EndConnecting();
                    break;
                case EInteractionMode.Selecting:
                    _selectedNodes.Clear();
                    _selectedNodes.UnionWith(_selectionBaseline);
                    _host.OnSelectionChanged();
                    _host.OnSelectionRectChanged(null);
                    break;
            }
            _mode = EInteractionMode.Idle;
            return true;
        }

        // ---- gestures ----

        private void PressNode(NodeId node, EInputModifiers mods)
        {
            bool toggle = (mods & EInputModifiers.Control) != 0;
            bool add = (mods & EInputModifiers.Shift) != 0;
            if (toggle)
            {
                if (!_selectedNodes.Remove(node))
                {
                    _selectedNodes.Add(node);
                }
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
                _mode = EInteractionMode.Idle;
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
            _mode = EInteractionMode.PressingNode;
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
            for (int i = 0; i < _dragNodes.Count; i++)
            {
                moved |= _graph.MoveNode(_dragNodes[i], _dragStart[i] + delta);
            }
            if (moved)
            {
                _host.OnNodesMoved(_dragNodes);
            }
        }

        private void PressConnection(ConnectionId connection, EInputModifiers mods)
        {
            if ((mods & EInputModifiers.Control) != 0)
            {
                if (!_selectedConnections.Remove(connection))
                {
                    _selectedConnections.Add(connection);
                }
            }
            else
            {
                if ((mods & EInputModifiers.Shift) == 0)
                {
                    _selectedNodes.Clear();
                    _selectedConnections.Clear();
                }
                _selectedConnections.Add(connection);
            }
            _host.OnSelectionChanged();
            _mode = EInteractionMode.Idle;
        }

        private void BeginSelecting(EInputModifiers mods)
        {
            _selectionBaseline.Clear();
            if ((mods & (EInputModifiers.Shift | EInputModifiers.Control)) != 0)
            {
                _selectionBaseline.UnionWith(_selectedNodes);
            }
            else
            {
                ClearSelection();
            }
            _mode = EInteractionMode.Selecting;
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
            _mode = EInteractionMode.Connecting;
            UpdatePending(_pressWorld);
        }

        private void UpdatePending(Vec world)
        {
            SocketId? target = _graph.SocketAt(world, WorldTolerance);
            if (target == _origin)
            {
                target = null;
            }
            EConnectVerdict verdict = EConnectVerdict.Allowed;
            Vec end = world;
            bool originIsInput = _graph.GetSocketDirection(_origin) == ESocketDirection.Input;
            if (target.HasValue)
            {
                verdict = _graph.CanConnect(_origin, target.Value, Options.AllowCycles, out var s, out var t);
                if (verdict == EConnectVerdict.Allowed && !_host.CanConnect(s, t))
                {
                    verdict = EConnectVerdict.RejectedByHost;
                }
                end = _graph.GetSocketPosition(target.Value);
                originIsInput = t == _origin;
            }
            Vec start = _graph.GetSocketPosition(_origin);
            Vec oh = _graph.GetSocketHeading(_origin);
            Vec eh = target.HasValue ? _graph.GetSocketHeading(target.Value) : Vec.Zero;
            CubicBezier curve = originIsInput
                ? CubicBezier.Connection(end, eh, start, oh, _graph.Curvature)
                : CubicBezier.Connection(start, oh, end, eh, _graph.Curvature);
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
