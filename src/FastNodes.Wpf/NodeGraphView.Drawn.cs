using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using FastNodes.Core;

namespace FastNodes
{
    // Drawn nodes: every item has a record and a graph node; only the nodes that need one get a container.
    public partial class NodeGraphView
    {
        public const string PartNodes = "PART_Nodes";

        private readonly Dictionary<object, NodeRec> _recByItem = new Dictionary<object, NodeRec>(RefComparer.Instance);
        private readonly List<NodeRec?> _recs = new List<NodeRec?>();
        private readonly HashSet<NodeRec> _realized = new HashSet<NodeRec>();
        private readonly HashSet<int> _describedSockets = new HashSet<int>();
        private readonly RealizationTracker _tracker = new RealizationTracker();
        private readonly HashSet<NodeId> _wanted = new HashSet<NodeId>();
        private readonly List<NodeId> _viewNodes = new List<NodeId>();
        private readonly List<NodeRec> _recScratch = new List<NodeRec>();
        private NodeDrawingLayer? _nodeLayer;
        private NodeCanvas? _nodesHost;
        private MemberPath? _locPath, _selPath;
        private NodeDrawContext? _drawCtx;
        private DispatcherTimer? _lingerTimer;
        private NodeId? _hover;
        private ERealizeReason _hoverReason;
        private bool _derealizing, _realizeDirty, _recsDirty, _zoomRealizing;
        private int _shownCount;
        private int _imageCount;

        #region Dependency properties

        public static readonly DependencyProperty NodeDrawerProperty = DependencyProperty.Register(
            nameof(NodeDrawer), typeof(INodeDrawer), typeof(NodeGraphView),
            new PropertyMetadata(null, (d, e) => ((NodeGraphView)d).OnDrawingModeChanged()));

        /// <summary>
        /// Draws idle nodes instead of creating their controls. Needs <see cref="NodeLocationPath"/>. A node gets its control
        /// while hovered or near the cursor, selected (up to <see cref="RealizeSelectedLimit"/> nodes), focused, or zoomed past
        /// <see cref="RealizeZoomThreshold"/>, and keeps it <see cref="RealizeLingerMs"/> after.
        /// </summary>
        public INodeDrawer? NodeDrawer
        {
            get => (INodeDrawer?)GetValue(NodeDrawerProperty);
            set => SetValue(NodeDrawerProperty, value);
        }

        public static readonly DependencyProperty DrawIdleNodesProperty = DependencyProperty.Register(
            nameof(DrawIdleNodes), typeof(bool), typeof(NodeGraphView),
            new PropertyMetadata(false, (d, e) => ((NodeGraphView)d).OnDrawingModeChanged()));

        /// <summary>
        /// Draws idle nodes the <see cref="NodeDrawer"/> does not describe (or every node, without one) from a snapshot of
        /// their control: each node is created once, captured with <see cref="RenderTargetBitmap"/>, then dropped. Any change
        /// the item reports, other than its location, takes a new snapshot. Needs <see cref="NodeLocationPath"/>.
        /// </summary>
        public bool DrawIdleNodes
        {
            get => (bool)GetValue(DrawIdleNodesProperty);
            set => SetValue(DrawIdleNodesProperty, value);
        }

        public static readonly DependencyProperty NodeLocationPathProperty = DependencyProperty.Register(
            nameof(NodeLocationPath), typeof(string), typeof(NodeGraphView),
            new PropertyMetadata(null, (d, e) => ((NodeGraphView)d).OnDrawingModeChanged()));

        /// <summary>Path from a node item to its <see cref="Point"/> location, the same one the container's Location binds to.</summary>
        public string? NodeLocationPath
        {
            get => (string?)GetValue(NodeLocationPathProperty);
            set => SetValue(NodeLocationPathProperty, value);
        }

        public static readonly DependencyProperty NodeSelectedPathProperty = DependencyProperty.Register(
            nameof(NodeSelectedPath), typeof(string), typeof(NodeGraphView),
            new PropertyMetadata(null, (d, e) => ((NodeGraphView)d).OnDrawingModeChanged()));

        /// <summary>Optional path from a node item to its bool selection, the same one the container's IsSelected binds to.</summary>
        public string? NodeSelectedPath
        {
            get => (string?)GetValue(NodeSelectedPathProperty);
            set => SetValue(NodeSelectedPathProperty, value);
        }

        public static readonly DependencyProperty RealizeZoomThresholdProperty = DependencyProperty.Register(
            nameof(RealizeZoomThreshold), typeof(double), typeof(NodeGraphView),
            new PropertyMetadata(double.PositiveInfinity, (d, e) => ((NodeGraphView)d).MarkRealize()), IsZoomThreshold);

        /// <summary>
        /// At this zoom or above every node in view gets its control. Default: never (positive infinity).
        /// At your own risk: a low value realizes a WPF control for every node in view, which costs layout, memory and frame
        /// time on large graphs. Must not be NaN or negative; setting either throws <see cref="ArgumentException"/>.
        /// </summary>
        public double RealizeZoomThreshold
        {
            get => (double)GetValue(RealizeZoomThresholdProperty);
            set => SetValue(RealizeZoomThresholdProperty, value);
        }

        public static readonly DependencyProperty RealizeLingerMsProperty = DependencyProperty.Register(
            nameof(RealizeLingerMs), typeof(double), typeof(NodeGraphView),
            new PropertyMetadata(400.0, (d, e) => { var ed = (NodeGraphView)d; ed._tracker.LingerMs = (double)e.NewValue; ed.MarkRealize(); }));

        /// <summary>How long a node keeps its control after the last reason for it ends, so a passing cursor does not churn.</summary>
        public double RealizeLingerMs
        {
            get => (double)GetValue(RealizeLingerMsProperty);
            set => SetValue(RealizeLingerMsProperty, value);
        }

        public static readonly DependencyProperty OverviewZoomProperty = DependencyProperty.Register(
            nameof(OverviewZoom), typeof(double), typeof(NodeGraphView),
            new PropertyMetadata(DefaultOverviewZoom, (d, e) => ((NodeGraphView)d).MarkCull()), IsZoomThreshold);

        /// <summary>Default of <see cref="OverviewZoom"/>.</summary>
        public const double DefaultOverviewZoom = 0.16;

        /// <summary>
        /// Below this zoom a <see cref="NodeDrawer"/> that is an <see cref="INodeOverviewDrawer"/> draws idle nodes with
        /// <see cref="INodeOverviewDrawer.DrawOverview"/> instead of the full node. 0 turns the overview look off. The default
        /// 0.16 keeps the full look down to about a sixth of full size; a fitted 10 000-node scene (zoom 0.1) stays in the
        /// overview look.
        /// At your own risk: a lower value draws and images the full node at zooms where it is a few pixels wide, which on large
        /// graphs costs memory and long frames while zooming and panning; the default was chosen by measurement. Must not be NaN
        /// or negative; setting either throws <see cref="ArgumentException"/>.
        /// </summary>
        public double OverviewZoom
        {
            get => (double)GetValue(OverviewZoomProperty);
            set => SetValue(OverviewZoomProperty, value);
        }

