using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using FastNodes.Core;

namespace FastNodes
{
    /// <summary>
    /// Pan and zoom node editor. Nodes come from <see cref="ItemsControl.ItemsSource"/> and are styled with ordinary
    /// DataTemplates and <see cref="ItemsControl.ItemContainerStyle"/>. Connections come from <see cref="ConnectionsSource"/>;
    /// each connection item exposes its two socket items through <see cref="ConnectionSourcePath"/> and
    /// <see cref="ConnectionTargetPath"/>. All connections are drawn into a few retained visuals with frozen pens, culled
    /// to the viewport through a spatial index.
    /// </summary>
    [TemplatePart(Name = PartWorld, Type = typeof(FrameworkElement))]
    [TemplatePart(Name = PartConnections, Type = typeof(DrawingLayer))]
    [TemplatePart(Name = PartOverlay, Type = typeof(DrawingLayer))]
    public partial class NodeGraphView : ItemsControl, IInteractionHost
    {
        public const string PartWorld = "PART_World";
        public const string PartConnections = "PART_Connections";
        public const string PartOverlay = "PART_Overlay";

        static NodeGraphView()
        {
            DefaultStyleKeyProperty.OverrideMetadata(typeof(NodeGraphView), new FrameworkPropertyMetadata(typeof(NodeGraphView)));
            FocusableProperty.OverrideMetadata(typeof(NodeGraphView), new FrameworkPropertyMetadata(true));
            RegisterCommands();
        }

        private readonly Graph _graph = new Graph();
        private readonly InteractionController _ctl;
        private readonly MatrixTransform _view = new MatrixTransform();
        private readonly PenCache _pens = new PenCache();
        private IConnectionStyler? _styler;
        private readonly Action<TimeSpan> _onRendering;
        private IFrameSource _frameSource = new RenderingFrameSource();

        private readonly List<NodeContainer?> _nodes = new List<NodeContainer?>();
        private readonly List<Socket?> _sockets = new List<Socket?>();
        private readonly Dictionary<object, SocketId> _socketIdByItem = new Dictionary<object, SocketId>(RefComparer.Instance);
        private readonly List<object?> _socketItems = new List<object?>();
        private readonly List<object?> _connItems = new List<object?>();
        private readonly Dictionary<object, ConnectionId> _connByItem = new Dictionary<object, ConnectionId>(RefComparer.Instance);
        private readonly HashSet<object> _unresolved = new HashSet<object>(RefComparer.Instance);
        private readonly Dictionary<object, List<object>> _waiting = new Dictionary<object, List<object>>(RefComparer.Instance);

        private MemberPath _sourcePath = new MemberPath("Source");
        private MemberPath _targetPath = new MemberPath("Target");
        private MemberPath? _strokePath;

        private FrameworkElement? _world;
        private DrawingLayer? _connLayer;
        private DrawingLayer? _overlay;

        private bool _hooked, _staticDirty, _liveDirty, _rigidDirty, _overlayDirty, _cullDirty;
        private readonly DragSplit _drag = new DragSplit();
        private readonly List<ConnectionId> _query = new List<ConnectionId>();
        private readonly List<NodeId> _scratchNodes = new List<NodeId>();
        private readonly StrokeGroups<Pen> _groups = new StrokeGroups<Pen>();
        private readonly List<GeometryBatch> _batches = new List<GeometryBatch>();
        private readonly TranslateTransform _rigidShift = new TranslateTransform();
        private LayerCachePlan _staticPlan, _rigidPlan;
        private bool _hasStaticPlan;
        private int _lastGeometries;
        private DrawingBrush? _gridTile;
        private LayerCachePlan _gridPlan;
        private bool _hasGridPlan, _gridDirty;
        private double _gridTileSpacing, _gridTileDot;
        private Brush? _gridTileBrush;
        private Brush? _gridTileMajorBrush;
        private EGridStyle _gridTileStyle;
        private int _gridTileEvery;
        private double _gridTileMajorDot;
        private double _gridTileFade;
        private int _drawnConnVersion = -1;
        private PendingConnection? _pending;
        private Socket? _dropTarget;
        private Box? _selectionRect;
        private EPointerButton? _activeButton;
        private Point _lastPointer;
        private bool _syncViewport, _syncLocation, _syncSelection;
        private int _lastSelectedConnectionCount;
        private readonly Stopwatch _renderWatch = new Stopwatch();

        public NodeGraphView()
        {
            _ctl = new InteractionController(_graph, this);
            _onRendering = OnRendering;
            SetValue(ViewTransformKey, _view);
            SizeChanged += (_, __) => { _cullDirty = true; MarkStaticIfViewEscapes(); Schedule(); };
            Unloaded += (_, __) => Unhook();
            Loaded += (_, __) => { _staticDirty = true; _cullDirty = true; Schedule(); };
        }

        #region Dependency properties

        public static readonly DependencyProperty ConnectionsSourceProperty = DependencyProperty.Register(
            nameof(ConnectionsSource), typeof(IEnumerable), typeof(NodeGraphView),
            new PropertyMetadata(null, (d, e) => ((NodeGraphView)d).OnConnectionsSourceChanged((IEnumerable?)e.OldValue, (IEnumerable?)e.NewValue)));

        /// <summary>Connection items. Raise collection change notifications to add or remove connections.</summary>
        public IEnumerable? ConnectionsSource
        {
            get => (IEnumerable?)GetValue(ConnectionsSourceProperty);
            set => SetValue(ConnectionsSourceProperty, value);
        }

        public static readonly DependencyProperty ConnectionSourcePathProperty = DependencyProperty.Register(
            nameof(ConnectionSourcePath), typeof(string), typeof(NodeGraphView),
            new PropertyMetadata("Source", (d, e) => ((NodeGraphView)d).OnPathsChanged()));

        /// <summary>Property path from a connection item to its source socket item. Default "Source".</summary>
        public string ConnectionSourcePath
        {
            get => (string)GetValue(ConnectionSourcePathProperty);
            set => SetValue(ConnectionSourcePathProperty, value);
        }

        public static readonly DependencyProperty ConnectionTargetPathProperty = DependencyProperty.Register(
            nameof(ConnectionTargetPath), typeof(string), typeof(NodeGraphView),
            new PropertyMetadata("Target", (d, e) => ((NodeGraphView)d).OnPathsChanged()));

        /// <summary>Property path from a connection item to its target socket item. Default "Target".</summary>
        public string ConnectionTargetPath
        {
            get => (string)GetValue(ConnectionTargetPathProperty);
            set => SetValue(ConnectionTargetPathProperty, value);
        }

        public static readonly DependencyProperty ConnectionStrokePathProperty = DependencyProperty.Register(
            nameof(ConnectionStrokePath), typeof(string), typeof(NodeGraphView),
            new PropertyMetadata(null, (d, e) => ((NodeGraphView)d).OnPathsChanged()));

        /// <summary>Optional path from a connection item to a <see cref="Brush"/> for that connection.</summary>
        public string? ConnectionStrokePath
        {
            get => (string?)GetValue(ConnectionStrokePathProperty);
            set => SetValue(ConnectionStrokePathProperty, value);
        }

        public static readonly DependencyProperty ConnectionStylerProperty = DependencyProperty.Register(
            nameof(ConnectionStyler), typeof(IConnectionStyler), typeof(NodeGraphView),
            new PropertyMetadata(null, (d, e) => ((NodeGraphView)d).InvalidateConnectionStyles()));

        /// <summary>
        /// Optional per-connection brush, thickness and dash. A style with a null stroke falls back to
        /// <see cref="SelectedConnectionStroke"/>, <see cref="ConnectionStrokePath"/> and <see cref="ConnectionStroke"/>.
        /// </summary>
        public IConnectionStyler? ConnectionStyler
        {
            get => (IConnectionStyler?)GetValue(ConnectionStylerProperty);
            set => SetValue(ConnectionStylerProperty, value);
        }

        /// <summary>Restrokes every connection, for example after an <see cref="IConnectionStyler"/> changed its answers.</summary>
        public void InvalidateConnectionStyles()
        {
            _styler = ConnectionStyler;
            _pens.Clear();
            MarkAllConnectionsDirty();
        }

        public static readonly DependencyProperty ConnectionStrokeProperty = DependencyProperty.Register(
            nameof(ConnectionStroke), typeof(Brush), typeof(NodeGraphView),
            new PropertyMetadata(Frozen(Color.FromRgb(0x9A, 0xA4, 0xB5)), OnLookChanged));

        public Brush? ConnectionStroke
        {
            get => (Brush?)GetValue(ConnectionStrokeProperty);
            set => SetValue(ConnectionStrokeProperty, value);
        }

        public static readonly DependencyProperty SelectedConnectionStrokeProperty = DependencyProperty.Register(
            nameof(SelectedConnectionStroke), typeof(Brush), typeof(NodeGraphView),
            new PropertyMetadata(Frozen(Color.FromRgb(0xFF, 0xB0, 0x3B)), OnLookChanged));

        public Brush? SelectedConnectionStroke
        {
            get => (Brush?)GetValue(SelectedConnectionStrokeProperty);
            set => SetValue(SelectedConnectionStrokeProperty, value);
        }

        public static readonly DependencyProperty PendingConnectionStrokeProperty = DependencyProperty.Register(
            nameof(PendingConnectionStroke), typeof(Brush), typeof(NodeGraphView),
            new PropertyMetadata(Frozen(Color.FromRgb(0x5C, 0xC8, 0xFF)), OnLookChanged));

        public Brush? PendingConnectionStroke
        {
            get => (Brush?)GetValue(PendingConnectionStrokeProperty);
            set => SetValue(PendingConnectionStrokeProperty, value);
        }

        public static readonly DependencyProperty PendingConnectionStrokePathProperty = DependencyProperty.Register(
            nameof(PendingConnectionStrokePath), typeof(string), typeof(NodeGraphView),
            new PropertyMetadata(null, (d, e) => ((NodeGraphView)d).OnPendingStrokePathChanged()));

        /// <summary>
        /// Optional path from the dragged-from socket item to a <see cref="Brush"/> for the wire being dragged, so it has the
        /// socket's colour before it connects. Falls back to <see cref="PendingConnectionStroke"/> when unset or not a brush.
        /// </summary>
        public string? PendingConnectionStrokePath
        {
            get => (string?)GetValue(PendingConnectionStrokePathProperty);
            set => SetValue(PendingConnectionStrokePathProperty, value);
        }

        private MemberPath? _pendingStrokePath;

        private void OnPendingStrokePathChanged()
        {
            _pendingStrokePath = string.IsNullOrWhiteSpace(PendingConnectionStrokePath) ? null : new MemberPath(PendingConnectionStrokePath!);
            _overlayDirty = true;
        }

        /// <summary>The dragged wire's brush: the origin socket's brush through the path, else the fixed pending stroke.</summary>
        private Brush? PendingStroke(PendingConnection p)
        {
            if (_pendingStrokePath != null && p.Origin.Value < _socketItems.Count && _socketItems[p.Origin.Value] is object item)
            {
                if (_pendingStrokePath.GetValue(item) is Brush b)
                {
                    return b;
                }
            }
            return PendingConnectionStroke;
        }

        public static readonly DependencyProperty RejectedConnectionStrokeProperty = DependencyProperty.Register(
            nameof(RejectedConnectionStroke), typeof(Brush), typeof(NodeGraphView),
            new PropertyMetadata(Frozen(Color.FromRgb(0xFF, 0x55, 0x55)), OnLookChanged));

        public Brush? RejectedConnectionStroke
        {
            get => (Brush?)GetValue(RejectedConnectionStrokeProperty);
            set => SetValue(RejectedConnectionStrokeProperty, value);
        }

        public static readonly DependencyProperty ConnectionThicknessProperty = DependencyProperty.Register(
            nameof(ConnectionThickness), typeof(double), typeof(NodeGraphView),
            new PropertyMetadata(2.0, OnLookChanged), v => v is double d && d > 0 && !double.IsInfinity(d));

        /// <summary>Stroke width in world units, so lines scale with zoom.</summary>
        public double ConnectionThickness
        {
            get => (double)GetValue(ConnectionThicknessProperty);
            set => SetValue(ConnectionThicknessProperty, value);
        }

        public static readonly DependencyProperty WireRouterProperty = DependencyProperty.Register(
            nameof(WireRouter), typeof(IWireRouter), typeof(NodeGraphView),
            new PropertyMetadata(null, (d, e) => { var ed = (NodeGraphView)d; ed._graph.Router = (IWireRouter?)e.NewValue; ed.MarkAllConnectionsDirty(); }));

        /// <summary>
        /// Optional polyline router. Drawing, culling, hit-testing and the pending (being dragged) link use its points;
        /// null keeps the Bezier curves.
        /// </summary>
        public IWireRouter? WireRouter
        {
            get => (IWireRouter?)GetValue(WireRouterProperty);
            set => SetValue(WireRouterProperty, value);
        }

        /// <summary>Asks the <see cref="WireRouter"/> again for every connection.</summary>
        public void InvalidateWireRoutes()
        {
            _graph.RerouteAll();
            MarkAllConnectionsDirty();
        }

        public static readonly DependencyProperty CurvatureProperty = DependencyProperty.Register(
            nameof(Curvature), typeof(double), typeof(NodeGraphView),
            new PropertyMetadata(0.5, (d, e) => { var ed = (NodeGraphView)d; ed._graph.Curvature = (double)e.NewValue; ed.MarkAllConnectionsDirty(); }));

        public double Curvature
        {
            get => (double)GetValue(CurvatureProperty);
            set => SetValue(CurvatureProperty, value);
        }

        public static readonly DependencyProperty SelectionFillProperty = DependencyProperty.Register(
            nameof(SelectionFill), typeof(Brush), typeof(NodeGraphView),
            new PropertyMetadata(Frozen(Color.FromArgb(0x30, 0x5C, 0xC8, 0xFF)), OnLookChanged));

