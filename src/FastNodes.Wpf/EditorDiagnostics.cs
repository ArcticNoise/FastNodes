using System.Diagnostics;

namespace FastNodes
{
    /// <summary>
    /// Cheap counters the editor keeps about its own work, so a profiler-free run can tell layout cost from render cost.
    /// Times are milliseconds of UI-thread wall time spent inside the editor's own code. Read <see cref="Snapshot"/>
    /// before and after a phase and subtract. Counters only grow until <see cref="Reset"/>.
    /// </summary>
    public sealed class EditorDiagnostics
    {
        /// <summary>NodeCanvas.MeasureOverride calls. Pan, zoom and drag should add none.</summary>
        public long CanvasMeasures { get; internal set; }
        public double CanvasMeasureMs { get; internal set; }

        /// <summary>NodeCanvas.ArrangeOverride calls, each of which arranges every node. Pan, zoom and drag should add none.</summary>
        public long CanvasArranges { get; internal set; }
        public double CanvasArrangeMs { get; internal set; }

        /// <summary>Single moved nodes arranged directly, without a full canvas arrange.</summary>
        public long DirectArranges { get; internal set; }

        /// <summary>NodeContainer.ArrangeOverride calls, from any cause.</summary>
        public long ContainerArranges { get; internal set; }

        /// <summary>Socket anchor recomputations (TransformToAncestor). A pure move should add none.</summary>
        public long SocketAnchorUpdates { get; internal set; }

        public long SocketRegistrations { get; internal set; }
        public double SocketRegistrationMs { get; internal set; }
        public long ContainersPrepared { get; internal set; }

        /// <summary>Containers dropped because their node went back to being drawn (see <see cref="INodeDrawer"/>).</summary>
        public long NodesDerealized { get; internal set; }

        /// <summary>Node drawings rendered, and the UI-thread time spent on them.</summary>
        public long NodeDraws { get; internal set; }
        public double NodeDrawMs { get; internal set; }

        /// <summary>Idle nodes captured for <see cref="NodeGraphView.DrawIdleNodes"/>.</summary>
        public long NodeSnapshots { get; internal set; }

        /// <summary>Calls to <see cref="NodeGraphView.SetNodeLive"/> refused at <see cref="NodeGraphView.RealizeLiveLimit"/>.</summary>
        public long LiveLimitRejections { get; internal set; }

        /// <summary>Badge layers drawn by <see cref="NodeGraphView.NodeBadgeDrawer"/>.</summary>
        public long NodeBadgeDraws { get; internal set; }

        /// <summary>Times the group frame layer was redrawn.</summary>
        public long GroupDraws { get; internal set; }
        public double ContainerPrepareMs { get; internal set; }

        /// <summary>Editor per-frame callbacks that did work, and their total time (cull plus connection drawing).</summary>
        public long EditorFrames { get; internal set; }
        public double EditorFrameMs { get; internal set; }
        public double CullMs { get; internal set; }

        /// <summary>Node containers whose Visibility the culler changed.</summary>
        public long VisibilityChanges { get; internal set; }

        /// <summary>Node containers whose CacheMode the editor changed.</summary>
        public long CacheModeChanges { get; internal set; }

        /// <summary>The part of <see cref="CacheModeChanges"/> on visible nodes. Only these cost a render-thread re-rasterization.</summary>
        public long VisibleCacheModeChanges { get; internal set; }

        /// <summary>Node containers a paced load realized after its first frame.</summary>
        public long NodesRealizedLate { get; internal set; }

        /// <summary>Times the node bitmap cache scale was refreshed after a zoom settled.</summary>
        public long CacheScaleRefreshes { get; internal set; }

        /// <summary>Times a zoom-in gesture re-rendered the node bitmaps ahead of the zoom, before the settle.</summary>
        public long GestureCacheRescales { get; internal set; }

        /// <summary>
        /// Zoom steps after which every visible node was seen sharp, and the last such wait: milliseconds from the last zoom
        /// step to the first cull pass with no visible node stretched up. The render thread draws that pass a frame later.
        /// </summary>
        public long NodeSharpEvents { get; internal set; }
        /// <summary>Drawn nodes rendered to a bitmap at the node cache scale.</summary>
        public long NodeImageDraws { get; internal set; }
        /// <summary>Node images the system could not create (out of GDI or video memory); those nodes drew as vectors.</summary>
        public long NodeImageFailures { get; internal set; }
        /// <summary>Drawn nodes outside the kept area whose drawing and image were released to bound the image count.</summary>
        public long NodeImagesEvicted { get; internal set; }
        /// <summary>Drawn nodes redrawn because the zoom crossed <see cref="NodeGraphView.OverviewZoom"/> or <see cref="NodeGraphView.LabelZoom"/>.</summary>
        public long NodeOverviewSwitches { get; internal set; }
        /// <summary>Selection overlays drawn over drawn nodes (see <see cref="INodeSelectionDrawer"/>).</summary>
        public long NodeSelectionDraws { get; internal set; }
        public double LastNodeSharpMs { get; internal set; }

        /// <summary>Longest such wait since <see cref="ResetNodeSharpMax"/> or <see cref="Reset"/>.</summary>
        public double NodeSharpMaxMs { get; internal set; }

        /// <summary>Starts a new <see cref="NodeSharpMaxMs"/> window, for example at the start of a measured phase.</summary>
        public void ResetNodeSharpMax() => NodeSharpMaxMs = 0;