        public static readonly DependencyProperty LabelZoomProperty = DependencyProperty.Register(
            nameof(LabelZoom), typeof(double), typeof(NodeGraphView),
            new PropertyMetadata(DefaultLabelZoom, (d, e) => ((NodeGraphView)d).MarkCull()), IsZoomThreshold);

        /// <summary>Default of <see cref="LabelZoom"/>.</summary>
        public const double DefaultLabelZoom = 0.3;

        /// <summary>A zoom threshold: any non-negative number, positive infinity included; not NaN.</summary>
        private static bool IsZoomThreshold(object value) => value is double d && d >= 0;

        /// <summary>
        /// Below this zoom (and at or above <see cref="OverviewZoom"/>) a <see cref="NodeDrawer"/> that supports
        /// <see cref="EDetailLevel.NoText"/> through <see cref="INodeDetailDrawer"/> draws idle nodes without text. Hover, a near
        /// socket or a selection then does not realize a node, as in the overview. With an <see cref="INodeOverviewDrawer"/>, a
        /// node not imaged yet below this zoom shows its overview look until its image is ready. 0 turns both off.
        /// At your own risk, like <see cref="OverviewZoom"/>. Must not be NaN or negative; setting either throws
        /// <see cref="ArgumentException"/>.
        /// </summary>
        public double LabelZoom
        {
            get => (double)GetValue(LabelZoomProperty);
            set => SetValue(LabelZoomProperty, value);
        }

        /// <summary>Selected nodes get controls while at most this many are selected; past it they stay drawn.</summary>
        public int RealizeSelectedLimit { get; set; } = 16;

        #endregion

        #region Public

        /// <summary>Node containers that exist now.</summary>
        public int RealizedNodeCount => NodesHost?.Children.Count ?? 0;

        /// <summary>Nodes shown by their drawing (no control, or a control not rendered yet).</summary>
        public int DrawnNodeCount => _shownCount;

        /// <summary>
        /// Describes and redraws one drawn item again, or all of them. Call it when a change the item does not report alters
        /// its look, size or sockets, such as a port added to or removed from a collection.
        /// </summary>
        public void InvalidateNodeDrawing(object? item = null)
        {
            if (item != null)
            {
                if (_recByItem.TryGetValue(item, out var r))
                {
                    Redescribe(r);
                    MarkStale(r);
                }
            }
            else
            {
                foreach (var r in _recByItem.Values)
                {
                    Redescribe(r);
                    MarkStale(r);
                }
            }
            _cullDirty = true;
            Schedule();
        }

        #endregion

        internal NodeCanvas? NodesHost
        {
            get => _nodesHost;
            set
            {
                if (_nodesHost == value)
                {
                    return;
                }
                _nodesHost = value;
                _recsDirty = true;
                MarkRealize();
            }
        }

        /// <summary>Whether items get containers lazily; otherwise the canvas realizes every item, as before.</summary>
        internal bool DrawingActive => (NodeDrawer != null || DrawIdleNodes) && _locPath != null && _nodeLayer != null;

        internal bool RealizesAllNodes => !DrawingActive;

        private void MarkRealize()
        {
            _realizeDirty = true;
            Schedule();
        }

        private void SetNodeLayer(NodeDrawingLayer? layer)
        {
            if (_nodeLayer == layer)
            {
                return;
            }
            _nodeLayer = layer;
            OnDrawingModeChanged();
        }

        private void OnDrawingModeChanged()
        {
            _locPath = string.IsNullOrWhiteSpace(NodeLocationPath) ? null : new MemberPath(NodeLocationPath!);
            _selPath = string.IsNullOrWhiteSpace(NodeSelectedPath) ? null : new MemberPath(NodeSelectedPath!);
            _recScratch.Clear();
            foreach (var r in _recByItem.Values)
            {
                if (r.C == null)
                {
                    _recScratch.Add(r);
                }
            }
            foreach (var r in _recScratch)
            {
                RemoveRec(r, r.Id);
            }
            _recScratch.Clear();
            foreach (var r in _recByItem.Values)
            {
                r.V = null;
                r.Sel = null;
                r.Badge = null;
                r.Host = null;
                r.Shown = false;
            }
            _shownCount = 0;
            _imageCount = 0;
            _nodeLayer?.Clear();
            _tracker.ClearReason((ERealizeReason)0x7FFFFFFF, 0);
            _hover = null;
            // Containers come back through the generator in the new mode (all of them, or only the wanted ones).
            if (Items.Count > 0)
            {
                Items.Refresh();
            }
            _recsDirty = true;
            MarkRealize();
        }

        protected override void OnItemsChanged(NotifyCollectionChangedEventArgs e)
        {
            base.OnItemsChanged(e);
            RaiseNodeItems(e);
            if (!DrawingActive)
            {
                return;
            }
            switch (e.Action)
            {
                case NotifyCollectionChangedAction.Add:
                    foreach (var item in e.NewItems!)
                    {
                        if (item != null)
                        {
                            EnsureRec(item, null);
                        }
                    }
                    break;
                case NotifyCollectionChangedAction.Remove:
                    foreach (var item in e.OldItems!)
                    {
                        RemoveDrawnItem(item);
                    }
                    break;
                case NotifyCollectionChangedAction.Replace:
                    foreach (var item in e.OldItems!)
                    {
                        RemoveDrawnItem(item);
                    }
                    foreach (var item in e.NewItems!)
                    {
                        if (item != null)
                        {
                            EnsureRec(item, null);
                        }
                    }
                    break;
                case NotifyCollectionChangedAction.Move:
                    break;
                default:
                    _recsDirty = true;
                    break;
            }
            MarkRealize();
        }

        private void RemoveDrawnItem(object? item)
        {
            // A realized item goes when the generator clears its container.
            if (item != null && _recByItem.TryGetValue(item, out var r) && r.C == null)
            {
                RemoveRec(r, r.Id);
            }
        }

        private void SyncRecs()
        {
            _recsDirty = false;
            var present = new HashSet<object>(RefComparer.Instance);
            foreach (var item in Items)
            {
                if (item != null)
                {
                    present.Add(item);
                }
            }
            _recScratch.Clear();
            foreach (var r in _recByItem.Values)
            {
                if (r.C == null && !present.Contains(r.Item))
                {
                    _recScratch.Add(r);
                }
            }
            foreach (var r in _recScratch)
            {
                RemoveRec(r, r.Id);
            }
            _recScratch.Clear();
            foreach (var item in present)
            {
                EnsureRec(item, null);
            }
        }

        internal NodeRec? RecOf(NodeId id) => id.Value >= 0 && id.Value < _recs.Count ? _recs[id.Value] : null;

        private Point ReadLocation(object item) => _locPath?.GetValue(item) is Point p ? p : default;