        public Brush? SelectionFill
        {
            get => (Brush?)GetValue(SelectionFillProperty);
            set => SetValue(SelectionFillProperty, value);
        }

        public static readonly DependencyProperty SelectionStrokeProperty = DependencyProperty.Register(
            nameof(SelectionStroke), typeof(Brush), typeof(NodeGraphView),
            new PropertyMetadata(Frozen(Color.FromRgb(0x5C, 0xC8, 0xFF)), OnLookChanged));

        public Brush? SelectionStroke
        {
            get => (Brush?)GetValue(SelectionStrokeProperty);
            set => SetValue(SelectionStrokeProperty, value);
        }

        public static readonly DependencyProperty ZoomProperty = DependencyProperty.Register(
            nameof(Zoom), typeof(double), typeof(NodeGraphView),
            new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (d, e) => ((NodeGraphView)d).OnViewportDpChanged()),
            v => v is double z && z > 0 && !double.IsInfinity(z));

        public double Zoom
        {
            get => (double)GetValue(ZoomProperty);
            set => SetValue(ZoomProperty, value);
        }

        public static readonly DependencyProperty ViewportOffsetProperty = DependencyProperty.Register(
            nameof(ViewportOffset), typeof(Point), typeof(NodeGraphView),
            new FrameworkPropertyMetadata(default(Point), FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (d, e) => ((NodeGraphView)d).OnViewportDpChanged()));

        /// <summary>Screen position of the world origin. screen = world * Zoom + ViewportOffset.</summary>
        public Point ViewportOffset
        {
            get => (Point)GetValue(ViewportOffsetProperty);
            set => SetValue(ViewportOffsetProperty, value);
        }

        public static readonly DependencyProperty MinZoomProperty = DependencyProperty.Register(
            nameof(MinZoom), typeof(double), typeof(NodeGraphView),
            new PropertyMetadata(0.1, (d, e) => ((NodeGraphView)d)._ctl.Options.MinZoom = (double)e.NewValue));

        public double MinZoom
        {
            get => (double)GetValue(MinZoomProperty);
            set => SetValue(MinZoomProperty, value);
        }

        public static readonly DependencyProperty MaxZoomProperty = DependencyProperty.Register(
            nameof(MaxZoom), typeof(double), typeof(NodeGraphView),
            new PropertyMetadata(4.0, (d, e) => ((NodeGraphView)d)._ctl.Options.MaxZoom = (double)e.NewValue));

        public double MaxZoom
        {
            get => (double)GetValue(MaxZoomProperty);
            set => SetValue(MaxZoomProperty, value);
        }

        private static readonly DependencyPropertyKey ViewTransformKey = DependencyProperty.RegisterReadOnly(
            nameof(ViewTransform), typeof(Transform), typeof(NodeGraphView), new PropertyMetadata(null));

        public static readonly DependencyProperty ViewTransformProperty = ViewTransformKey.DependencyProperty;

        /// <summary>World-to-screen transform. Bind a background TileBrush's Transform to it for a grid that pans and zooms.</summary>
        public Transform ViewTransform => (Transform)GetValue(ViewTransformProperty);

        public static readonly DependencyProperty ConnectionValidatorProperty = DependencyProperty.Register(
            nameof(ConnectionValidator), typeof(IConnectionValidator), typeof(NodeGraphView), new PropertyMetadata(null));

        /// <summary>Optional rule checked before <see cref="ConnectCommand"/>; its reason shows in <see cref="PendingRejectReason"/>.</summary>
        public IConnectionValidator? ConnectionValidator
        {
            get => (IConnectionValidator?)GetValue(ConnectionValidatorProperty);
            set => SetValue(ConnectionValidatorProperty, value);
        }

        private static readonly DependencyPropertyKey PendingRejectReasonKey = DependencyProperty.RegisterReadOnly(
            nameof(PendingRejectReason), typeof(string), typeof(NodeGraphView), new PropertyMetadata(null));

        public static readonly DependencyProperty PendingRejectReasonProperty = PendingRejectReasonKey.DependencyProperty;

        /// <summary>While a dragged link is over a socket the <see cref="ConnectionValidator"/> rejects, its reason; else null.</summary>
        public string? PendingRejectReason => (string?)GetValue(PendingRejectReasonProperty);

        private void SetRejectReason(string? reason)
        {
            if (!string.Equals(PendingRejectReason, reason, StringComparison.Ordinal))
            {
                SetValue(PendingRejectReasonKey, reason);
            }
        }

        /// <summary>How many connections end at the socket item, or 0 when it is unknown.</summary>
        public int GetConnectionCount(object socket) =>
            socket != null && _socketIdByItem.TryGetValue(socket, out var id) ? _graph.ConnectionCountOf(id) : 0;

        public static readonly DependencyProperty ConnectCommandProperty = DependencyProperty.Register(
            nameof(ConnectCommand), typeof(ICommand), typeof(NodeGraphView), new PropertyMetadata(null));

        /// <summary>Receives a <see cref="ConnectionRequest"/>. CanExecute is your connection rule.</summary>
        public ICommand? ConnectCommand
        {
            get => (ICommand?)GetValue(ConnectCommandProperty);
            set => SetValue(ConnectCommandProperty, value);
        }

        public static readonly DependencyProperty DisconnectCommandProperty = DependencyProperty.Register(
            nameof(DisconnectCommand), typeof(ICommand), typeof(NodeGraphView), new PropertyMetadata(null));

        /// <summary>Receives the connection item to remove (Alt+click or Delete).</summary>
        public ICommand? DisconnectCommand
        {
            get => (ICommand?)GetValue(DisconnectCommandProperty);
            set => SetValue(DisconnectCommandProperty, value);
        }

        public static readonly DependencyProperty DeleteNodesCommandProperty = DependencyProperty.Register(
            nameof(DeleteNodesCommand), typeof(ICommand), typeof(NodeGraphView), new PropertyMetadata(null));

        /// <summary>Receives an <see cref="IList"/> of the selected node items when Delete is pressed.</summary>
        public ICommand? DeleteNodesCommand
        {
            get => (ICommand?)GetValue(DeleteNodesCommandProperty);
            set => SetValue(DeleteNodesCommandProperty, value);
        }

        public static readonly DependencyProperty AllowCyclesProperty = DependencyProperty.Register(
            nameof(AllowCycles), typeof(bool), typeof(NodeGraphView),
            new PropertyMetadata(true, (d, e) => ((NodeGraphView)d)._ctl.Options.AllowCycles = (bool)e.NewValue));

        public bool AllowCycles
        {
            get => (bool)GetValue(AllowCyclesProperty);
            set => SetValue(AllowCyclesProperty, value);
        }

        public static readonly DependencyProperty GridSnapProperty = DependencyProperty.Register(
            nameof(GridSnap), typeof(double), typeof(NodeGraphView),
            new PropertyMetadata(0.0, (d, e) => ((NodeGraphView)d)._ctl.Options.GridSnap = (double)e.NewValue));

        /// <summary>World grid size that dragged nodes snap to. 0 disables snapping.</summary>
        public double GridSnap
        {
            get => (double)GetValue(GridSnapProperty);
            set => SetValue(GridSnapProperty, value);
        }

        public static readonly DependencyProperty CullNodesProperty = DependencyProperty.Register(
            nameof(CullNodes), typeof(bool), typeof(NodeGraphView),
            new PropertyMetadata(true, (d, e) => { var ed = (NodeGraphView)d; ed._cullDirty = true; ed.Schedule(); }));

        /// <summary>Hides node containers outside the view so WPF skips rendering them. They keep their layout.</summary>
        public bool CullNodes
        {
            get => (bool)GetValue(CullNodesProperty);
            set => SetValue(CullNodesProperty, value);
        }

        public static readonly DependencyProperty CacheNodesProperty = DependencyProperty.Register(
            nameof(CacheNodes), typeof(bool), typeof(NodeGraphView),
            new PropertyMetadata(true, OnCacheSettingChanged));

        /// <summary>
        /// Renders each node into a bitmap cache sized for the current zoom, so pan, zoom and drag composite one texture per
        /// node instead of every element in its template. Only when at least <see cref="NodeCacheMinVisible"/> nodes are on
        /// screen: fewer nodes draw live, which is sharp at every zoom. While cached, a zoom-in re-renders the bitmaps during
        /// the gesture, 1.5x ahead of the zoom, so the next steps shrink them instead of stretching them. A zoom-out keeps them
        /// until <see cref="ZoomSettleDelay"/> after the last step was shown. Either way at most
        /// <see cref="NodeCacheChangesPerFrame"/> visible nodes re-render a frame. Default true. Turn it off if your nodes
        /// animate their content constantly. A <see cref="UIElement.CacheMode"/> you set on a container yourself is left alone.
        /// </summary>
        public bool CacheNodes
        {
            get => (bool)GetValue(CacheNodesProperty);
            set => SetValue(CacheNodesProperty, value);
        }

        public static readonly DependencyProperty NodeCacheMaxScaleProperty = DependencyProperty.Register(
            nameof(NodeCacheMaxScale), typeof(double), typeof(NodeGraphView),
            new PropertyMetadata(2.0, OnCacheSettingChanged), v => v is double d && d > 0 && !double.IsInfinity(d));

        /// <summary>Above this device scale (zoom times DPI scale) nodes render live instead of cached, to bound texture memory. Default 2.</summary>
        public double NodeCacheMaxScale
        {
            get => (double)GetValue(NodeCacheMaxScaleProperty);
            set => SetValue(NodeCacheMaxScaleProperty, value);
        }

        public static readonly DependencyProperty NodeCacheMinVisibleProperty = DependencyProperty.Register(
            nameof(NodeCacheMinVisible), typeof(int), typeof(NodeGraphView),
            new PropertyMetadata(NodeCachePolicy.DefaultMinVisible, OnCacheSettingChanged), v => v is int i && i >= 0);

        /// <summary>
        /// Nodes cache only when at least this many are on screen; they go back to live below three quarters of it. Live
        /// nodes stay sharp during a zoom and cost render-thread time per node each frame. Default 0: cache whenever the scale allows.
        /// </summary>
        public int NodeCacheMinVisible
        {
            get => (int)GetValue(NodeCacheMinVisibleProperty);
            set => SetValue(NodeCacheMinVisibleProperty, value);
        }

        /// <summary>
        /// Most on-screen nodes that get a new bitmap cache in one frame. Each one is re-rasterized by the render thread, so
        /// hundreds of nodes spread over many frames instead of a few long ones. Default 16
        /// (<see cref="NodeCachePolicy.DefaultChangesPerFrame"/>): run 6 measured about 0.4 to 1 ms of render thread per node.
        /// </summary>
        public static int NodeCacheChangesPerFrame { get; set; } = NodeCachePolicy.DefaultChangesPerFrame;

        public static readonly DependencyProperty ConnectionRenderingProperty = DependencyProperty.Register(
            nameof(ConnectionRendering), typeof(EConnectionRenderFeatures), typeof(NodeGraphView),
            new PropertyMetadata(EConnectionRenderFeatures.All, OnLookChanged));

        /// <summary>
        /// Which connection rendering mechanisms are on: bitmap cache, stroke batching, live drag layer, rigid drag translation,
        /// separate grid bitmap.
        /// Default <see cref="EConnectionRenderFeatures.All"/>. Turn one off to measure what it saves.
        /// </summary>
        public EConnectionRenderFeatures ConnectionRendering
        {
            get => (EConnectionRenderFeatures)GetValue(ConnectionRenderingProperty);
            set => SetValue(ConnectionRenderingProperty, value);
        }

        private bool Has(EConnectionRenderFeatures f) => (ConnectionRendering & f) == f;

        /// <summary>Largest connection-cache bitmap edge in device pixels. Default 4096, which every tier-2 GPU supports.</summary>
        public static int MaxCachePixels { get; set; } = LayerCache.DefaultMaxPixels;

        public static readonly DependencyProperty GridSpacingProperty = DependencyProperty.Register(
            nameof(GridSpacing), typeof(double), typeof(NodeGraphView),
            new PropertyMetadata(0.0, OnLookChanged), v => v is double d && d >= 0 && !double.IsInfinity(d));

        /// <summary>
        /// World distance between grid dots at zoom 1; 0 draws no grid. The editor doubles or halves it to keep dots 16 to 64
        /// screen pixels apart. The grid is drawn under the connections into the same cached bitmap, so it costs nothing to pan.
        /// </summary>
        public double GridSpacing
        {
            get => (double)GetValue(GridSpacingProperty);
            set => SetValue(GridSpacingProperty, value);
        }

        public static readonly DependencyProperty GridBrushProperty = DependencyProperty.Register(
            nameof(GridBrush), typeof(Brush), typeof(NodeGraphView),
            new PropertyMetadata(Frozen(Color.FromRgb(0x30, 0x34, 0x3C)), OnLookChanged));

        /// <summary>Fill of the grid dots. The editor's <see cref="Control.Background"/> shows between them.</summary>
        public Brush? GridBrush
        {
            get => (Brush?)GetValue(GridBrushProperty);
            set => SetValue(GridBrushProperty, value);
        }

        public static readonly DependencyProperty GridStyleProperty = DependencyProperty.Register(
            nameof(GridStyle), typeof(EGridStyle), typeof(NodeGraphView), new PropertyMetadata(EGridStyle.Dots, OnLookChanged));