        /// <summary>Requests for a full static redraw by call site, for tracing what forced one.</summary>
        public System.Collections.Generic.Dictionary<string, long> StaticDirtySources { get; } = new();
        internal void CountStaticDirty(string site) => StaticDirtySources[site] = StaticDirtySources.TryGetValue(site, out var v) ? v + 1 : 1;

        public long ZIndexChanges { get; internal set; }

        public long StaticRenders { get; internal set; }
        public double StaticRenderMs { get; internal set; }
        public long LiveRenders { get; internal set; }
        public double LiveRenderMs { get; internal set; }

        /// <summary>Draws of the rigid drag layer: connections with both ends on moving nodes, drawn once and then translated.</summary>
        public long RigidRenders { get; internal set; }

        /// <summary>Frames a select-all ride drew missing tiles under it instead of ending.</summary>
        public long RideTileFills { get; internal set; }

        /// <summary>Grid bitmap redraws (<see cref="EConnectionRenderFeatures.GridLayer"/>).</summary>
        public long GridRenders { get; internal set; }
        public double RigidRenderMs { get; internal set; }

        /// <summary>Drag steps that moved the rigid layer by a transform instead of redrawing it.</summary>
        public long RigidMoves { get; internal set; }

        /// <summary>Drags whose static tiles were moved as they were instead of split (every connection rigid).</summary>
        public long StaticRides { get; internal set; }

        /// <summary>Select-all drops that moved the static tile grid instead of redrawing it.</summary>
        public long StaticRebases { get; internal set; }

        /// <summary>Held drops merged by redrawing only the tiles under the dropped wires.</summary>
        public long LocalMerges { get; internal set; }

        /// <summary>Connections drawn by the last static render.</summary>
        public int LastStaticDrawn { get; internal set; }

        /// <summary>Bitmap size of the last static render in device pixels; 0 when it rendered as vectors.</summary>
        public int LastStaticCacheWidth { get; internal set; }
        public int LastStaticCacheHeight { get; internal set; }

        /// <summary>Static tiles rasterized (<see cref="EConnectionRenderFeatures.Tiles"/>), and the connections drawn into them.</summary>
        public long StaticTiles { get; internal set; }
        /// <summary>Tiles redrawn only in their stale cells (a patch over the cells; the tile keeps its bitmap).</summary>
        public long StaticTilePatches { get; internal set; }
        public long StaticTileConnections { get; internal set; }

        /// <summary>Tile renders that redrew for a content change, and tile levels started (a new scale or a content change).</summary>
        public long StaticTileContentRenders { get; internal set; }
        public long StaticTileLevels { get; internal set; }

        /// <summary>Tile levels put back from the wire tile cache (<see cref="NodeGraphView.WireTileCacheLevels"/>) instead of drawn again.</summary>
        public long StaticTileLevelReuses { get; internal set; }

        /// <summary>Tiles a level reveal showed that were hidden at opacity 0 since an earlier frame, so never cached: each rasterizes in the reveal's render frame.</summary>
        public long StaticTilesRevealedUncached { get; internal set; }

        /// <summary>Geometries the last static render submitted: one per stroke when batching, one per connection otherwise.</summary>
        public int LastStaticGeometries { get; internal set; }

        /// <summary>
        /// The tile pass that drew the most connections since <see cref="ResetPeakTilePass"/>: whether it was a full content
        /// redraw, the tiles it drew, the current level's tiles that met the view and in all, the stale tiles it started with,
        /// the connections it drew and its UI-thread time.
        /// </summary>
        public bool PeakTilePassContent { get; internal set; }
        public int PeakTilePassTiles { get; internal set; }
        public int PeakTilePassVisibleTiles { get; internal set; }
        public int PeakTilePassLevelTiles { get; internal set; }
        public int PeakTilePassStaleTiles { get; internal set; }
        public int PeakTilePassConnections { get; internal set; }
        public double PeakTilePassMs { get; internal set; }

        public void ResetPeakTilePass()
        {
            PeakTilePassContent = false;
            PeakTilePassTiles = PeakTilePassVisibleTiles = PeakTilePassLevelTiles = PeakTilePassStaleTiles = PeakTilePassConnections = 0;
            PeakTilePassMs = 0;
        }

        public EditorDiagnostics Snapshot() => (EditorDiagnostics)MemberwiseClone();

        public void Reset()
        {
            CanvasMeasures = CanvasArranges = DirectArranges = ContainerArranges = SocketAnchorUpdates = 0;
            SocketRegistrations = ContainersPrepared = NodesDerealized = NodeDraws = NodeSnapshots = EditorFrames = VisibilityChanges = CacheModeChanges = VisibleCacheModeChanges = NodesRealizedLate = 0;
            CacheScaleRefreshes = GestureCacheRescales = NodeSharpEvents = NodeImageDraws = NodeOverviewSwitches = NodeSelectionDraws = ZIndexChanges = StaticRenders = StaticTiles = StaticTilePatches = StaticTileConnections = LiveRenders = RigidRenders = RideTileFills = GridRenders = RigidMoves = StaticRides = StaticRebases = LocalMerges = StaticTilesRevealedUncached = 0;
            CanvasMeasureMs = CanvasArrangeMs = SocketRegistrationMs = ContainerPrepareMs = NodeDrawMs = 0;
            EditorFrameMs = CullMs = LastNodeSharpMs = NodeSharpMaxMs = StaticRenderMs = LiveRenderMs = RigidRenderMs = 0;
            LastStaticDrawn = LastStaticCacheWidth = LastStaticCacheHeight = LastStaticGeometries = 0;
        }

        internal static long Now() => Stopwatch.GetTimestamp();

        internal static double Since(long start) => (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
    }
}