        /// <summary>The item's record and graph node, created once per item; Prepare and the item sync both call it.</summary>
        internal NodeRec EnsureRec(object item, Point? location)
        {
            if (_recByItem.TryGetValue(item, out var r))
            {
                return r;
            }
            bool active = DrawingActive;
            NodeLayout? layout = active ? NodeDrawer?.Describe(item) : null;
            Point p = location ?? ReadLocation(item);
            var id = _graph.AddNode(new Box(p.X, p.Y, layout?.Size.X ?? 0, layout?.Size.Y ?? 0));
            r = new NodeRec { Id = id, Item = item, Layout = layout };
            _graph.SetNodeAngle(id, RerouteAngle(item));
            SetAt(_recs, id.Value, r);
            _recByItem[item] = r;
            RaiseGraphNodesChanged();
            if (layout != null)
            {
                foreach (var spec in layout.Sockets)
                {
                    var sid = _graph.AddSocket(id, spec.Direction, SpecAnchor(item, layout, spec), spec.Radius);
                    ApplyRerouteHeading(sid, item);
                    SetAt(_sockets, sid.Value, null);
                    SetAt(_socketItems, sid.Value, spec.Identity);
                    _socketIdByItem[spec.Identity] = sid;
                    _describedSockets.Add(sid.Value);
                    ResolveWaiting(spec.Identity);
                }
                Subscribe(r);
            }
            if (active)
            {
                if (_selPath?.GetValue(item) is true && !_ctl.IsSelected(id))
                {
                    _ctl.SetSelected(id, true);
                }
                if (layout == null)
                {
                    _tracker.Set(id, ERealizeReason.Pinned, true, NowMs());
                }
                if (_live.Contains(item))
                {
                    _tracker.Set(id, ERealizeReason.Live, true, NowMs());
                }
                _cullDirty = true;
                MarkRealize();
            }
            return r;
        }

        private void RemoveRec(NodeRec? r, NodeId id)
        {
            _ctl.Forget(id);
            _tracker.Forget(id);
            if (_hover == id)
            {
                _hover = null;
            }
            if (_drag.Active)
            {
                ReleaseDrag();
            }
            if (r != null)
            {
                var sockets = new List<int>(_graph.SocketsOfNodeRaw(id));
                foreach (int sv in sockets)
                {
                    var sid = new SocketId(sv);
                    var s = _sockets[sv];
                    if (s != null)
                    {
                        s.Id = null;
                        s.RegisteredItem = null;
                        s.IsConnected = false;
                        s.DropState = ESocketDropState.None;
                    }
                    RemoveGraphSocket(sid, _socketItems[sv]!);
                    _describedSockets.Remove(sv);
                }
                Unsubscribe(r);
                HideDrawn(r);
                if (r.Host != null)
                {
                    _nodeLayer?.Remove(r.Host);
                }
                r.V = null;
                r.Sel = null;
                r.Badge = null;
                r.Host = null;
                _realized.Remove(r);
                _recByItem.Remove(r.Item);
                _recs[id.Value] = null;
            }
            _graph.RemoveNode(id);
            _cullDirty = true;
            RaiseGraphNodesChanged();
        }

        private bool IsDescribedSocket(SocketId id) => _describedSockets.Contains(id.Value);

        /// <summary>
        /// Asks the drawer for the item's layout again and brings the node's size and described sockets in line with it:
        /// new sockets are added (their waiting connections resolve), gone ones are removed, kept ones take the new anchor.
        /// A socket a realized element owns keeps its element anchor.
        /// </summary>
        private void Redescribe(NodeRec r)
        {
            if (r.FromSnapshot || NodeDrawer == null || !DrawingActive)
            {
                return;
            }
            var layout = NodeDrawer.Describe(r.Item);
            if (layout == null)
            {
                return;
            }
            var keep = new HashSet<object>();
            foreach (var spec in layout.Sockets)
            {
                keep.Add(spec.Identity);
            }
            foreach (int sv in new List<int>(_graph.SocketsOfNodeRaw(r.Id)))
            {
                var identity = _socketItems[sv];
                if (identity != null && !keep.Contains(identity) && _describedSockets.Contains(sv))
                {
                    _describedSockets.Remove(sv);
                    if (_sockets[sv] == null)
                    {
                        RemoveGraphSocket(new SocketId(sv), identity);
                    }
                }
            }
            r.Layout = layout;
            foreach (var spec in layout.Sockets)
            {
                if (_socketIdByItem.TryGetValue(spec.Identity, out var sid) && _graph.GetSocketNode(sid) == r.Id)
                {
                    _describedSockets.Add(sid.Value);
                    if (_sockets[sid.Value] == null)
                    {
                        RestoreSpecAnchor(sid);
                    }
                    continue;
                }
                sid = _graph.AddSocket(r.Id, spec.Direction, SpecAnchor(r.Item, layout, spec), spec.Radius);
                ApplyRerouteHeading(sid, r.Item);
                SetAt(_sockets, sid.Value, null);
                SetAt(_socketItems, sid.Value, spec.Identity);
                _socketIdByItem[spec.Identity] = sid;
                _describedSockets.Add(sid.Value);
                ResolveWaiting(spec.Identity);
            }
            if (r.C == null)
            {
                var b = _graph.GetNodeBounds(r.Id);
                if (b.Width != layout.Size.X || b.Height != layout.Size.Y)
                {
                    _graph.SetNodeBounds(r.Id, new Box(b.X, b.Y, layout.Size.X, layout.Size.Y));
                    RaiseGraphNodesChanged();
                }
            }
            MarkAllConnectionsDirty();
        }

        private void RestoreSpecAnchor(SocketId id)
        {
            var rec = RecOf(_graph.GetSocketNode(id));
            var layout = rec?.Layout;
            var identity = _socketItems[id.Value];
            if (layout == null || identity == null)
            {
                return;
            }
            foreach (var spec in layout.Sockets)
            {
                if (ReferenceEquals(spec.Identity, identity))
                {
                    int before = _graph.ConnectionVersion;
                    _graph.SetSocketAnchor(id, SpecAnchor(rec!.Item, layout, spec), spec.Radius);
                    ApplyRerouteHeading(id, rec.Item);
                    if (_graph.ConnectionVersion != before)
                    {
                        MarkAllConnectionsDirty();
                    }
                    return;
                }
            }
        }

        internal bool IsSocketConnected(object identity) =>
            identity != null && _socketIdByItem.TryGetValue(identity, out var id) && _graph.ConnectionCountOf(id) > 0;

        #region Item notifications

        private void Subscribe(NodeRec r)
        {
            if (r.Subscribed || !(r.Item is INotifyPropertyChanged n))
            {
                return;
            }
            n.PropertyChanged += OnItemPropertyChanged;
            r.Subscribed = true;
        }

        private void Unsubscribe(NodeRec r)
        {
            if (!r.Subscribed)
            {
                return;
            }
            ((INotifyPropertyChanged)r.Item).PropertyChanged -= OnItemPropertyChanged;
            r.Subscribed = false;
        }