        /// <summary>
        /// <see cref="EGridStyle.Dots"/> (default, the original look) or <see cref="EGridStyle.Lines"/>: Unreal-style minor lines
        /// <see cref="GridSpacing"/> apart in <see cref="GridBrush"/> with a major line every <see cref="GridMajorEvery"/> cells in
        /// <see cref="GridMajorBrush"/>. Either way the grid is one tiled brush drawn per viewport, never a visual per cell.
        /// </summary>
        public EGridStyle GridStyle
        {
            get => (EGridStyle)GetValue(GridStyleProperty);
            set => SetValue(GridStyleProperty, value);
        }

        public static readonly DependencyProperty GridMajorEveryProperty = DependencyProperty.Register(
            nameof(GridMajorEvery), typeof(int), typeof(NodeGraphView), new PropertyMetadata(8, OnLookChanged), v => v is int n && n >= 1 && n <= 64);

        /// <summary>Lines style: minor cells per major cell, 1 to 64. Default 8. Zooming out folds by this factor.</summary>
        public int GridMajorEvery
        {
            get => (int)GetValue(GridMajorEveryProperty);
            set => SetValue(GridMajorEveryProperty, value);
        }

        public static readonly DependencyProperty GridMajorBrushProperty = DependencyProperty.Register(
            nameof(GridMajorBrush), typeof(Brush), typeof(NodeGraphView),
            new PropertyMetadata(Frozen(Color.FromRgb(0x3A, 0x3E, 0x48)), OnLookChanged));

        /// <summary>Lines style: major (section) line color, by default #3A3E48, one step brighter than <see cref="GridBrush"/>; null draws only minor lines.</summary>
        public Brush? GridMajorBrush
        {
            get => (Brush?)GetValue(GridMajorBrushProperty);
            set => SetValue(GridMajorBrushProperty, value);
        }

        private static bool IsThickness(object v) => v is double d && d > 0 && d <= 16;

        public static readonly DependencyProperty GridLineThicknessProperty = DependencyProperty.Register(
            nameof(GridLineThickness), typeof(double), typeof(NodeGraphView), new PropertyMetadata(1.0, OnLookChanged), IsThickness);

        /// <summary>Lines style: minor line thickness in screen pixels (constant while zooming). Default 1.</summary>
        public double GridLineThickness
        {
            get => (double)GetValue(GridLineThicknessProperty);
            set => SetValue(GridLineThicknessProperty, value);
        }

        public static readonly DependencyProperty GridMajorThicknessProperty = DependencyProperty.Register(
            nameof(GridMajorThickness), typeof(double), typeof(NodeGraphView), new PropertyMetadata(2.0, OnLookChanged), IsThickness);

        /// <summary>Lines style: major line thickness in screen pixels. Default 2.</summary>
        public double GridMajorThickness
        {
            get => (double)GetValue(GridMajorThicknessProperty);
            set => SetValue(GridMajorThicknessProperty, value);
        }

        /// <summary>Grid dot edge in screen pixels.</summary>
        private const double GridDotPixels = 1.5;

        /// <summary>
        /// How long after the last zoom step was shown caches are re-rendered at the new scale. Default 250 ms. The time counts
        /// from the frame that showed the step, not from the input, so a slow frame never ends a wheel spin early.
        /// </summary>
        public static TimeSpan ZoomSettleDelay { get; set; } = TimeSpan.FromMilliseconds(250);