        private void OnItemPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (sender == null || !_recByItem.TryGetValue(sender, out var r))
            {
                return;
            }
            string? name = e.PropertyName;
            bool all = string.IsNullOrEmpty(name);
            bool placement = !all && ((_locPath != null && name == _locPath.FirstName) || (_selPath != null && name == _selPath.FirstName));
            if (!placement)
            {
                // Any other change may add or drop sockets or resize the node, realized or not.
                Redescribe(r);
            }
            if (sender is IRerouteNode && (all || name == nameof(IRerouteNode.Angle)))
            {
                OnRerouteAngleChanged(r);
            }
            if (r.C != null)
            {
                return; // a container binds it
            }
            if (_locPath != null && (all || name == _locPath.FirstName))
            {
                var p = ReadLocation(sender);
                var b = _graph.GetNodeBounds(r.Id);
                if (p.X != b.X || p.Y != b.Y)
                {
                    _graph.MoveNode(r.Id, p.ToVec());
                    if (r.Host != null)
                    {
                        r.Host.Offset = new Vector(p.X, p.Y);
                    }
                    MarkAllConnectionsDirty();
                    _cullDirty = true;
                    Schedule();
                }
                if (!all)
                {
                    return;
                }
            }
            if (_selPath != null && (all || name == _selPath.FirstName))
            {
                bool sel = _selPath.GetValue(sender) is true;
                if (!_syncSelection && sel != _ctl.IsSelected(r.Id))
                {
                    _ctl.SetSelected(r.Id, sel);
                }
                if (!all)
                {
                    return;
                }
            }
            MarkStale(r);
            _cullDirty = true;
            Schedule();
        }

        #endregion

        #region State from the editor

        private void MoveDrawn(NodeId id)
        {
            var r = RecOf(id);
            if (r == null)
            {
                return;
            }
            var b = _graph.GetNodeBounds(id);
            if (r.Host != null)
            {
                r.Host.Offset = new Vector(b.X, b.Y);
            }
            _locPath?.SetValue(r.Item, new Point(b.X, b.Y));
        }

        private void OnDrawnSelectionChanged()
        {
            if (!DrawingActive)
            {
                return;
            }
            double now = NowMs();
            _syncSelection = true;
            try
            {
                foreach (var r in _recs)
                {
                    if (r == null || r.C != null)
                    {
                        continue;
                    }
                    bool sel = _ctl.IsSelected(r.Id);
                    if (_selPath != null && (_selPath.GetValue(r.Item) is true) != sel)
                    {
                        _selPath.SetValue(r.Item, sel);
                    }
                    if (!r.Shown || r.DrawnSelected == sel)
                    {
                        continue;
                    }
                    if (!r.BaseSelected && SelectionDrawingOf(r) is Drawing over)
                    {
                        DrawSelection(r, sel ? over : null);
                    }
                    else
                    {
                        MarkStale(r);
                    }
                }
            }
            finally { _syncSelection = false; }
            // A selected node gets its control, so a press on its sockets or its content reaches them.
            _tracker.ClearReason(ERealizeReason.Selected, now);
            var selected = _ctl.SelectedNodes;
            if (selected.Count <= RealizeSelectedLimit)
            {
                foreach (var n in selected)
                {
                    _tracker.Set(n, ERealizeReason.Selected, true, now);
                }
            }
            _cullDirty = true;
            MarkRealize();
        }

        private void OnDrawnStateChanged(NodeId node)
        {
            var r = RecOf(node);
            if (r == null)
            {
                return;
            }
            MarkStale(r);
            _cullDirty = true;
            Schedule();
        }

        private void MarkStale(NodeRec r)
        {
            r.Stale = true;
            if (r.FromSnapshot && r.Snapshot != null && DrawingActive)
            {
                // The snapshot no longer shows the item: show its control and take a new one.
                r.Snapshot = null;
                _tracker.Set(r.Id, ERealizeReason.Pinned, true, NowMs());
                _realizeDirty = true;
            }
        }

        internal void OnContainerFocusChanged(NodeContainer c, bool focused)
        {
            if (!c.Id.HasValue || !DrawingActive)
            {
                return;
            }
            _tracker.Set(c.Id.Value, ERealizeReason.Focused, focused, NowMs());
            if (!focused && RecOf(c.Id.Value) is { FromSnapshot: true } r)
            {
                // An edit may not have raised a change the editor sees: take a new snapshot once the node is idle again.
                r.Snapshot = null;
                _tracker.Set(r.Id, ERealizeReason.Pinned, true, NowMs());
            }
            MarkRealize();
        }

        private void UpdateHover(Point screen)
        {
            if (!DrawingActive)
            {
                return;
            }
            var vp = _ctl.Viewport;
            var world = vp.ScreenToWorld(screen.ToVec());
            var target = NodeHover.Target(_graph, world, 16 / vp.Zoom, out var reason);
            if (target == _hover && reason == _hoverReason)
            {
                return;
            }
            SetHover(target, reason);
        }

        private void SetHover(NodeId? target, ERealizeReason reason)
        {
            double now = NowMs();
            const ERealizeReason hoverReasons = ERealizeReason.Hovered | ERealizeReason.NearSocket;
            if (_hover.HasValue && _hover != target)
            {
                _tracker.Set(_hover.Value, hoverReasons, false, now);
            }
            if (target.HasValue)
            {
                _tracker.Set(target.Value, hoverReasons & ~reason, false, now);
                _tracker.Set(target.Value, reason, true, now);
            }
            _hover = target;
            _hoverReason = reason;
            MarkRealize();
        }

        protected override void OnMouseLeave(System.Windows.Input.MouseEventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hover.HasValue && !_activeButton.HasValue)
            {
                SetHover(null, ERealizeReason.None);
            }
        }

        #endregion

        #region Realization

        private void ApplyRealization()
        {
            _realizeDirty = false;
            var host = NodesHost;
            if (!DrawingActive || host == null || _nodeLayer == null)
            {
                return;
            }
            if (_recsDirty)
            {
                SyncRecs();
            }
            double now = NowMs();
            var d = Diagnostics;

            Box view = _ctl.Viewport.VisibleWorld(ActualWidth, ActualHeight);
            Box keep = view.Inflate(Math.Max(view.Width, view.Height) * 0.1);
            _viewNodes.Clear();
            if (ActualWidth > 0 && ActualHeight > 0)
            {
                _graph.QueryNodes(keep, _viewNodes);
            }

            bool zoomOn = _ctl.Viewport.Zoom >= RealizeZoomThreshold;
            if (zoomOn || _zoomRealizing)
            {
                _tracker.ClearReason(ERealizeReason.Zoom, now);
                if (zoomOn)
                {
                    foreach (var n in _viewNodes)
                    {
                        _tracker.Set(n, ERealizeReason.Zoom, true, now);
                    }
                }
                _zoomRealizing = zoomOn;
            }

            _wanted.Clear();
            double? next = _tracker.Collect(now, _wanted);
            if (CurrentDetail != EDetailLevel.Full || PlaceholderActive)
            {
                DropOverviewOnlyWants();
            }

            // Create the wanted containers. Their drawings stay until they have rendered once, so nothing pops.
            _recScratch.Clear();
            foreach (var id in _wanted)
            {
                var r = RecOf(id);
                if (r != null && r.C == null)
                {
                    _recScratch.Add(r);
                }
            }
            if (_recScratch.Count > 0)
            {
                Dictionary<object, int>? index = null;
                if (_recScratch.Count > 8)
                {
                    index = new Dictionary<object, int>(RefComparer.Instance);
                    for (int i = 0; i < Items.Count; i++)
                    {
                        var it = Items[i];
                        if (it != null)
                        {
                            index[it] = i;
                        }
                    }
                }
                foreach (var r in _recScratch)
                {
                    int i = index != null ? (index.TryGetValue(r.Item, out var k) ? k : -1) : Items.IndexOf(r.Item);
                    if (i < 0)
                    {
                        continue;
                    }
                    host.Realize(i);
                    if (r.C != null)
                    {
                        _realized.Add(r);
                    }
                }
            }

            // Swap: hide a drawing once its control has rendered; show it before a control goes, drop the control a frame later.
            _recScratch.Clear();
            _recScratch.AddRange(_realized);
            int snapBudget = 8;
            foreach (var r in _recScratch)
            {
                var c = r.C;
                if (c == null)
                {
                    _realized.Remove(r);
                    continue;
                }
                bool wanted = _wanted.Contains(r.Id);
                if (wanted)
                {
                    r.DropFrame = -1;
                    if (r.Shown && !c.Pending)
                    {
                        if (c.Visibility != Visibility.Visible || (c.SizedFrame >= 0 && _frame > c.SizedFrame))
                        {
                            HideDrawn(r);
                        }
                        else
                        {
                            _realizeDirty = true;
                        }
                    }
                    if (DrawIdleNodes && r.Snapshot == null && _tracker.ReasonsOf(r.Id) == ERealizeReason.Pinned && snapBudget > 0 && !c.Pending && c.IsLoaded && c.Visibility == Visibility.Visible && c.SizedFrame >= 0 && _frame > c.SizedFrame + 1 && !c.IsKeyboardFocusWithin)
                    {
                        if (TrySnapshot(r))
                        {
                            snapBudget--;
                            _tracker.Set(r.Id, ERealizeReason.Pinned, false, now);
                            next = Math.Min(next ?? double.MaxValue, now + _tracker.LingerMs);
                        }
                    }
                    else if (DrawIdleNodes && r.Snapshot == null && _tracker.ReasonsOf(r.Id) == ERealizeReason.Pinned)
                    {
                        _realizeDirty = true;
                    }
                    continue;
                }
                if (!CanDraw(r))
                {
                    continue;
                }
                if (r.DropFrame < 0)
                {
                    if (!r.Shown || r.Stale)
                    {
                        DrawRec(r, restale: r.Shown);
                    }
                    r.DropFrame = _frame;
                    _realizeDirty = true;
                }
                else if (_frame > r.DropFrame)
                {
                    _derealizing = true;
                    try { host.Derealize(c); }
                    finally { _derealizing = false; }
                    _realized.Remove(r);
                    r.DropFrame = -1;
                    d.NodesDerealized++;
                }
                else
                {
                    _realizeDirty = true;
                }
            }
            _recScratch.Clear();

            // Draw the idle nodes in view that have no drawing yet, or a stale one.
            foreach (var id in _viewNodes)
            {
                var r = RecOf(id);
                if (r == null || r.C != null || !CanDraw(r))
                {
                    continue;
                }
                if (!r.Shown || r.Stale)
                {
                    DrawRec(r, restale: r.Shown);
                }
            }

            EvictFarImages(keep);

            if (next.HasValue)
            {
                StartLingerTimer(next.Value - now);
            }
            if (_realizeDirty)
            {
                Schedule();
            }
        }

        /// <summary>Node images kept outside the kept area before they are released; see <see cref="EvictFarImages"/>.</summary>
        private const int NodeImagesKeptMin = 1024;

        /// <summary>
        /// Most node images alive at once, about 6 000 GDI objects of the 10 000 per process limit. A fit to all 10 000
        /// nodes of the stress preset would otherwise image every node in view.
        /// </summary>
        private const int NodeImagesMax = 3000;

        /// <summary>
        /// Releases the images of drawn nodes outside <paramref name="keep"/> once more than
        /// max(<see cref="NodeImagesKeptMin"/>, 2 x nodes in view) are alive. Each node image holds two GDI objects
        /// (probe on a89cadf: 4 800 imaged nodes, 9 624 GDI objects), and a pan across 10 000 nodes kept every one until
        /// RenderTargetBitmap hit the 10 000 per process limit and the app crashed. A released node draws again when it comes back into view.
        /// </summary>
        private void EvictFarImages(Box keep)
        {
            if (_imageCount <= Math.Max(NodeImagesKeptMin, 2 * _viewNodes.Count))
            {
                return;
            }
            foreach (var r in _recs)
            {
                if (r is { Shown: true, C: null, ImageScale: not null } && !_graph.GetNodeBounds(r.Id).Intersects(keep))
                {
                    HideDrawn(r);
                    Diagnostics.NodeImagesEvicted++;
                }
            }
        }

        private void StartLingerTimer(double ms)
        {
            if (_lingerTimer == null)
            {
                _lingerTimer = new DispatcherTimer(DispatcherPriority.Normal, Dispatcher);
                _lingerTimer.Tick += (_, __) => { _lingerTimer!.Stop(); MarkRealize(); };
            }
            _lingerTimer.Stop();
            _lingerTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(1, ms + 1));
            _lingerTimer.Start();
        }

        /// <summary>Drawn nodes in view that show a drawing; counted with the visible containers for the cache policy.</summary>
        private int VisibleDrawnCount()
        {
            if (!DrawingActive)
            {
                return 0;
            }
            int n = 0;
            foreach (var id in _viewNodes)
            {
                if (RecOf(id) is { Shown: true, C: null })
                {
                    n++;
                }
            }
            return n;
        }

        /// <summary>
        /// Gives drawn nodes the containers' bitmap cache, from the same per-frame budget. Uncached, every drawn node's
        /// vectors and text re-rasterize on the render thread each pan frame (home run, 500/5000 fit: 82 ms pan frames
        /// against 16.6 with cached containers).
        /// </summary>
        /// <summary>
        /// The scale drawn nodes rasterize at, or null to draw them as vectors. Drawn nodes are images whenever node caching
        /// is on and the zoom is under <see cref="NodeCacheMaxScale"/>, even below <see cref="NodeCacheMinVisible"/>: home run B
        /// (500/5000 zoom-out) kept 130-140 ms frames while nodes revealed above the cache threshold stayed vectors.
        /// </summary>
        private double? DrawnImageScale()
        {
            if (OverviewActive)
            {
                return null; // a few shapes render cheaper than a texture, and cost no GDI objects
            }
            double scale = TargetNodeCacheScale();
            if (!CacheNodes || scale > NodeCacheMaxScale)
            {
                return null;
            }
            return _nodesCached ? NodeCache(scale).RenderAtScale : scale;
        }

        /// <summary>
        /// Moves the drawn nodes in view to <see cref="DrawnImageScale"/>, from the same per-frame budget as the containers'
        /// caches. A drawn node shows its bitmap as an image of its own (<see cref="DrawAsImage"/>), not a BitmapCache. Going
        /// back to vectors (nodes in view only) is cheap and unbudgeted. Outside the node cache a node is redrawn only when its image would stretch up.
        /// </summary>
        private void CacheDrawn(CacheMode? cache, double scale, ref double budget, ref bool deferred, ref int changed)
        {
            if (_nodeLayer == null || !DrawingActive)
            {
                return;
            }
            SwitchDetail();
            double? want = DrawnImageScale();
            if (want is not double at)
            {
                // Only nodes in view go back to vectors. Off-view images stay: run B first undid all 499 on a zoom-in past
                // NodeCacheMaxScale, and the zoom-out after it paid 130-150 ms frames re-imaging them 4 a frame.
                foreach (var id in _viewNodes)
                {
                    if (RecOf(id) is { ImageScale: not null, Shown: true } r && CanDraw(r))
                    {
                        DrawRec(r);
                        Diagnostics.CacheModeChanges++;
                    }
                }
                return;
            }
            for (int pass = 0; pass < 2; pass++)
            {
                foreach (var id in _viewNodes)
                {
                    var r = RecOf(id);
                    if (r == null || r.V == null || !r.Shown || r.FromSnapshot || r.ImageScale == at || !CanDraw(r))
                    {
                        continue;
                    }
                    bool soft = r.ImageScale == null || !NodeCachePolicy.IsSharp(r.ImageScale, scale);
                    if (pass == 0 && !soft)
                    {
                        continue;
                    }
                    if (pass == 1 && cache == null)
                    {
                        continue; // a sharp image outside the cache can stay
                    }
                    if (r.ImageScale == null && _imageCount >= NodeImagesMax)
                    {
                        continue; // past the GDI budget the node stays vectors: it looks the same, only renders slower
                    }
                    if (budget <= 0)
                    {
                        deferred = true;
                        continue;
                    }
                    var b = _graph.GetNodeBounds(id);
                    budget -= 1 + b.Width * b.Height * at * at / NodeCachePixelUnit;
                    DrawRec(r, image: true);
                    changed++;
                    Diagnostics.VisibleCacheModeChanges++;
                    Diagnostics.CacheModeChanges++;
                }
            }
        }

        /// <summary>
        /// Below <see cref="OverviewZoom"/> (or <see cref="LabelZoom"/> for a drawer that hides text or shows placeholders) a hover, a near socket or a selection does not realize a node: its control draws
        /// the full look, so a band over overview nodes flashed their labels under the cursor (V on dffbc1d). The selection
        /// overlay still shows. A drag, focus or pinned node keeps its control.
        /// </summary>
        private void DropOverviewOnlyWants()
        {
            const ERealizeReason keep = ERealizeReason.Dragged | ERealizeReason.Focused | ERealizeReason.Pinned | ERealizeReason.Live;
            _wanted.RemoveWhere(id => (_tracker.ReasonsOf(id) & keep) == 0);
        }

        /// <summary>Whether drawn nodes show the <see cref="INodeOverviewDrawer"/> look at the current zoom.</summary>
        private bool OverviewActive => NodeDrawer is INodeOverviewDrawer && _ctl.Viewport.Zoom < OverviewZoom;

        /// <summary>
        /// Below <see cref="LabelZoom"/> a drawn node that is not an image yet shows the <see cref="INodeOverviewDrawer"/> look
        /// until <see cref="CacheDrawn"/> images it within its budget. Full vectors there cost the first frame of a 10 000-node
        /// pan at zoom 0.2 about 1.4 s, and vectors kept 110-170 ms frames (3d32fb7, 7363e91).
        /// </summary>
        private bool PlaceholderActive => NodeDrawer is INodeOverviewDrawer && _ctl.Viewport.Zoom < LabelZoom && DrawnImageScale() != null;

        /// <summary>The detail level drawn nodes show at the current zoom.</summary>
        private EDetailLevel CurrentDetail
        {
            get
            {
                if (OverviewActive)
                {
                    return EDetailLevel.Overview;
                }
                return _ctl.Viewport.Zoom < LabelZoom && NodeDrawer is INodeDetailDrawer d && d.SupportsDetail(EDetailLevel.NoText)
                    ? EDetailLevel.NoText
                    : EDetailLevel.Full;
            }
        }

        private void MarkCull()
        {
            _cullDirty = true;
            Schedule();
        }

        /// <summary>
        /// Redraws the drawn nodes in view whose detail level does not match the zoom. Off-view nodes switch when
        /// they come into view. Unbudgeted: an overview drawing is a few shapes, and a full one is imaged after, within the budget.
        /// </summary>
        private void SwitchDetail()
        {
            var detail = CurrentDetail;
            foreach (var id in _viewNodes)
            {
                if (RecOf(id) is { Shown: true, FromSnapshot: false } r && r.V != null && r.Detail != detail && CanDraw(r))
                {
                    DrawRec(r);
                    Diagnostics.NodeOverviewSwitches++;
                }
            }
        }

        private bool CanDraw(NodeRec r) => r.Layout != null && (r.FromSnapshot ? r.Snapshot != null : NodeDrawer != null);

        /// <param name="image">Draw as an image even if the node shows vectors now. A first show draws vectors: imaging all
        /// 499 nodes at load cost home run B about 480 ms of first frame (1650 vs 1170 ms); <see cref="CacheDrawn"/> images them
        /// after, within its budget.</param>
        /// <param name="restale">A shown node redraws because its look changed (selection). It draws vectors too, and
        /// <see cref="CacheDrawn"/> images it again within its budget. Task J: a select-all at 500 nodes zoomed out re-imaged
        /// all 484 drawn nodes in one frame, a 520 ms UI frame (about 1 ms per node image).</param>
        private void DrawRec(NodeRec r, bool image = false, bool restale = false)
        {
            if (_nodeLayer == null)
            {
                return;
            }
            if (r.V == null)
            {
                r.V = new DrawingVisual();
                r.Host = new ContainerVisual();
                r.Host.Children.Add(r.V);
                _nodeLayer.Add(r.Host);
            }
            var b = _graph.GetNodeBounds(r.Id);
            r.Host!.Offset = new Vector(b.X, b.Y);
            ApplyRerouteHostTransform(r, b);
            var ctx = _drawCtx ??= new NodeDrawContext(this);
            bool selected = _ctl.IsSelected(r.Id);
            var over = SelectionDrawingOf(r);
            ctx.IsSelected = selected && over == null;
            ctx.PixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            ctx.Theme = NodeTheme;
            long t0 = EditorDiagnostics.Now();
            var detail = r.FromSnapshot ? EDetailLevel.Full : CurrentDetail;
            bool overview = detail == EDetailLevel.Overview;
            ctx.DetailLevel = detail;
            double? imageAt = r.FromSnapshot || !(image || (r.ImageScale != null && !restale)) ? null : DrawnImageScale();
            using (var dc = r.V.RenderOpen())
            {
                if (r.FromSnapshot)
                {
                    dc.DrawImage(r.Snapshot, r.SnapshotRect);
                }
                else if (overview || (imageAt == null && PlaceholderActive))
                {
                    ((INodeOverviewDrawer)NodeDrawer!).DrawOverview(dc, r.Item, ctx);
                }
                else if (imageAt is double s)
                {
                    DrawAsImage(dc, r, ctx, s);
                }
                else
                {
                    NodeDrawer!.Draw(dc, r.Item, ctx);
                }
            }
            _imageCount += (imageAt != null ? 1 : 0) - (r.ImageScale != null ? 1 : 0);
            r.ImageScale = imageAt;
            r.Detail = detail;
            r.V.CacheMode = null;
            Diagnostics.NodeDraws++;
            Diagnostics.NodeDrawMs += EditorDiagnostics.Since(t0);
            r.BaseSelected = ctx.IsSelected;
            if (over != null || r.Sel != null)
            {
                DrawSelection(r, selected ? over : null);
            }
            DrawBadge(r);
            r.DrawnSelected = selected;
            r.DrawnFrame = _frame;
            r.Stale = false;
            if (!r.Shown)
            {
                r.Shown = true;
                _shownCount++;
            }
        }

        /// <summary>
        /// Task K: a drawer with a selection overlay keeps each node's drawing (often a bitmap) unselected and toggles a small
        /// vector overlay above it, so selecting changes no node drawing. Redrawing on selection cost a 500-node select-all
        /// 180-240 ms of UI and a ~150 ms render frame, and band-select re-imaged every node it crossed.
        /// </summary>
        /// <remarks>
        /// Any <see cref="NodeDrawer"/> can opt in by implementing <see cref="INodeSelectionDrawer"/>, or be wrapped in a
        /// <see cref="NodeSelectionOverlayDrawer"/>. An item whose drawing is null redraws with the selected look as before.
        /// </remarks>
        private Drawing? SelectionDrawingOf(NodeRec r)
            => !r.FromSnapshot && NodeDrawer is INodeSelectionDrawer sd ? sd.GetSelectionDrawing(r.Item) : null;

        /// <summary>Shows <paramref name="drawing"/> over the node, or removes the overlay when null.</summary>
        private void DrawSelection(NodeRec r, Drawing? drawing)
        {
            if (r.Host == null)
            {
                return;
            }
            if (drawing == null)
            {
                if (r.Sel != null)
                {
                    r.Host.Children.Remove(r.Sel);
                    r.Sel = null;
                }
            }
            else
            {
                if (r.Sel == null)
                {
                    r.Sel = new DrawingVisual();
                    if (r.Badge != null)
                    {
                        r.Host.Children.Insert(r.Host.Children.IndexOf(r.Badge), r.Sel);
                    }
                    else
                    {
                        r.Host.Children.Add(r.Sel);
                    }
                }
                using (var dc = r.Sel.RenderOpen())
                {
                    // Only a frozen drawing can be shared as one image: an unfrozen one may change under the cache.
                    // The realized node's sockets sit above its selection frame, so the overlay leaves the socket discs out
                    // and the sockets in the node's own drawing show through (Task N).
                    var holes = SocketHoles(r.Layout);
                    if (drawing.IsFrozen && r.ImageScale is double s && SelectionImage(drawing, s, holes) is var (img, rect))
                    {
                        dc.DrawImage(img, rect);
                    }
                    else
                    {
                        if (holes != null)
                        {
                            dc.PushClip(holes);
                        }
                        dc.DrawDrawing(drawing);
                        if (holes != null)
                        {
                            dc.Pop();
                        }
                    }
                }
                Diagnostics.NodeSelectionDraws++;
            }
            r.DrawnSelected = drawing != null;
        }

        private readonly Dictionary<(Drawing, double, Geometry?), (ImageSource, Rect)?> _selImages = new Dictionary<(Drawing, double, Geometry?), (ImageSource, Rect)?>();
        private readonly System.Runtime.CompilerServices.ConditionalWeakTable<NodeLayout, Geometry> _holesByLayout = new System.Runtime.CompilerServices.ConditionalWeakTable<NodeLayout, Geometry>();
        private readonly Dictionary<string, Geometry> _holesByShape = new Dictionary<string, Geometry>(StringComparer.Ordinal);
        private static readonly Geometry NoHoles = Geometry.Empty;

        /// <summary>
        /// A clip that keeps everything but the layout's socket discs, or null for a layout with no sockets. Layouts with
        /// the same sockets share one instance, so their overlays share one cached image.
        /// </summary>
        private Geometry? SocketHoles(NodeLayout? layout)
        {
            if (layout == null || layout.Sockets.Count == 0)
            {
                return null;
            }
            if (!_holesByLayout.TryGetValue(layout, out var g))
            {
                var key = new System.Text.StringBuilder();
                foreach (var sp in layout.Sockets)
                {
                    key.Append(sp.Center.X.ToString("R", System.Globalization.CultureInfo.InvariantCulture)).Append(',')
                       .Append(sp.Center.Y.ToString("R", System.Globalization.CultureInfo.InvariantCulture)).Append(',')
                       .Append(sp.Radius.ToString("R", System.Globalization.CultureInfo.InvariantCulture)).Append(';');
                }
                if (!_holesByShape.TryGetValue(key.ToString(), out g!))
                {
                    var discs = new GeometryGroup { FillRule = FillRule.Nonzero };
                    foreach (var sp in layout.Sockets)
                    {
                        if (sp.Radius > 0)
                        {
                            discs.Children.Add(new EllipseGeometry(new Point(sp.Center.X, sp.Center.Y), sp.Radius, sp.Radius));
                        }
                    }
                    g = discs.Children.Count == 0 ? NoHoles
                        : new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(new Rect(-1e5, -1e5, 2e5, 2e5)), discs);
                    g.Freeze();
                    if (_holesByShape.Count >= 256)
                    {
                        _holesByShape.Clear();
                    }
                    _holesByShape[key.ToString()] = g;
                }
                _holesByLayout.Remove(layout);
                _holesByLayout.Add(layout, g);
            }
            return ReferenceEquals(g, NoHoles) ? null : g;
        }

        /// <summary>The selection drawing as one shared image at <paramref name="scale"/>, like <see cref="DrawAsImage"/>.</summary>
        private (ImageSource, Rect)? SelectionImage(Drawing drawing, double scale, Geometry? holes)
        {
            if (_selImages.TryGetValue((drawing, scale, holes), out var hit))
            {
                return hit;
            }
            if (_selImages.Count >= 64)
            {
                _selImages.Clear();
            }
            (ImageSource, Rect)? made = null;
            Rect all = drawing.Bounds;
            if (!all.IsEmpty && all.Width > 0 && all.Height > 0)
            {
                double x0 = Math.Floor(all.X * scale) / scale, y0 = Math.Floor(all.Y * scale) / scale;
                int pw = Math.Max(1, (int)Math.Ceiling((all.Right - x0) * scale)), ph = Math.Max(1, (int)Math.Ceiling((all.Bottom - y0) * scale));
                var rtb = new RenderTargetBitmap(pw, ph, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
                var dv = _imageScratch ??= new DrawingVisual();
                using (var idc = dv.RenderOpen())
                {
                    idc.PushTransform(new TranslateTransform(-x0, -y0));
                    if (holes != null)
                    {
                        idc.PushClip(holes);
                    }
                    idc.DrawDrawing(drawing);
                    if (holes != null)
                    {
                        idc.Pop();
                    }
                    idc.Pop();
                }
                rtb.Render(dv);
                rtb.Freeze();
                using (dv.RenderOpen())
                {
                }
                made = (rtb, new Rect(x0, y0, pw / scale, ph / scale));
            }
            _selImages[(drawing, scale, holes)] = made;
            return made;
        }

        private DrawingVisual? _imageScratch;

        /// <summary>
        /// Draws the node as one bitmap rendered at <paramref name="scale"/> device pixels per world unit. The render thread
        /// re-realizes vector text and geometry at every new zoom scale, and a BitmapCache did not spare it that: home run B
        /// (500/5000 zoom-out, f411b04) had 150-180 ms frames with all 499 nodes BitmapCached and none changing, 33 ms with the
        /// node layer hidden, and 38 ms p95 with each node drawn as one image. An image is a textured quad at any scale.
        /// </summary>
        private void DrawAsImage(DrawingContext dc, NodeRec r, NodeDrawContext ctx, double scale)
        {
            var dv = _imageScratch ??= new DrawingVisual();
            var drawing = new DrawingGroup();
            using (var gdc = drawing.Open())
            {
                NodeDrawer!.Draw(gdc, r.Item, ctx);
            }
            Rect all = drawing.Bounds;
            if (all.IsEmpty || all.Width <= 0 || all.Height <= 0)
            {
                return;
            }
            // Snap the bitmap to whole pixels at its own scale so the image maps 1:1 at that zoom.
            double x0 = Math.Floor(all.X * scale) / scale, y0 = Math.Floor(all.Y * scale) / scale;
            int pw = Math.Max(1, (int)Math.Ceiling((all.Right - x0) * scale)), ph = Math.Max(1, (int)Math.Ceiling((all.Bottom - y0) * scale));
            RenderTargetBitmap rtb;
            try
            {
                rtb = new RenderTargetBitmap(pw, ph, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            }
            catch (Exception e) when (e is COMException || e is OutOfMemoryException)
            {
                // Out of GDI objects or memory: a vector node looks the same, only slower to render.
                dc.DrawDrawing(drawing);
                Diagnostics.NodeImageFailures++;
                return;
            }
            using (var idc = dv.RenderOpen())
            {
                idc.PushTransform(new TranslateTransform(-x0, -y0));
                idc.DrawDrawing(drawing);
                idc.Pop();
            }
            rtb.Render(dv);
            rtb.Freeze();
            using (dv.RenderOpen())
            {
            }
            dc.DrawImage(rtb, new Rect(x0, y0, pw / scale, ph / scale));
            Diagnostics.NodeImageDraws++;
        }

        private void HideDrawn(NodeRec r)
        {
            if (!r.Shown)
            {
                return;
            }
            r.V?.RenderOpen().Close();
            if (r.Sel != null)
            {
                r.Host?.Children.Remove(r.Sel);
                r.Sel = null;
            }
            if (r.Badge != null)
            {
                r.Host?.Children.Remove(r.Badge);
                r.Badge = null;
            }
            if (r.ImageScale != null)
            {
                _imageCount--;
            }
            r.ImageScale = null;
            r.Shown = false;
            _shownCount--;
        }

        /// <summary>Captures an idle realized node and makes it drawable from the capture and its element sockets.</summary>
        private bool TrySnapshot(NodeRec r)
        {
            var c = r.C!;
            double w = c.ActualWidth, h = c.ActualHeight;
            if (w <= 0 || h <= 0)
            {
                return false;
            }
            var dpi = VisualTreeHelper.GetDpi(this);
            // Capture everything the container paints, sockets overhanging its edges included, snapped out to whole device pixels.
            Rect all = VisualTreeHelper.GetDescendantBounds(c);
            all.Union(new Rect(0, 0, w, h));
            double sx = dpi.DpiScaleX, sy = dpi.DpiScaleY;
            double x0 = Math.Floor(all.X * sx) / sx, y0 = Math.Floor(all.Y * sy) / sy;
            int pw = (int)Math.Ceiling((all.Right - x0) * sx), ph = (int)Math.Ceiling((all.Bottom - y0) * sy);
            var box = new Rect(x0, y0, pw / sx, ph / sy);
            var rtb = new RenderTargetBitmap(pw, ph, dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
            // Through a brush: Render(c) would apply the container's own offset in the canvas. A brush with Stretch None
            // aligns the content's painted bounds (all) to the rect's top-left.
            var dv = new DrawingVisual();
            var brush = new VisualBrush(c) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top };
            using (var dc = dv.RenderOpen())
            {
                dc.DrawRectangle(brush, null, new Rect(all.X - x0, all.Y - y0, all.Width, all.Height));
            }
            rtb.Render(dv);
            rtb.Freeze();
            var specs = new List<SocketSpec>();
            foreach (var s in c.Sockets)
            {
                if (!s.Id.HasValue || s.RegisteredItem == null || !c.IsAncestorOf(s))
                {
                    continue;
                }
                Point center = s.TransformToAncestor(c).Transform(new Point(s.ActualWidth / 2, s.ActualHeight / 2));
                specs.Add(new SocketSpec(s.RegisteredItem, s.Direction, center.ToVec(), Math.Max(s.ActualWidth, s.ActualHeight) / 2));
                _describedSockets.Add(s.Id.Value.Value);
            }
            r.Layout = new NodeLayout(new Vec(w, h), specs);
            r.Snapshot = rtb;
            r.SnapshotRect = box;
            r.FromSnapshot = true;
            r.Stale = true;
            Subscribe(r);
            Diagnostics.NodeSnapshots++;
            return true;
        }

        #endregion
    }
}