        private static void OnCacheSettingChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var ed = (NodeGraphView)d;
            ed._nodeCache = null;
            ed._nodeCacheLead = null;
            ed._cullDirty = true;
            ed.Schedule();
        }

        #endregion

        #region Bitmap caches

        private BitmapCache? _nodeCache;
        private const double NodeCachePixelUnit = 20000;
        private long _lastNodeCacheFrame = -10;
        private double _lastFrameGapMs;
        private double _nodeCacheGain = 1;
        internal const double NodeCacheGainMin = 0.5, NodeCacheGainMax = 2.5;
        private double? _nodeCacheLead; // scale for the next node cache when a zoom-in gesture re-renders ahead of the zoom
        private readonly NodeSharpClock _nodeSharp = new NodeSharpClock();
        private bool _nodesCached;
        private DispatcherTimer? _settleTimer;
        private SettleClock? _settle;
        private double _lastZoom = double.NaN;

        private double DeviceScale
        {
            get
            {
                double s = VisualTreeHelper.GetDpi(this).DpiScaleX;
                return s > 0 ? s : 1;
            }
        }

        private double TargetNodeCacheScale() => Math.Round(Math.Max(0.05, _ctl.Viewport.Zoom * DeviceScale), 2);

        private BitmapCache NodeCache(double scale)
        {
            if (_nodeCache == null)
            {
                _nodeCache = new BitmapCache(_nodeCacheLead ?? scale) { EnableClearType = false, SnapsToDevicePixels = false };
                _nodeCache.Freeze();
            }
            return _nodeCache;
        }

        /// <summary>A zoom gesture is running: cached bitmaps stretch until it settles.</summary>
        private bool ZoomSettling => _settle != null && _settle.Settling;

        private static double NowMs() => Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency;

        private void OnZoomStep()
        {
            if (_settleTimer == null)
            {
                _settleTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher);
                _settleTimer.Tick += (_, __) => OnSettleTimer();
            }
            // A new gesture picks up a changed ZoomSettleDelay.
            if (_settle == null || !_settle.Settling)
            {
                _settle = new SettleClock(ZoomSettleDelay.TotalMilliseconds);
            }
            _settleTimer.Stop();
            double now = NowMs();
            _settle.Step(now);
            _nodeSharp.Step(now);
            // A zoom-in stretches the node bitmaps: re-render them now, ahead of the zoom, instead of after the settle.
            if (_nodeCache != null && NodeCachePolicy.GestureRescale(_nodeCache.RenderAtScale, TargetNodeCacheScale(), NodeCacheMaxScale) is double lead)
            {
                _nodeCache = null;
                _nodeCacheLead = lead;
                Diagnostics.GestureCacheRescales++;
            }
            _cullDirty = true; // rolls out a new cache and times the soft nodes
            Schedule(); // the countdown starts from the frames that show this step
        }

        /// <summary>Called at the start of each frame: a frame after a zoom step restarts the settle countdown.</summary>
        private void OnSettleFrame()
        {
            if (_settle == null || !_settle.WaitingForFrames)
            {
                return;
            }
            double now = NowMs();
            _settle.Frame(now);
            if (_settle.WaitingForFrames)
            {
                Schedule();
            }
            else
            {
                StartSettleTimer(_settle.Remaining(now));
            }
        }

        private void StartSettleTimer(double ms)
        {
            _settleTimer!.Stop();
            _settleTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(1, ms));
            _settleTimer.Start();
        }

        private void OnSettleTimer()
        {
            _settleTimer!.Stop();
            if (_settle == null || !_settle.Settling || _settle.WaitingForFrames)
            {
                return;
            }
            double now = NowMs();
            if (_settle.TrySettle(now))
            {
                OnZoomSettled();
            }
            else
            {
                StartSettleTimer(_settle.Remaining(now));
            }
        }

        private void OnZoomSettled()
        {
            if (_nodeCache != null && NodeCachePolicy.NeedsRescale(_nodeCache.RenderAtScale, TargetNodeCacheScale()))
            {
                _nodeCache = null;
                _nodeCacheLead = null;
                Diagnostics.CacheScaleRefreshes++;
            }
            _cullDirty = true; // resumes a cache rollout the gesture paused
            if (_staticPlanThin)
            {
                _staticDirty = true;
            }
            MarkStaticIfViewEscapes();
            Schedule();
        }

        #endregion

        #region Stats

        public int NodeCount => _graph.NodeCount;
        public int ConnectionCount => _graph.ConnectionCount;

        /// <summary>Connections drawn by the last full connection pass (culled to view plus overscan).</summary>
        public int DrawnConnectionCount { get; private set; }

        /// <summary>Connections redrawn per frame while nodes are dragged.</summary>
        public int LiveConnectionCount => _drag.All.Count;

        /// <summary>UI-thread milliseconds spent building connection geometry in the last frame that drew any.</summary>
        public double LastConnectionRenderMilliseconds { get; private set; }

        public int VisibleNodeCount { get; private set; }

        /// <summary>Counters for layout passes, socket work, culling and connection drawing. See <see cref="EditorDiagnostics"/>.</summary>
        public EditorDiagnostics Diagnostics { get; } = new EditorDiagnostics();

        public EInteractionMode Mode => _ctl.Mode;

        #endregion

        #region Public operations

        /// <summary>Zooms and pans so every node is visible.</summary>
        public void FitToContent(double padding = 40)
        {
            UpdateLayout();
            Box? content = _graph.ContentBounds();
            if (!content.HasValue || ActualWidth <= 0 || ActualHeight <= 0)
            {
                return;
            }
            _ctl.SetViewport(Viewport.FitTo(content.Value, ActualWidth, ActualHeight, padding, MinZoom, MaxZoom));
        }

        /// <summary>Converts a point in editor coordinates to world coordinates.</summary>
        public Point ScreenToWorld(Point screen) => _ctl.Viewport.ScreenToWorld(screen.ToVec()).ToPoint();

        public Point WorldToScreen(Point world) => _ctl.Viewport.WorldToScreen(world.ToVec()).ToPoint();

        /// <summary>The visible world rectangle.</summary>
        public Rect VisibleWorld => _ctl.Viewport.VisibleWorld(ActualWidth, ActualHeight).ToRect();

        /// <summary>World-space center of a realized socket, or null.</summary>
        public Point? GetSocketPosition(object socketItem)
        {
            if (socketItem != null && _socketIdByItem.TryGetValue(socketItem, out var s))
            {
                return _graph.GetSocketPosition(s).ToPoint();
            }
            return null;
        }

        public void SelectAll() => _ctl.KeyDown(EEditorKey.SelectAll);

        public void ClearSelection() => _ctl.ClearSelection();

        #endregion

        #region Template and containers

        public override void OnApplyTemplate()
        {
            base.OnApplyTemplate();
            _world = GetTemplateChild(PartWorld) as FrameworkElement;
            _connLayer = GetTemplateChild(PartConnections) as DrawingLayer;
            _overlay = GetTemplateChild(PartOverlay) as DrawingLayer;
            SetNodeLayer(GetTemplateChild(PartNodes) as NodeDrawingLayer);
            if (_world != null)
            {
                _world.RenderTransform = _view;
            }
            _staticDirty = _overlayDirty = true;

            InvalidateGroups();
            Schedule();
        }

        protected override DependencyObject GetContainerForItemOverride() => new NodeContainer();

        protected override bool IsItemItsOwnContainerOverride(object item) => item is NodeContainer;

        protected override void PrepareContainerForItemOverride(DependencyObject element, object item)
        {
            long t0 = EditorDiagnostics.Now();
            base.PrepareContainerForItemOverride(element, item);
            var c = (NodeContainer)element;
            c.Editor = this;
            c.Item = item;
            ApplyRerouteTransform(c, item);
            var rec = EnsureRec(item, c.Location);
            var id = rec.Id;
            rec.C = c;
            rec.DropFrame = -1;
            c.Id = id;
            SetAt(_nodes, id.Value, c);
            foreach (var s in c.Sockets)
            {
                RegisterSocket(c, s);
            }
            if (c.IsSelected)
            {
                OnContainerSelectionChanged(c);
            }
            else if (rec.Layout != null && _ctl.IsSelected(id))
            {
                _syncSelection = true;
                c.IsSelected = true;
                _syncSelection = false;
            }
            if (rec.Layout == null)
            {
                DeferIfLoadIsLarge(c);
            }
            _cullDirty = true;
            Schedule();
            Diagnostics.ContainersPrepared++;
            Diagnostics.ContainerPrepareMs += EditorDiagnostics.Since(t0);
        }

        protected override void ClearContainerForItemOverride(DependencyObject element, object item)
        {
            var c = (NodeContainer)element;
            c.SizedFrame = -1;
            if (c.Pending)
            {
                c.Pending = false;
                _unrealized.Remove(c);
                c.Visibility = Visibility.Visible;
            }
            if (c.Id.HasValue)
            {
                foreach (var s in c.Sockets)
                {
                    UnregisterSocket(s);
                }
                var id = c.Id.Value;
                _nodes[id.Value] = null;
                var rec = RecOf(id);
                if (rec != null)
                {
                    rec.C = null;
                }
                if (!_derealizing)
                {
                    RemoveRec(rec, id);
                }
            }
            c.Id = null;
            c.Editor = null;
            c.Item = null;
            ApplyRerouteTransform(c, null);
            // A node going back to its drawing keeps its wires: its described sockets restore their anchors, and an anchor
            // that moves bumps ConnectionVersion, which redraws the static wires. A full static redraw here cost band select
            // two 300 ms frames each time the band's linger dropped controls (Task H: 45 tiles, 9000 wire draws a redraw).
            if (!_derealizing)
            {
                _staticDirty = true;
            }
            Schedule();
            base.ClearContainerForItemOverride(element, item);
        }

        internal void OnContainerLocationChanged(NodeContainer c)
        {
            if (_syncLocation || !c.Id.HasValue)
            {
                return;
            }
            if (_graph.MoveNode(c.Id.Value, c.Location.ToVec()))
            {
                _cullDirty = true;
                MarkAllConnectionsDirty();
            }
        }

        internal void OnContainerSizeChanged(NodeContainer c, Size size)
        {
            if (!c.Id.HasValue)
            {
                return;
            }
            var id = c.Id.Value;
            var b = _graph.GetNodeBounds(id);
            bool resized = b.Width != size.Width || b.Height != size.Height;
            _graph.SetNodeBounds(id, new Box(b.X, b.Y, size.Width, size.Height));
            if (resized)
            {
                RaiseGraphNodesChanged();
            }
            if (c.SizedFrame < 0)
            {
                c.SizedFrame = _frame;
            }
            _cullDirty = true;
            Schedule();
        }

        internal void OnContainerSelectionChanged(NodeContainer c)
        {
            if (_syncSelection || !c.Id.HasValue)
            {
                return;
            }
            _ctl.SetSelected(c.Id.Value, c.IsSelected);
        }

        #endregion

        #region Sockets

        internal void RegisterSocket(NodeContainer c, Socket s)
        {
            if (!c.Id.HasValue || s.Id.HasValue)
            {
                return;
            }
            object? item = s.Identity;
            if (item == null)
            {
                return;
            }
            long t0 = EditorDiagnostics.Now();
            if (_socketIdByItem.TryGetValue(item, out var described) && _graph.GetSocketNode(described) == c.Id.Value && _sockets[described.Value] == null && IsDescribedSocket(described))
            {
                // The drawn node already has this socket and its connections: the element only takes it over.
                s.Id = described;
                s.RegisteredItem = item;
                _sockets[described.Value] = s;
                s.IsConnected = _graph.ConnectionCountOf(described) > 0;
                UpdateSocketAnchor(c, s);
                Diagnostics.SocketRegistrations++;
                return;
            }
            var id = _graph.AddSocket(c.Id.Value, s.Direction, Vec.Zero, 0);
            s.Id = id;
            s.RegisteredItem = item;
            SetAt(_sockets, id.Value, s);
            SetAt(_socketItems, id.Value, item);
            _socketIdByItem[item] = id;
            UpdateSocketAnchor(c, s);
            ResolveWaiting(item);
            Diagnostics.SocketRegistrations++;
            Diagnostics.SocketRegistrationMs += EditorDiagnostics.Since(t0);
        }

        internal void UnregisterSocket(Socket s)
        {
            if (!s.Id.HasValue)
            {
                return;
            }
            var id = s.Id.Value;
            var item = s.RegisteredItem!;
            if (_dropTarget == s)
            {
                _dropTarget = null;
            }
            if (IsDescribedSocket(id) && _derealizing)
            {
                _sockets[id.Value] = null;
                RestoreSpecAnchor(id);
                s.Id = null;
                s.RegisteredItem = null;
                s.IsConnected = false;
                s.DropState = ESocketDropState.None;
                return;
            }
            RemoveGraphSocket(id, item);
            s.Id = null;
            s.RegisteredItem = null;
            s.IsConnected = false;
            s.DropState = ESocketDropState.None;
        }

        private void ResolveWaiting(object item)
        {
            if (_waiting.TryGetValue(item, out var list))
            {
                _waiting.Remove(item);
                foreach (var conn in list)
                {
                    if (_unresolved.Remove(conn))
                    {
                        TryResolve(conn);
                    }
                }
            }
        }

        /// <summary>Removes a socket from the graph; its connections go back to waiting for the socket item.</summary>
        private void RemoveGraphSocket(SocketId id, object item)
        {
            var conns = _graph.ConnectionsOfSocketRaw(id);
            while (conns.Count > 0)
            {
                var cid = new ConnectionId(conns[conns.Count - 1]);
                var connItem = _connItems[cid.Value]!;
                var other = _graph.GetSource(cid) == id ? _graph.GetTarget(cid) : _graph.GetSource(cid);
                DropConnection(cid, connItem);
                RefreshConnected(other);
                _unresolved.Add(connItem);
                Wait(item, connItem);
            }
            _graph.RemoveSocket(id);
            _sockets[id.Value] = null;
            _socketItems[id.Value] = null;
            if (_socketIdByItem.TryGetValue(item, out var cur) && cur == id)
            {
                _socketIdByItem.Remove(item);
            }
            MarkAllConnectionsDirty();
        }

        internal void UpdateSocketAnchor(NodeContainer c, Socket s)
        {
            if (!s.Id.HasValue || !c.IsAncestorOf(s))
            {
                return;
            }
            Diagnostics.SocketAnchorUpdates++;
            var nodeItem = c.Id.HasValue ? RecOf(c.Id.Value)?.Item : null;
            Point center = RotateRerouteAnchor(c, nodeItem, s.TransformToAncestor(c).Transform(new Point(s.ActualWidth / 2, s.ActualHeight / 2)));
            var id = s.Id.Value;
            if (_graph.ConnectionCountOf(id) == 0)
            {
                ApplyRerouteHeading(id, nodeItem);
                _graph.SetSocketAnchor(id, center.ToVec(), Math.Max(s.ActualWidth, s.ActualHeight) / 2);
                return;
            }
            // One socket moved: only the tiles its connections cross, before and after, redraw. A full static redraw here
            // re-rasterized every tile in one frame; a press at overview nudges anchors, and the drag then started 200+ ms late.
            bool local = !(_drag.Active && !_dragHeld) && CanRefreshTilesLocally();
            // The old place is collected first and marked stale only if the anchor really moved: a no-op left stale tiles with
            // no tile pass queued, and they blocked the select-all drag ride.
            _tileStaleOld.Clear();
            if (local)
            {
                StaleTilesUnder(_graph.ConnectionsOfSocketRaw(id), _tileStaleOld);
            }
            int before = _graph.ConnectionVersion;
            // The heading turns the wire too, so it is set after the old wire's tiles were collected.
            ApplyRerouteHeading(id, nodeItem);
            _graph.SetSocketAnchor(id, center.ToVec(), Math.Max(s.ActualWidth, s.ActualHeight) / 2);
            if (_graph.ConnectionVersion == before)
            {
                return;
            }
            if (local)
            {
                _tileStale.UnionWith(_tileStaleOld);
                _tileWhole.UnionWith(_tileStaleOld);
                StaleTilesUnder(_graph.ConnectionsOfSocketRaw(id));
                _drawnConnVersion = _graph.ConnectionVersion; // the stale tiles cover the whole change
                _tileWork = true;
                Schedule();
            }
            else
            {
                MarkAllConnectionsDirty();
            }
        }

        internal void OnSocketDirectionChanged(Socket s)
        {
            if (s.Id.HasValue)
            {
                _graph.SetSocketDirection(s.Id.Value, s.Direction);
            }
        }

        private void RefreshConnected(SocketId id)
        {
            if (!_graph.Contains(id))
            {
                return;
            }
            var s = _sockets[id.Value];
            if (s != null)
            {
                s.IsConnected = _graph.ConnectionCountOf(id) > 0;
            }
            OnDrawnStateChanged(_graph.GetSocketNode(id));
        }

        #endregion

        #region Connections

        private void OnPathsChanged()
        {
            _sourcePath = new MemberPath(ConnectionSourcePath);
            _targetPath = new MemberPath(ConnectionTargetPath);
            _strokePath = string.IsNullOrWhiteSpace(ConnectionStrokePath) ? null : new MemberPath(ConnectionStrokePath!);
            ReloadConnections();
        }

        private void OnConnectionsSourceChanged(IEnumerable? oldValue, IEnumerable? newValue)
        {
            if (oldValue is INotifyCollectionChanged o)
            {
                CollectionChangedEventManager.RemoveHandler(o, OnConnectionsCollectionChanged);
            }
            if (newValue is INotifyCollectionChanged n)
            {
                CollectionChangedEventManager.AddHandler(n, OnConnectionsCollectionChanged);
            }
            ReloadConnections();
            RaiseConnectionItems(null);
        }

        private void OnConnectionsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            OnConnectionsChangedCore(e);
            RaiseConnectionItems(e);
        }

        private void OnConnectionsChangedCore(NotifyCollectionChangedEventArgs e)
        {
            switch (e.Action)
            {
                case NotifyCollectionChangedAction.Add:
                    foreach (var item in e.NewItems!)
                    {
                        AddConnectionItem(item);
                    }
                    break;
                case NotifyCollectionChangedAction.Remove:
                    foreach (var item in e.OldItems!)
                    {
                        RemoveConnectionItem(item);
                    }
                    PruneTies(e.OldItems);
                    break;
                case NotifyCollectionChangedAction.Replace:
                    foreach (var item in e.OldItems!)
                    {
                        RemoveConnectionItem(item);
                    }
                    PruneTies(e.OldItems);
                    foreach (var item in e.NewItems!)
                    {
                        AddConnectionItem(item);
                    }
                    break;
                case NotifyCollectionChangedAction.Move:
                    break;
                default:
                    ReloadConnections();
                    break;
            }
        }

        private void ReloadConnections()
        {
            foreach (var pair in new List<KeyValuePair<object, ConnectionId>>(_connByItem))
            {
                var src = _graph.GetSource(pair.Value);
                var dst = _graph.GetTarget(pair.Value);
                DropConnection(pair.Value, pair.Key);
                RefreshConnected(src);
                RefreshConnected(dst);
            }
            _unresolved.Clear();
            _waiting.Clear();
            var source = ConnectionsSource;
            if (source != null)
            {
                foreach (var item in source)
                {
                    AddConnectionItem(item);
                }
            }
            MarkAllConnectionsDirty();
        }

        private void AddConnectionItem(object? item)
        {
            if (item == null || _connByItem.ContainsKey(item) || _unresolved.Contains(item))
            {
                return;
            }
            TryResolve(item);
        }

        private void RemoveConnectionItem(object? item)
        {
            if (item == null)
            {
                return;
            }
            if (_connByItem.TryGetValue(item, out var cid))
            {
                var src = _graph.GetSource(cid);
                var dst = _graph.GetTarget(cid);
                DropConnection(cid, item);
                RefreshConnected(src);
                RefreshConnected(dst);
            }
            else
            {
                _unresolved.Remove(item);
            }
        }

        private bool TryResolve(object item)
        {
            object? a = _sourcePath.GetValue(item), b = _targetPath.GetValue(item);
            SocketId sa = default, sb = default;
            bool okA = a != null && _socketIdByItem.TryGetValue(a, out sa);
            bool okB = b != null && _socketIdByItem.TryGetValue(b, out sb);
            if (!okA || !okB)
            {
                _unresolved.Add(item);
                if (!okA && a != null)
                {
                    Wait(a, item);
                }
                if (!okB && b != null)
                {
                    Wait(b, item);
                }
                return false;
            }
            SocketId src = sa, dst = sb;
            if (_graph.GetSocketDirection(src) == ESocketDirection.Input && _graph.GetSocketDirection(dst) == ESocketDirection.Output)
            {
                var t = src; src = dst; dst = t;
            }
            var cid = _graph.Connect(src, dst);
            SetAt(_connItems, cid.Value, item);
            _connByItem[item] = cid;
            _tiesDirty |= _ties.Count > 0;
            RefreshConnected(sa);
            RefreshConnected(sb);
            _staticDirty = true;
            MarkAllConnectionsDirty();
            return true;
        }

        private void Wait(object socketItem, object connItem)
        {
            if (!_waiting.TryGetValue(socketItem, out var list))
            {
                _waiting[socketItem] = list = new List<object>();
            }
            list.Add(connItem);
        }

        private void DropConnection(ConnectionId cid, object item)
        {
            _tiesDirty |= _ties.Count > 0;
            // Only the tiles under the removed wire redraw. A full redraw re-rasterized every tile in one frame: a cut of
            // 1.5k of 100k wires held the first frame after it for 2.6 s.
            bool local = !(_drag.Active && !_dragHeld) && CanRefreshTilesLocally();
            if (local)
            {
                StaleTilesUnder(new[] { cid });
            }
            _ctl.Forget(cid);
            _drag.Remove(cid);
            _graph.Disconnect(cid);
            _connItems[cid.Value] = null;
            _connByItem.Remove(item);
            if (local)
            {
                _drawnConnVersion = _graph.ConnectionVersion; // the stale tiles cover the whole change
                _tileWork = true;
                Schedule();
            }
            else
            {
                MarkAllConnectionsDirty();
            }
        }

        #endregion

        #region IInteractionHost

        void IInteractionHost.OnViewportChanged()
        {
            var vp = _ctl.Viewport;
            _syncViewport = true;
            try
            {
                Zoom = vp.Zoom;
                ViewportOffset = vp.Offset.ToPoint();
            }
            finally { _syncViewport = false; }
            _view.Matrix = new Matrix(vp.Zoom, 0, 0, vp.Zoom, vp.Offset.X, vp.Offset.Y);
            if (!double.IsNaN(_lastZoom) && vp.Zoom != _lastZoom)
            {
                OnZoomStep();
            }
            _lastZoom = vp.Zoom;
            _cullDirty = true;
            MarkStaticIfViewEscapes();
            Schedule();
            RaiseViewportChanged();
        }

        void IInteractionHost.OnNodesMoved(IReadOnlyList<NodeId> nodes)
        {
            if (_groupDrag != null)
            {
                OnGroupNodesMoved();
            }
            _syncLocation = true;
            try
            {
                for (int i = 0; i < nodes.Count; i++)
                {
                    var c = ContainerOf(nodes[i]);
                    if (c == null)
                    {
                        MoveDrawn(nodes[i]);
                        continue;
                    }
                    var b = _graph.GetNodeBounds(nodes[i]);
                    c.Location = new Point(b.X, b.Y);
                    int z = _graph.GetZ(nodes[i]);
                    if (Panel.GetZIndex(c) != z)
                    {
                        Panel.SetZIndex(c, z);
                        Diagnostics.ZIndexChanges++;
                    }
                }
            }
            finally { _syncLocation = false; }
            UpdateTieDrag();

            if (_ctl.Mode == EInteractionMode.DraggingNodes && Has(EConnectionRenderFeatures.LiveDragLayer))
            {
                if (_dragHeld)
                {
                    ReleaseDrag(); // a new drag: merge the last one into the static render this starts anyway
                }
                if (!_drag.Active)
                {
                    // Split once per drag: the static layer drops every attached connection, the rigid layer takes the ones
                    // with both ends moving, and the live layer redraws the rest each step.
                    _drag.Begin(_graph, nodes, Has(EConnectionRenderFeatures.RigidDrag));
                    for (int i = 0; i < nodes.Count; i++)
                    {
                        var c = ContainerOf(nodes[i]);
                        if (c != null)
                        {
                            c.IsDragging = true;
                        }
                    }
                    if (CanRideStatic() && _drag.Rebase(_ctl.DragStartPositions))
                    {
                        BeginRide(); // tiles show the pre-drag places
                    }
                    else
                    {
                        StaticSplitChanged(_drag.All);
                        _rigidDirty = true;
                    }
                }
                _liveDirty = true;
            }
            else
            {
                if (_ctl.Mode == EInteractionMode.DraggingNodes)
                {
                    for (int i = 0; i < nodes.Count; i++)
                    {
                        var c = ContainerOf(nodes[i]);
                        if (c != null && !c.IsDragging)
                        {
                            c.IsDragging = true;
                        }
                    }
                }
                _staticDirty = true;
            }
            _cullDirty = true;
            Schedule();
        }

        void IInteractionHost.OnSelectionChanged()
        {
            _syncSelection = true;
            try
            {
                foreach (var c in _nodes)
                {
                    if (c != null && c.Id.HasValue)
                    {
                        bool sel = _ctl.IsSelected(c.Id.Value);
                        if (c.IsSelected != sel)
                        {
                            c.IsSelected = sel;
                        }
                    }
                }
            }
            finally { _syncSelection = false; }
            OnDrawnSelectionChanged();
            int selConns = _ctl.SelectedConnections.Count;
            if (selConns > 0 || _lastSelectedConnectionCount > 0)
            {
                _staticDirty = true;
                _liveDirty = _rigidDirty = _drag.Active;
                Schedule();
            }
            _lastSelectedConnectionCount = selConns;
            RaiseSelectionChanged();
        }

        bool IInteractionHost.CanConnect(SocketId source, SocketId target)
        {
            var cmd = ConnectCommand;
            var req = MakeRequest(source, target);
            if (req == null)
            {
                return false;
            }
            var v = Validate(req);
            SetRejectReason(v.Allowed ? null : v.Reason);
            return v.Allowed && cmd != null && cmd.CanExecute(req);
        }

        private ConnectVerdict Validate(ConnectionRequest req) => ConnectionValidator?.Validate(req) ?? ConnectVerdict.Allow;

        void IInteractionHost.OnConnectRequested(SocketId source, SocketId target)
        {
            var cmd = ConnectCommand;
            var req = MakeRequest(source, target);
            if (cmd != null && req != null && Validate(req).Allowed && cmd.CanExecute(req))
            {
                EnsureBatch();
                cmd.Execute(req);
            }
        }

        void IInteractionHost.OnDisconnectRequested(ConnectionId connection)
        {
            var item = connection.Value < _connItems.Count ? _connItems[connection.Value] : null;
            var cmd = DisconnectCommand;
            if (item != null && cmd != null && cmd.CanExecute(item))
            {
                EnsureBatch();
                cmd.Execute(item);
            }
        }

        void IInteractionHost.OnDeleteNodesRequested(IReadOnlyList<NodeId> nodes)
        {
            var cmd = DeleteNodesCommand;
            if (cmd == null)
            {
                return;
            }
            var items = new List<object>();
            foreach (var n in nodes)
            {
                var item = RecOf(n)?.Item;
                if (item != null)
                {
                    items.Add(item);
                }
            }
            if (items.Count > 0 && cmd.CanExecute(items))
            {
                // Planned before the delete, while the pins' wires are still known.
                var bypass = RerouteBypass.Plan(_graph, nodes, IsReroute);
                EnsureBatch();
                cmd.Execute(items);
                BypassReroutes(bypass);
            }
        }

        void IInteractionHost.OnPendingConnectionChanged(PendingConnection? pending)
        {
            _pending = pending;
            if (pending?.Target == null)
            {
                SetRejectReason(null);
            }
            Socket? target = pending?.Target is SocketId t ? _sockets[t.Value] : null;
            if (_dropTarget != null && _dropTarget != target)
            {
                _dropTarget.DropState = ESocketDropState.None;
            }
            _dropTarget = target;
            if (target != null)
            {
                target.DropState = pending!.Value.CanDrop ? ESocketDropState.Allowed : ESocketDropState.Rejected;
            }
            _overlayDirty = true;
            Schedule();
        }

        void IInteractionHost.OnDragStarted(IReadOnlyList<NodeId> nodes, IReadOnlyList<Vec> from) => OnDragStartedCore(nodes, from);

        void IInteractionHost.OnDragEnded(IReadOnlyList<NodeId> nodes, IReadOnlyList<Vec> from, bool cancelled) => OnDragEndedCore(nodes, from, cancelled);

        void IInteractionHost.OnContextRequested(Vec screen, HitResult hit) => OnContextRequestedCore(screen, hit);

        void IInteractionHost.OnSelectionRectChanged(Box? worldRect)
        {
            _selectionRect = worldRect;
            _overlayDirty = true;
            Schedule();
        }

        private ConnectionRequest? MakeRequest(SocketId source, SocketId target)
        {
            object? s = source.Value < _socketItems.Count ? _socketItems[source.Value] : null;
            object? t = target.Value < _socketItems.Count ? _socketItems[target.Value] : null;
            if (s == null || t == null)
            {
                return null;
            }
            return new ConnectionRequest(s, t, RecOf(_graph.GetSocketNode(source))?.Item, RecOf(_graph.GetSocketNode(target))?.Item);
        }

        #endregion

        #region Input

        protected override void OnMouseDown(MouseButtonEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Handled)
            {
                return;
            }
            var button = Conv.Button(e.ChangedButton);
            if (!button.HasValue)
            {
                return;
            }
            _lastPointer = e.GetPosition(this);
            if (!_activeButton.HasValue)
            {
                UpdateHover(_lastPointer);
            }
            if (!_activeButton.HasValue && !IsKeyboardFocusWithin)
            {
                Focus();
            }
            var mods = Conv.Modifiers();
            if (TryPressZipTie(_lastPointer, e))
            {
                e.Handled = true;
                AfterGesture();
                return;
            }
            if (button == EPointerButton.Left && e.ClickCount == 2 && mods == EInputModifiers.None && !_activeButton.HasValue && TryInsertRerouteAt(_lastPointer))
            {
                e.Handled = true;
                AfterGesture();
                return;
            }
            if (TryPressGroup(_lastPointer, button.Value) || InGesture(UndoBatch.Disconnect, () => _ctl.PointerDown(_lastPointer.ToVec(), button.Value, mods)))
            {
                e.Handled = true;
                if (!_activeButton.HasValue && _ctl.Mode != EInteractionMode.Idle)
                {
                    _activeButton = button;
                    CaptureMouse();
                }
            }
            AfterGesture();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (TryMoveZipTie(e.GetPosition(this)))
            {
                e.Handled = true;
                return;
            }
            if (!_activeButton.HasValue)
            {
                UpdateHover(e.GetPosition(this));
                return;
            }
            _lastPointer = e.GetPosition(this);
            _ctl.PointerMove(_lastPointer.ToVec());
            e.Handled = true;
        }

        protected override void OnMouseUp(MouseButtonEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.ChangedButton == MouseButton.Left && TryReleaseZipTie(e.GetPosition(this)))
            {
                e.Handled = true;
                AfterGesture();
                return;
            }
            var button = Conv.Button(e.ChangedButton);
            if (!button.HasValue || button != _activeButton)
            {
                return;
            }
            _lastPointer = e.GetPosition(this);
            InGesture(UpBatch, () => { _ctl.PointerUp(_lastPointer.ToVec(), button.Value); return true; });
            EndGroupDrag(true);
            e.Handled = true;
            if (_ctl.Mode == EInteractionMode.Idle)
            {
                _activeButton = null;
                ReleaseMouseCapture();
            }
            AfterGesture();
        }

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            base.OnLostMouseCapture(e);
            if (TryReleaseZipTie(_lastPointer))
            {
                return;
            }
            if (!_activeButton.HasValue)
            {
                return;
            }
            var button = _activeButton.Value;
            _activeButton = null;
            InGesture(UpBatch, () => { _ctl.PointerUp(_lastPointer.ToVec(), button); return true; });
            EndGroupDrag(true);
            AfterGesture();
        }

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            base.OnMouseWheel(e);
            if (e.Handled)
            {
                return;
            }
            if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0 && TryWheelRotate(e.GetPosition(this), e.Delta))
            {
                e.Handled = true;
                return;
            }
            _ctl.Wheel(e.GetPosition(this).ToVec(), e.Delta);
            e.Handled = true;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Handled)
            {
                return;
            }
            bool handled = false;
            switch (e.Key)
            {
                case Key.Escape:
                    handled = _ctl.KeyDown(EEditorKey.Escape);
                    if (handled && _activeButton.HasValue)
                    {
                        _activeButton = null;
                        ReleaseMouseCapture();
                    }
                    break;
            }
            if (handled)
            {
                e.Handled = true;
            }
            AfterGesture();
        }

        private void AfterGesture()
        {
            if (_ctl.Mode == EInteractionMode.DraggingNodes)
            {
                return;
            }
            bool wasDragging = false;
            foreach (var c in _nodes)
            {
                if (c != null && c.IsDragging)
                {
                    c.IsDragging = false;
                    wasDragging = true;
                }
            }
            if (_drag.Active && !_dragHeld)
            {
                // The live and rigid layers already show the dropped nodes' connections where they ended. Merging them back
                // into the static layer re-rasterizes all of it on the render thread (run 5: a frame of about 200 ms after
                // each drag), so that waits for the editor to go idle.
                _dragHeld = true;
                if (_staticRides && TryRebaseRide())
                {
                    return; // cheap: no wait for idle
                }
                StartMergeTimer();
                return;
            }
            if (wasDragging)
            {
                _staticDirty = true;
                Schedule();
            }
        }

        /// <summary>A finished drag whose connections are still split off the static layer, waiting for the merge.</summary>
        private bool _dragHeld;
        private DispatcherTimer? _mergeTimer;

        /// <summary>Idle time after a drag before its connections merge back into the static layer.</summary>
        public static TimeSpan DragMergeDelay { get; set; } = TimeSpan.FromMilliseconds(300);

        private void StartMergeTimer()
        {
            if (_mergeTimer == null)
            {
                _mergeTimer = new DispatcherTimer(DispatcherPriority.ApplicationIdle, Dispatcher);
                _mergeTimer.Tick += (_, __) =>
                {
                    _mergeTimer.Stop();
                    if (!_dragHeld)
                    {
                        return;
                    }
                    if (_ctl.Mode != EInteractionMode.Idle || ZoomSettling)
                    {
                        _mergeTimer.Start();
                        return;
                    }
                    if (_staticRides && TryRebaseRide())
                    {
                        return;
                    }
                    if (TryMergeLocally())
                    {
                        return;
                    }
                    _staticDirty = true; // the static render merges the held drag first
                    Schedule();
                };
            }
            _mergeTimer.Stop();
            _mergeTimer.Interval = DragMergeDelay;
            _mergeTimer.Start();
        }

        /// <summary>Ends the drag split, held or not: everything goes back to the static layer on its next render.</summary>
        private void ReleaseDrag()
        {
            _dragHeld = false;
            _mergeTimer?.Stop();
            if (!_drag.Active)
            {
                return;
            }
            if (_staticRides)
            {
                EndRide();
                _drag.Clear();
                _liveDirty = _rigidDirty = true;
                return;
            }
            var split = new List<ConnectionId>(_drag.All);
            _drag.Clear();
            StaticSplitChanged(split);
            _liveDirty = _rigidDirty = true;
            Schedule();
        }

        /// <summary>
        /// The set of connections the static layer leaves out changed (a drag split or merge). The single-bitmap path
        /// redraws. With tiles, only the tiles under those connections go stale, and the visible ones redraw this frame
        /// (<see cref="TilePlan.MustDrawNow"/>): until then they show the dragged wires where the node was. Redrawing every
        /// visible tile in the mouse-down frame stalled a drag start at overview, where each tile holds hundreds of wires;
        /// falls back to that refresh only when a level is still building.
        /// </summary>
        /// <summary>
        /// A drag that moves every connection rigidly (every node selected) leaves the static tiles as they are and moves them
        /// by the drag offset instead. Splitting re-rasterized every wire into the rigid layer on the render thread: a first
        /// frame of about 180 ms at 500/5000. Anything that would draw tiles or the rigid layer ends the ride first
        /// (<see cref="EndRideIfNeeded"/>).
        /// </summary>
        private bool _staticRides;

        /// <summary>The ride ended; the next tile pass drops the shift in the same frame that redraws the tiles.</summary>
        private bool _staticShiftReset;

        private readonly TranslateTransform _staticShift = new TranslateTransform();

        private bool CanRideStatic()
            => _drag.Boundary.Count == 0 && _drag.Rigid.Count > 0 && _drag.Rigid.Count == _graph.ConnectionCount
               && UseTiles && _tilesShown && _tileCur != null && _tilePrev == null && !StaleIn(ViewWorld())
               && !_staticDirty && !_tileWork && !_tileRefresh && !_rigidDirty && !_staticShiftReset;

        /// <summary>Stale tiles off screen wait to redraw until they come into view; a ride may start or go on until one would.</summary>
        private bool StaleIn(Box view)
        {
            foreach (var k in _tileStale)
            {
                if (_tileCur!.WorldBox(k).Intersects(view))
                {
                    return true;
                }
            }
            return false;
        }

        private Box ShiftedView(double dx, double dy) { Box v = ViewWorld(); return new Box(v.X + dx, v.Y + dy, v.Width, v.Height); }

        private void BeginRide()
        {
            _staticRides = true;
            _staticShift.X = _staticShift.Y = 0;
            var host = _connLayer!.Host(1);
            if (!ReferenceEquals(host.Transform, _staticShift))
            {
                host.Transform = _staticShift;
            }
            Diagnostics.StaticRides++;
        }

        /// <summary>Every tile shows wires at their pre-drag place: all of them redraw, and the shift goes with that pass.</summary>
        private void EndRide()
        {
            _staticRides = false;
            _staticShiftReset = true;
            _tileRefresh = true;
            _tileWork = true;
            Schedule();
        }

        /// <summary>
        /// A held drop of a ride: every wire moved by the shift the tiles show, so the tiles stay and the level's grid moves
        /// by it in the same frame the shift goes. The old merge redrew every tile, and the render thread rasterized all of
        /// them in one frame: about 295 ms after a select-all drop at 500/5000 (run C A/B). False, and nothing changes, when
        /// the nodes no longer move together or a connection was added or removed; the merge then redraws as before.
        /// </summary>
        /// <summary>
        /// A held drop that did not ride: only the dragged wires are missing from the tiles (the split left them out), so only
        /// the tiles under them where they ended redraw, old bitmaps up until then. The merge used to set a full content
        /// redraw: every visible tile redrew, then a render-thread frame of about 290 ms after a single-node drop (run D A/B).
        /// False when the tiles cannot take a local change; the caller redraws everything as before.
        /// </summary>
        private bool TryMergeLocally()
        {
            if (!_dragHeld || _staticRides || !_drag.Active)
            {
                return false;
            }
            if (!(UseTiles && _tilesShown && _tileCur != null && _tilePrev == null && !_staticDirty && !_tileRefresh))
            {
                return false;
            }
            ReleaseDrag(); // stales the tiles under the split wires and queues the tile pass
            _drawnConnVersion = _graph.ConnectionVersion;
            Diagnostics.LocalMerges++;
            Schedule();
            return true;
        }

        private bool TryRebaseRide()
        {
            var cur = _tileCur;
            if (cur == null || _tilePrev != null || _staticDirty || _tileRefresh || _drag.Rigid.Count != _graph.ConnectionCount || _drag.Boundary.Count != 0)
            {
                return false;
            }
            // The tiles show the wires where the ride began, so any offset the nodes still share is right, not only the shift
            // last shown: a pointer-up away from the last move lands the nodes there in the same call.
            if (!_drag.TryCommonOffset(_graph, out var shift))
            {
                return false;
            }
            // The shifted tiles show at once, but their grid sits off the one a fresh level has, so wires crossing tile edges
            // differ from a full redraw (run C: 0.65% of the screen; rounding the shift to device pixels or texels left 0.46%).
            // A fresh level at the same scale replaces them over frames, the shifted one shown until it covers the view.
            cur.MoveOrigin(shift);
            // Every wire moved: kept levels show them where they were, and this one's grid now sits off a fresh level's.
            ClearParkedTiles();
            cur.Settled = false;
            _tilePrev = cur;
            _tileCur = null;
            _tileWork = true;
            _staticShift.X = _staticShift.Y = 0;
            _staticRides = false;
            _dragHeld = false;
            _mergeTimer?.Stop();
            _drag.Clear();
            _drawnConnVersion = _graph.ConnectionVersion;
            _liveDirty = _rigidDirty = true;
            Diagnostics.StaticRebases++;
            Schedule();
            return true;
        }

        /// <summary>Before any tile or rigid render: a ride cannot take either, so it turns back into a plain split.</summary>
        private void EndRideIfNeeded()
        {
            if (!_staticRides)
            {
                return;
            }
            if (!(_staticDirty || _tileWork || _tileRefresh || _rigidDirty || _tilePrev != null || !UseTiles))
            {
                return;
            }
            if (_dragHeld)
            {
                ReleaseDrag();
                return;
            }
            EndRide();
            _rigidDirty = _liveDirty = true;
        }

        private void StaticSplitChanged(IEnumerable<ConnectionId> connections)
        {
            if (UseTiles && _tilesShown && _tileCur != null && _tilePrev == null)
            {
                StaleTilesUnder(connections);
                _tileWork = true;
            }
            else if (UseTiles && _tilesShown)
            {
                _tileRefresh = true;
                _tileWork = true;
            }
            else
            {
                _staticDirty = true;
            }
        }

        #endregion

        #region Rendering

        private void OnViewportDpChanged()
        {
            if (_syncViewport)
            {
                return;
            }
            _ctl.SetViewport(new Viewport(Zoom, ViewportOffset.ToVec()));
        }

        private static void OnLookChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var ed = (NodeGraphView)d;
            ed._pens.Clear();
            ed._staticDirty = ed._liveDirty = ed._rigidDirty = ed._overlayDirty = ed._gridDirty = true;
            ed.Schedule();
        }

        private void MarkAllConnectionsDirty([CallerMemberName] string site = "")
        {
            Diagnostics.CountStaticDirty(site);
            if (_drag.Active && !_dragHeld)
            {
                _liveDirty = _rigidDirty = true;
            }
            else
            {
                _staticDirty = true;
            }
            Schedule();
        }

        /// <summary>The static layer was drawn mid-zoom with <see cref="LayerCache.GestureMargin"/>; the settle redraws it with the full one.</summary>
        private bool _staticPlanThin;

        private void MarkStaticIfViewEscapes()
        {
            if (UseTiles)
            {
                _tileWork = true;
                return;
            }
            if (!_hasStaticPlan)
            {
                _staticDirty = true;
                return;
            }
            // Mid-zoom the bitmap stretches; it is redrawn only if the view leaves it. Once settled, a new scale redraws it sharp.
            if (LayerCache.NeedsRedraw(_staticPlan, ViewWorld(), DeviceScalePerWorld, !ZoomSettling))
            {
                _staticDirty = true;
            }
        }

        private long _frame;
        private TimeSpan _lastRenderingTime = TimeSpan.MinValue;

        private void Schedule()
        {
            if (_hooked)
            {
                return;
            }
            _hooked = true;
            _frameSource.Frame += _onRendering;
        }

        private void Unhook()
        {
            if (!_hooked)
            {
                return;
            }
            _hooked = false;
            _frameSource.Frame -= _onRendering;
        }

        /// <summary>Where frames come from; tests swap in a source they drive by hand.</summary>
        internal IFrameSource FrameSource
        {
            get => _frameSource;
            set
            {
                bool hooked = _hooked;
                Unhook();
                _frameSource = value ?? throw new ArgumentNullException(nameof(value));
                if (hooked)
                {
                    Schedule();
                }
            }
        }

        /// <summary>No frame is scheduled, no timer is armed and no zoom is settling: the editor does nothing until something changes.</summary>
        internal bool IsIdle
            => !_hooked && _settleTimer?.IsEnabled != true && _mergeTimer?.IsEnabled != true && _lingerTimer?.IsEnabled != true && !ZoomSettling;

        private void OnRendering(TimeSpan renderingTime)
        {
            Unhook();
            if (_tiesDirty)
            {
                _tiesDirty = false;
                RefreshZipTies();
            }
            // Rendering can fire more than once per frame; RenderingTime only advances on real frames.
            if (renderingTime != _lastRenderingTime)
            {
                if (_lastRenderingTime != TimeSpan.MinValue)
                {
                    _lastFrameGapMs = (renderingTime - _lastRenderingTime).TotalMilliseconds;
                }
                _lastRenderingTime = renderingTime;
                _frame++;
            }
            if (!IsLoaded)
            {
                return;
            }
            OnSettleFrame();
            long t0 = EditorDiagnostics.Now();
            var d = Diagnostics;
            if (_dragHeld && _staticRides)
            {
                TryRebaseRide();
            }
            if (_graph.ConnectionVersion != _drawnConnVersion && (!_drag.Active || _dragHeld))
            {
                _staticDirty = true;
            }
            EndRideIfNeeded();
            if (_staticDirty && _dragHeld)
            {
                ReleaseDrag(); // any static render merges a held drag: it costs the same
            }
            if (_drag.Active && !_rigidDirty)
            {
                TrackRigid();
            }
            EndRideIfNeeded();
            if (_unrealized.Count > 0)
            {
                RealizePending();
            }
            if (_realizeDirty || _cullDirty)
            {
                ApplyRealization();
            }
            if (_cullDirty)
            {
                _cullDirty = false;
                long tc = EditorDiagnostics.Now();
                CullContainers();
                d.CullMs += EditorDiagnostics.Since(tc);
            }
            // Realizing and culling can queue static or tile work too (dropping a control sets _staticDirty). A tile pass under a
            // ride drew with every wire dragged: empty tiles under the ride's shift, so a select-all drag past the view edge
            // showed no wires until the drop (Task G, V).
            EndRideIfNeeded();
            if (_staticDirty || _tileWork || _liveDirty || _rigidDirty)
            {
                _renderWatch.Restart();
                // While a load realizes nodes, each batch resolves connections; wires draw once the view's nodes are in, then
                // once at the end.
                bool holdStatic = RealizationPacer.HoldWires(_unrealized.Count, WaitingInView(), _inViewWiresDrawn);
                if (holdStatic && (_staticDirty || _tileWork))
                {
                    Schedule();
                }
                if (!holdStatic && (UseTiles || _tilesShown) && (_staticDirty || _tileWork))
                {
                    bool content = _staticDirty;
                    _staticDirty = _tileWork = false;
                    if (content && _unrealized.Count > 0)
                    {
                        _inViewWiresDrawn = true;
                    }
                    long ts = EditorDiagnostics.Now();
                    if (RenderTiles(content))
                    {
                        d.StaticRenders++;
                        d.StaticRenderMs += EditorDiagnostics.Since(ts);
                        d.LastStaticDrawn = DrawnConnectionCount;
                        d.LastStaticCacheWidth = d.LastStaticCacheHeight = 0;
                    }
                }
                // Tile work RenderTiles deferred to a later frame (margin tiles, or a settle redraw held behind a node cache
                // rollout) stays pending. Clearing it here dropped the settle redraw: after a zoom-in the wires stayed stretched
                // until the next pan. Only the single-bitmap path has no use for the flag.
                if (!(UseTiles || _tilesShown))
                {
                    _tileWork = false;
                }
                if (_staticDirty && _tilesShown)
                {
                    Schedule(); // changed during the tile pass: the next tile pass takes it
                }
                if (TilePlan.SingleBitmapMayDraw(_staticDirty, holdStatic, _tilesShown))
                {
                    _staticDirty = false;
                    if (_unrealized.Count > 0)
                    {
                        _inViewWiresDrawn = true;
                    }
                    long ts = EditorDiagnostics.Now();
                    RenderStatic();
                    d.StaticRenders++;
                    d.StaticRenderMs += EditorDiagnostics.Since(ts);
                    d.LastStaticDrawn = DrawnConnectionCount;
                    d.LastStaticGeometries = _lastGeometries;
                    d.LastStaticCacheWidth = _staticPlan.Cached ? (int)Math.Ceiling(_staticPlan.PixelWidth) : 0;
                    d.LastStaticCacheHeight = _staticPlan.Cached ? (int)Math.Ceiling(_staticPlan.PixelHeight) : 0;
                }
                if (_rigidDirty)
                {
                    _rigidDirty = false;
                    long tr = EditorDiagnostics.Now();
                    RenderRigid();
                    d.RigidRenders++;
                    d.RigidRenderMs += EditorDiagnostics.Since(tr);
                }
                if (_liveDirty)
                {
                    _liveDirty = false;
                    long tl = EditorDiagnostics.Now();
                    RenderLive();
                    d.LiveRenders++;
                    d.LiveRenderMs += EditorDiagnostics.Since(tl);
                }
                _renderWatch.Stop();
                LastConnectionRenderMilliseconds = _renderWatch.Elapsed.TotalMilliseconds;
            }
            if (_overlayDirty)
            {
                _overlayDirty = false;
                RenderOverlay();
            }
            SnapTiles();
            d.EditorFrames++;
            d.EditorFrameMs += EditorDiagnostics.Since(t0);
        }

        #region Paced load

        private readonly List<NodeContainer> _unrealized = new List<NodeContainer>();
        private readonly RealizationPacer _pacer = new RealizationPacer();
        private long _prepareFrame = -1;
        private int _preparedThisFrame;
        private double _lastRealizeMs;
        private int _pendingInView;
        private bool _inViewWiresDrawn;
        // Nodes in view a load has shown whose sockets have not registered yet (they register on Loaded).
        private readonly List<NodeContainer> _inViewLoading = new List<NodeContainer>();

        private int WaitingInView()
        {
            _inViewLoading.RemoveAll(c => c.IsLoaded);
            return _pendingInView + _inViewLoading.Count;
        }

        /// <summary>
        /// Whether a load shows its first <see cref="RealizationPacer.FirstBatch"/> nodes at once and realizes the rest over the
        /// following frames. Run 5 loaded 500 nodes and 5000 connections in one frame of 2511 ms: layout of every node,
        /// the Loaded broadcast and a GC. On by default.
        /// </summary>
        public bool PaceLoad { get; set; } = true;

        /// <summary>Node containers a load has created but not realized yet; 0 once every node is shown.</summary>
        public int PendingNodeCount => _unrealized.Count;

        private void DeferIfLoadIsLarge(NodeContainer c)
        {
            if (_prepareFrame != _frame)
            {
                _prepareFrame = _frame;
                _preparedThisFrame = 0;
            }
            if (++_preparedThisFrame <= RealizationPacer.FirstBatch || !PaceLoad)
            {
                return;
            }
            // A collapsed container skips its template, measure and arrange until it is shown. Its sockets register then,
            // and its connections resolve with them.
            c.Pending = true;
            c.Visibility = Visibility.Collapsed;
            if (_unrealized.Count == 0)
            {
                _pacer.Reset();
                _lastRealizeMs = 0;
                _inViewWiresDrawn = false;
                _pendingInView = 1;
            }
            _unrealized.Add(c);
        }

        private void RealizePending()
        {
            double now = NowMs();
            int n = _pacer.Next(_lastRealizeMs > 0 ? now - _lastRealizeMs : 0);
            _lastRealizeMs = now;
            Box view = ViewWorld();
            Box keep = view.Inflate(Math.Max(view.Width, view.Height) * 0.1);
            // Nodes in view first, then the rest in item order.
            for (int pass = 0; pass < 2 && n > 0; pass++)
            {
                for (int i = 0; i < _unrealized.Count && n > 0; i++)
                {
                    var c = _unrealized[i];
                    if (pass == 0 && !keep.Contains(c.Location.ToVec()))
                    {
                        continue;
                    }
                    c.Pending = false;
                    c.Visibility = Visibility.Visible;
                    _unrealized.RemoveAt(i--);
                    if (pass == 0)
                    {
                        _inViewLoading.Add(c);
                    }
                    n--;
                    Diagnostics.NodesRealizedLate++;
                }
            }
            _pendingInView = 0;
            foreach (var c in _unrealized)
            {
                if (keep.Contains(c.Location.ToVec()))
                {
                    _pendingInView++;
                }
            }
            if (_unrealized.Count == 0)
            {
                _staticDirty = true;
                _inViewLoading.Clear();
            }
            _cullDirty = true;
            Schedule();
        }

        #endregion

        private void CullContainers()
        {
            bool cull = CullNodes;
            Box view = _ctl.Viewport.VisibleWorld(ActualWidth, ActualHeight);
            Box keep = view.Inflate(Math.Max(view.Width, view.Height) * 0.1);
            int visible = 0;
            foreach (var c in _nodes)
            {
                if (c == null || !c.Id.HasValue || c.Pending)
                {
                    continue;
                }
                Box b = _graph.GetNodeBounds(c.Id.Value);
                // Nodes not measured yet have no size; keep them visible so they can measure.
                // Dragged nodes are culled like the rest. Forcing them visible showed every node at a select-all drag start
                // and set off a bitmap cache rollout over all of them (run 5, 500/5000: 390 visibility changes in one frame).
                bool show = !cull || b.Width == 0 || keep.Intersects(b);
                var want = show ? Visibility.Visible : Visibility.Hidden;
                if (c.Visibility != want)
                {
                    c.Visibility = want;
                    Diagnostics.VisibilityChanges++;
                }
                if (show)
                {
                    visible++;
                }
            }
            visible += VisibleDrawnCount();
            VisibleNodeCount = visible;

            double scale = TargetNodeCacheScale();
            _nodesCached = NodeCachePolicy.WantCache(CacheNodes, _nodesCached, visible, scale, NodeCacheMaxScale, NodeCacheMinVisible);
            CacheMode? cache = _nodesCached ? NodeCache(scale) : null;
            // Going live is cheap, so it is not budgeted. A new cache costs render-thread time even on a hidden node: home run F
            // (500/5000 zoom) showed each frame that switched N hidden nodes followed by a stall of about 3 Mcycles per node
            // (376 nodes then 1199 Mcycles, 244 then 693). So every new cache shares NodeCacheChangesPerFrame, visible nodes
            // first, and a node's first frame is skipped.
            // Cost units: 1 per node plus 1 per NodeCachePixelUnit device pixels (home run G: 16 visible switches cost about
            // 80 Mcycles at 100/1000 overview, where nodes are big, and 35 at 500/5000). Hidden nodes keep their old cache
            // until they show: a new cache costs render-thread time even on a hidden node (run F: about 3 Mcycles each), and
            // run H showed a hidden rollout running on into the idle phase. Tile margin work yields to cache frames.
            // The fixed budget left the render thread idle on small nodes (run A1, 500/5000: 14 switches a frame at 27-40
            // Mcycles, every frame on vsync, sharp 306 ms) and overran it on big ones (100/1000: 50 ms frames). So the budget
            // follows the frame cadence: after a cache frame that kept vsync it grows a quarter, after one that missed it shrinks.
            if (_lastNodeCacheFrame == _frame - 1 && _lastFrameGapMs > 0)
            {
                _nodeCacheGain = NodeCachePolicy.NextGain(_nodeCacheGain, _lastFrameGapMs, NodeCacheGainMin, NodeCacheGainMax);
            }
            double budget = NodeCacheChangesPerFrame * 1.5 * _nodeCacheGain;
            bool deferred = false;
            int changed = 0;
            // Soft nodes first: a node whose current bitmap is already sharp at this scale (live, or cached at or above it)
            // can wait. The budget goes to the nodes the user sees stretched (final run: 500/5000 sharp 325 ms while the
            // rollout spent its budget in node order).
            for (int pass = cache != null ? 0 : 1; pass < 2; pass++)
            {
                foreach (var c in _nodes)
                {
                    if (c == null || ReferenceEquals(c.CacheMode, cache))
                    {
                        continue;
                    }
                    if (c.CacheMode != null && !ReferenceEquals(c.CacheMode, c.EditorCache))
                    {
                        continue; // the app's own cache
                    }
                    bool visibleNode = c.Visibility == Visibility.Visible;
                    if (cache != null)
                    {
                        if (!visibleNode)
                        {
                            continue;
                        }
                        if (pass == 0 && NodeCachePolicy.IsSharp((c.CacheMode as BitmapCache)?.RenderAtScale, scale))
                        {
                            continue;
                        }
                        // A node's first frame draws it live. Caching it in that frame would rasterize it twice on the render
                        // thread. A node with no size yet is skipped; getting a size marks the cull dirty again.
                        if (c.SizedFrame < 0)
                        {
                            continue;
                        }
                        if (_frame - c.SizedFrame < 2)
                        {
                            deferred = true;
                            continue;
                        }
                        if (budget <= 0)
                        {
                            deferred = true;
                            continue;
                        }
                        double px = c.ActualWidth * c.ActualHeight * scale * scale;
                        budget -= 1 + px / NodeCachePixelUnit;
                        changed++;
                        Diagnostics.VisibleCacheModeChanges++;
                    }
                    c.CacheMode = cache;
                    c.EditorCache = cache;
                    Diagnostics.CacheModeChanges++;
                }
            }
            CacheDrawn(cache, scale, ref budget, ref deferred, ref changed);
            if (changed > 0)
            {
                _lastNodeCacheFrame = _frame;
            }
            if (deferred)
            {
                _cullDirty = true;
                Schedule();
            }
            if (_nodeSharp.Waiting && _nodeSharp.Frame(NowMs(), VisibleNodesSharp(scale)) is double softMs)
            {
                Diagnostics.NodeSharpEvents++;
                Diagnostics.LastNodeSharpMs = softMs;
                Diagnostics.NodeSharpMaxMs = Math.Max(Diagnostics.NodeSharpMaxMs, softMs);
            }
        }

        /// <summary>
        /// Milliseconds since the last zoom step while some visible node still shows a bitmap stretched up, else 0. See
        /// <see cref="EditorDiagnostics.LastNodeSharpMs"/> for finished waits.
        /// </summary>
        public double NodesSoftForMs => _nodeSharp.SoftFor(NowMs());

        /// <summary>Every visible node draws live or through a bitmap not stretched up at <paramref name="scale"/>.</summary>
        private bool VisibleNodesSharp(double scale)
        {
            foreach (var c in _nodes)
            {
                if (c == null || c.Visibility != Visibility.Visible)
                {
                    continue;
                }
                if (!ReferenceEquals(c.CacheMode, c.EditorCache))
                {
                    continue; // the app's own cache is the app's choice
                }
                if (!NodeCachePolicy.IsSharp((c.CacheMode as BitmapCache)?.RenderAtScale, scale))
                {
                    return false;
                }
            }
            foreach (var id in _viewNodes)
            {
                if (RecOf(id) is { Shown: true } r && !NodeCachePolicy.IsSharp(r.ImageScale, scale))
                {
                    return false;
                }
            }
            return true;
        }

        protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
        {
            base.OnDpiChanged(oldDpi, newDpi);
            _nodeCache = null;
            _staticDirty = _rigidDirty = _liveDirty = _cullDirty = _gridDirty = true;
            Schedule();
        }

        private Box ViewWorld() => _ctl.Viewport.VisibleWorld(ActualWidth, ActualHeight);

        /// <summary>Device pixels per world unit: zoom times the monitor DPI scale.</summary>
        private double DeviceScalePerWorld => _ctl.Viewport.Zoom * DeviceScale;

        private LayerCachePlan PlanLayer(Box view, double margin = LayerCache.CachedMargin)
            => LayerCache.Plan(view, DeviceScalePerWorld, Has(EConnectionRenderFeatures.Cache), MaxCachePixels, margin);

        private void RenderStatic()
        {
            if (_connLayer == null)
            {
                return;
            }
            Box view = ViewWorld();
            // A drag start keeps the drawn region when it still covers the view at this scale, so the bitmap keeps its size.
            // Run 5 switched to a thinner margin there and a frame of about 200 ms followed; whether a resized bitmap is the
            // cause is open, and frames.csv static_px_w/h now records the size. Mid-zoom the margin is thin: a zoom-in only
            // shrinks the view, and the redraw is sharper the smaller it is.
            bool keepPlan = _drag.Active && _hasStaticPlan && !LayerCache.NeedsRedraw(_staticPlan, view, DeviceScalePerWorld, settled: true);
            if (!keepPlan)
            {
                _staticPlan = PlanLayer(view, ZoomSettling ? LayerCache.GestureMargin : LayerCache.CachedMargin);
                _staticPlanThin = ZoomSettling;
            }
            _hasStaticPlan = true;
            _drawnConnVersion = _graph.ConnectionVersion;
            bool gridLayer = _staticPlan.Cached && Has(EConnectionRenderFeatures.GridLayer);
            RenderGridLayer(gridLayer);
            _query.Clear();
            _graph.QueryConnections(_staticPlan.Region, _query);
            BeginBatches(_staticPlan.Cached);
            int drawn = 0;
            for (int i = 0; i < _query.Count; i++)
            {
                var id = _query[i];
                if (_drag.Active && _drag.All.Contains(id))
                {
                    continue;
                }
                AddCurve(id);
                drawn++;
            }
            DrawnConnectionCount = drawn;
            // The grid never goes into the wire bitmap: it lives in slot 0, under the group slot, so groups cover it.
            Present(_connLayer[1], _staticPlan, grid: false);
        }

        /// <summary>
        /// The grid in its own cached visual, redrawn only when the view leaves it or the scale or tile changes. With
        /// <paramref name="use"/> false it is redrawn with every static pass over the static plan's region. Either way it stays in
        /// slot 0, the bottom of the layer stack, below the groups (slot 4), the wires and the nodes.
        /// </summary>
        private void RenderGridLayer(bool use)
        {
            var visual = _connLayer![0];
            if (!use)
            {
                _hasGridPlan = false;
                Present(visual, _staticPlan, grid: GridTile(out _) != null, batches: false);
                return;
            }
            var tile = GridTile(out bool tileChanged);
            Box view = ViewWorld();
            bool dirty = _gridDirty;
            _gridDirty = false;
            if (_hasGridPlan && !dirty && !tileChanged && !LayerCache.NeedsRedraw(_gridPlan, view, DeviceScalePerWorld, !ZoomSettling))
            {
                return;
            }
            _gridPlan = PlanLayer(view);
            _hasGridPlan = true;
            Present(visual, _gridPlan, grid: tile != null, batches: false);
            Diagnostics.GridRenders++;
        }

        /// <summary>Connections with both ends on the dragged nodes: drawn once at the current positions, then moved by a transform.</summary>
        private void RenderRigid()
        {
            if (_connLayer == null)
            {
                return;
            }
            var visual = _connLayer[2];
            var host = _connLayer.Host(2);
            _rigidShift.X = _rigidShift.Y = 0;
            if (!ReferenceEquals(host.Transform, _rigidShift))
            {
                host.Transform = _rigidShift;
            }
            if (_drag.Active && _drag.Rigid.Count > 0)
            {
                _rigidPlan = PlanLayer(ViewWorld());
                BeginBatches(_rigidPlan.Cached);
                for (int i = 0; i < _drag.Rigid.Count; i++)
                {
                    if (_rigidPlan.Region.Intersects(_graph.GetConnectionBounds(_drag.Rigid[i])))
                    {
                        AddCurve(_drag.Rigid[i]);
                    }
                }
                _drag.Rebase(_graph);
                Present(visual, _rigidPlan, grid: false);
            }
            else
            {
                BeginBatches();
                Present(visual, null, grid: false);
            }
        }

        /// <summary>
        /// Each frame of a drag: move the rigid layer by the common node offset. If the nodes stopped moving together, or the
        /// shifted view left the drawn region, redraw instead.
        /// </summary>
        private void TrackRigid()
        {
            if (_drag.Rigid.Count == 0)
            {
                return;
            }
            if (_staticRides)
            {
                if (_drag.TryCommonOffset(_graph, out var shift) && !StaleIn(ShiftedView(-shift.X, -shift.Y)))
                {
                    FillRideTiles(shift); // tiles the shifted view reaches draw under the ride
                    if (Covers(_tileCur!, ShiftedView(-shift.X, -shift.Y)))
                    {
                        if (_staticShift.X != shift.X || _staticShift.Y != shift.Y)
                        {
                            _staticShift.X = shift.X;
                            _staticShift.Y = shift.Y;
                            Diagnostics.RigidMoves++;
                        }
                        return;
                    }
                }
                EndRide(); // the tiles do not cover the shifted view, or the nodes stopped moving together: split
                _rigidDirty = _liveDirty = true;
                if (_dragHeld)
                {
                    ReleaseDrag();
                    return;
                }
            }
            if (!_drag.TryCommonOffset(_graph, out var offset))
            {
                _drag.Demote();
                _rigidDirty = _liveDirty = true;
                return;
            }
            Box view = ViewWorld();
            var local = new Box(view.X - offset.X, view.Y - offset.Y, view.Width, view.Height);
            if (LayerCache.NeedsRedraw(_rigidPlan, local, DeviceScalePerWorld, !ZoomSettling))
            {
                _rigidDirty = true;
                return;
            }
            if (_rigidShift.X != offset.X || _rigidShift.Y != offset.Y)
            {
                _rigidShift.X = offset.X;
                _rigidShift.Y = offset.Y;
                Diagnostics.RigidMoves++;
            }
        }

        private void RenderLive()
        {
            if (_connLayer == null)
            {
                return;
            }
            BeginBatches(split: true);
            if (_drag.Active)
            {
                for (int i = 0; i < _drag.Boundary.Count; i++)
                {
                    AddCurve(_drag.Boundary[i]);
                }
            }
            Present(_connLayer[3], null, grid: false);
        }

        /// <summary>
        /// Writes the pending geometry groups into <paramref name="visual"/>. A cached plan clips the content to its region, so
        /// the bitmap has a known size, and puts a bitmap cache at the plan's scale on the visual.
        /// </summary>
        private void Present(DrawingVisual visual, LayerCachePlan? plan, bool grid, bool batches = true, Vec shift = default)
        {
            bool cached = plan.HasValue && plan.Value.Cached;
            using (var dc = visual.RenderOpen())
            {
                if (cached)
                {
                    var clip = new RectangleGeometry(plan!.Value.Region.ToRect());
                    clip.Freeze();
                    dc.PushClip(clip);
                }
                if (grid && plan.HasValue)
                {
                    DrawGrid(dc, plan.Value.Region);
                }
                // Geometry is in world space; a tile level's grid sits at shift, so its tiles draw at world minus shift.
                bool moved = shift.X != 0 || shift.Y != 0;
                if (moved)
                {
                    dc.PushTransform(new TranslateTransform(-shift.X, -shift.Y));
                }
                if (batches)
                {
                    _lastGeometries = _groups.Count;
                    FlushBatches(dc);
                }
                if (moved)
                {
                    dc.Pop();
                }
                if (cached)
                {
                    dc.Pop();
                }
            }
            if (cached)
            {
                double scale = plan!.Value.Scale;
                if (!(visual.CacheMode is BitmapCache bc && bc.RenderAtScale == scale))
                {
                    var cache = new BitmapCache(scale) { EnableClearType = false, SnapsToDevicePixels = false };
                    cache.Freeze();
                    visual.CacheMode = cache;
                }
            }
            else if (visual.CacheMode != null)
            {
                visual.CacheMode = null;
            }
        }

        private void DrawGrid(DrawingContext dc, Box region)
        {
            var tile = GridTile(out _);
            if (tile != null)
            {
                dc.DrawRectangle(tile, null, region.ToRect());
            }
        }

        /// <summary>The grid tile for the current zoom, or null without a grid. <paramref name="changed"/> is true when it was rebuilt.</summary>
        private DrawingBrush? GridTile(out bool changed)
        {
            changed = false;
            var brush = GridBrush;
            double zoom = _ctl.Viewport.Zoom;
            var style = GridStyle;
            int every = GridMajorEvery;
            var major = style == EGridStyle.Lines ? GridMajorBrush : null;
            // Lines: the tile is one major cell; dots: one cell.
            double minor = style == EGridStyle.Lines ? GridLines.MinorSpacing(GridSpacing, every, zoom) : LayerCache.GridSpacing(GridSpacing, zoom);
            if (brush == null || minor <= 0)
            {
                changed = _gridTile != null;
                _gridTile = null;
                return null;
            }
            double dot = (style == EGridStyle.Lines ? GridLineThickness : GridDotPixels) / zoom;
            double majorDot = GridMajorThickness / zoom;
            // Lines: the minors fade out before the level switch and the next level's minors start out looking like the
            // majors they were, so crossing a switch (16 -> 128 world units at zoom 0.5 by default) shows no jump.
            // Quantized to 1/32 so a zoom gesture rebuilds the tile at most a few dozen times per level.
            double opacity = 1, promote = 0;
            if (style == EGridStyle.Lines)
            {
                double px = minor * zoom;
                opacity = Math.Round(GridLines.MinorOpacity(px) * 32) / 32;
                promote = major == null ? 0 : Math.Round(GridLines.MinorPromotion(px, every) * 32) / 32;
            }
            double fade = opacity * 64 + promote;
            if (_gridTile == null || _gridTileSpacing != minor || _gridTileDot != dot || !ReferenceEquals(_gridTileBrush, brush)
                || _gridTileStyle != style || (style == EGridStyle.Lines && (_gridTileEvery != every || _gridTileMajorDot != majorDot || _gridTileFade != fade || !ReferenceEquals(_gridTileMajorBrush, major))))
            {
                double size = style == EGridStyle.Lines ? minor * every : minor;
                // One tile in world units, anchored at the world origin, so the grid stays put as the view moves.
                var group = new DrawingGroup();
                group.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, size, size))));
                if (style == EGridStyle.Lines)
                {
                    double minorDot = dot + (majorDot - dot) * promote;
                    var lines = new StreamGeometry();
                    using (var ctx = lines.Open())
                    {
                        for (int i = major == null ? 0 : 1; i < every; i++)
                        {
                            AddRect(ctx, new Rect(i * minor, 0, minorDot, size));
                            AddRect(ctx, new Rect(0, i * minor, size, minorDot));
                        }
                    }
                    lines.Freeze();
                    if (opacity > 0)
                    {
                        group.Children.Add(new GeometryDrawing(FadedMinorBrush(brush, major, opacity, promote), null, lines));
                    }
                    if (major != null)
                    {
                        var majors = new StreamGeometry();
                        using (var ctx = majors.Open())
                        {
                            AddRect(ctx, new Rect(0, 0, majorDot, size));
                            AddRect(ctx, new Rect(0, 0, size, majorDot));
                        }
                        majors.Freeze();
                        group.Children.Add(new GeometryDrawing(major, null, majors));
                    }
                }
                else
                {
                    group.Children.Add(new GeometryDrawing(brush, null, new RectangleGeometry(new Rect(0, 0, dot, dot))));
                }
                var tile = new DrawingBrush(group)
                {
                    TileMode = TileMode.Tile,
                    Viewport = new Rect(0, 0, size, size),
                    ViewportUnits = BrushMappingMode.Absolute,
                    Viewbox = new Rect(0, 0, size, size),
                    ViewboxUnits = BrushMappingMode.Absolute,
                    Stretch = Stretch.Fill,
                };
                RenderOptions.SetCachingHint(tile, CachingHint.Cache);
                tile.Freeze();
                _gridTile = tile;
                _gridTileSpacing = minor;
                _gridTileDot = dot;
                _gridTileBrush = brush;
                _gridTileMajorBrush = major;
                _gridTileStyle = style;
                _gridTileEvery = every;
                _gridTileMajorDot = majorDot;
                _gridTileFade = fade;
                changed = true;
            }
            return _gridTile;
        }

        /// <summary>The minor line brush at <paramref name="opacity"/>, its colour moved <paramref name="promote"/> of the way to the major's.</summary>
        private static Brush FadedMinorBrush(Brush minor, Brush? major, double opacity, double promote)
        {
            if (opacity >= 1 && promote <= 0)
            {
                return minor;
            }
            Brush b;
            if (promote > 0 && minor is SolidColorBrush a && major is SolidColorBrush m)
            {
                Color c = Color.FromArgb(
                    Lerp(a.Color.A, m.Color.A, promote), Lerp(a.Color.R, m.Color.R, promote),
                    Lerp(a.Color.G, m.Color.G, promote), Lerp(a.Color.B, m.Color.B, promote));
                b = new SolidColorBrush(c) { Opacity = a.Opacity * opacity };
            }
            else
            {
                b = minor.CloneCurrentValue();
                b.Opacity = minor.Opacity * opacity;
            }
            b.Freeze();
            return b;
        }

        private static byte Lerp(byte a, byte b, double t) => (byte)Math.Round(a + (b - a) * t);

        private static void AddRect(StreamGeometryContext ctx, Rect r)
        {
            ctx.BeginFigure(r.TopLeft, true, true);
            ctx.LineTo(r.TopRight, false, false);
            ctx.LineTo(r.BottomRight, false, false);
            ctx.LineTo(r.BottomLeft, false, false);
        }

        private void RenderOverlay()
        {
            if (_overlay == null)
            {
                return;
            }
            using (var dc = _overlay[0].RenderOpen())
            {
                if (_pending.HasValue)
                {
                    var p = _pending.Value;
                    Brush? brush = p.Target.HasValue && !p.CanDrop ? RejectedConnectionStroke : PendingStroke(p);
                    var pen = _pens.Get(brush);
                    if (pen != null)
                    {
                        var geo = new StreamGeometry();
                        using (var ctx = geo.Open())
                        {
                            var route = WireRouter?.Route(p.Curve.P0, p.Curve.P3);
                            if (route != null && route.Length >= 2)
                            {
                                ctx.BeginFigure(route[0].ToPoint(), false, false);
                                for (int i = 1; i < route.Length; i++)
                                {
                                    ctx.LineTo(route[i].ToPoint(), true, false);
                                }
                            }
                            else
                            {
                                ctx.BeginFigure(p.Curve.P0.ToPoint(), false, false);
                                ctx.BezierTo(p.Curve.P1.ToPoint(), p.Curve.P2.ToPoint(), p.Curve.P3.ToPoint(), true, false);
                            }
                        }
                        geo.Freeze();
                        dc.DrawGeometry(null, pen, geo);
                    }
                }
                RenderZipTies(dc);
                RenderCutLine(dc);
                if (_selectionRect.HasValue)
                {
                    var stroke = SelectionStroke;
                    Pen? pen = stroke == null ? null : new Pen(stroke, 1 / _ctl.Viewport.Zoom);
                    pen?.Freeze();
                    dc.DrawRectangle(SelectionFill, pen, _selectionRect.Value.ToRect());
                }
            }
        }

        private sealed class GeometryBatch
        {
            public StreamGeometry Geometry = null!;
            public StreamGeometryContext Context = null!;
        }

        /// <param name="split">The geometry is rasterized into a bitmap, or is the live drag layer redrawn every frame; see
        /// <see cref="EConnectionRenderFeatures.SplitCached"/>.</param>
        private void BeginBatches(bool split = false)
        {
            _pens.Thickness = ConnectionThickness;
            _groups.Batch = Has(EConnectionRenderFeatures.Batch) && !(split && Has(EConnectionRenderFeatures.SplitCached));
            _groups.Clear();
        }

        private void AddCurve(ConnectionId id)
        {
            Brush? brush;
            if (_ctl.IsSelected(id))
            {
                brush = SelectedConnectionStroke;
            }
            else if (_strokePath != null)
            {
                brush = _strokePath.GetValue(_connItems[id.Value]) as Brush ?? ConnectionStroke;
            }
            else
            {
                brush = ConnectionStroke;
            }
            Pen? pen = null;
            if (_styler != null && _connItems[id.Value] is { } item)
            {
                var style = _styler.GetStyle(item, _ctl.IsSelected(id));
                if (style.Stroke != null)
                {
                    pen = _pens.Get(style);
                }
                else if (style.Thickness > 0 || style.Dash != null)
                {
                    pen = brush == null ? null : _pens.Get(new ConnectionStyle(brush, style.Thickness, style.Dash));
                }
            }
            pen ??= _pens.Get(brush);
            if (pen == null)
            {
                return;
            }

            int g = _groups.Add(pen, out bool created);
            if (g == _batches.Count)
            {
                _batches.Add(new GeometryBatch());
            }
            var batch = _batches[g];
            if (created)
            {
                batch.Geometry = new StreamGeometry();
                batch.Context = batch.Geometry.Open();
            }
            var path = _graph.GetPath(id);
            if (path != null)
            {
                batch.Context.BeginFigure(new Point(path[0].X, path[0].Y), false, false);
                for (int i = 1; i < path.Length; i++)
                {
                    batch.Context.LineTo(new Point(path[i].X, path[i].Y), true, true);
                }
                return;
            }
            var c = _graph.GetCurve(id);
            batch.Context.BeginFigure(new Point(c.P0.X, c.P0.Y), false, false);
            batch.Context.BezierTo(new Point(c.P1.X, c.P1.Y), new Point(c.P2.X, c.P2.Y), new Point(c.P3.X, c.P3.Y), true, false);
        }

        private void FlushBatches(DrawingContext dc)
        {
            for (int i = 0; i < _groups.Count; i++)
            {
                var b = _batches[i];
                b.Context.Close();
                b.Geometry.Freeze();
                dc.DrawGeometry(null, _groups.KeyAt(i), b.Geometry);
                b.Geometry = null!;
                b.Context = null!;
            }
            _groups.Clear();
            // Without batching there is one entry per connection; do not keep thousands of empty holders around.
            if (_batches.Count > 64)
            {
                _batches.RemoveRange(64, _batches.Count - 64);
            }
        }

        #endregion

        private static Brush Frozen(Color c)
        {
            var b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        /// <summary>The node's control, or null while it is drawn. <see cref="_nodes"/> only grows as controls are created, so a
        /// drawn node whose id is past the last realized one has no slot: index it only through here.</summary>
        private NodeContainer? ContainerOf(NodeId id) => id.Value >= 0 && id.Value < _nodes.Count ? _nodes[id.Value] : null;

        private static void SetAt<T>(List<T?> list, int index, T? value) where T : class
        {
            while (list.Count <= index)
            {
                list.Add(null);
            }
            list[index] = value;
        }
    }
}
