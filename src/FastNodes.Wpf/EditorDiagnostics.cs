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
        public double ContainerPrepareMs { get; internal set; }

        /// <summary>Editor per-frame callbacks that did work, and their total time (cull plus connection drawing).</summary>
        public long EditorFrames { get; internal set; }
        public double EditorFrameMs { get; internal set; }
        public double CullMs { get; internal set; }

        /// <summary>Node containers whose Visibility the culler changed.</summary>
        public long VisibilityChanges { get; internal set; }

        /// <summary>Node containers whose CacheMode the editor changed.</summary>
        public long CacheModeChanges { get; internal set; }

        /// <summary>Times the node bitmap cache scale was refreshed after a zoom settled.</summary>
        public long CacheScaleRefreshes { get; internal set; }

        public long ZIndexChanges { get; internal set; }

        public long StaticRenders { get; internal set; }
        public double StaticRenderMs { get; internal set; }
        public long LiveRenders { get; internal set; }
        public double LiveRenderMs { get; internal set; }

        /// <summary>Connections drawn by the last static render.</summary>
        public int LastStaticDrawn { get; internal set; }

        public EditorDiagnostics Snapshot() => (EditorDiagnostics)MemberwiseClone();

        public void Reset()
        {
            CanvasMeasures = CanvasArranges = DirectArranges = ContainerArranges = SocketAnchorUpdates = 0;
            SocketRegistrations = ContainersPrepared = EditorFrames = VisibilityChanges = CacheModeChanges = 0;
            CacheScaleRefreshes = ZIndexChanges = StaticRenders = LiveRenders = 0;
            CanvasMeasureMs = CanvasArrangeMs = SocketRegistrationMs = ContainerPrepareMs = 0;
            EditorFrameMs = CullMs = StaticRenderMs = LiveRenderMs = 0;
            LastStaticDrawn = 0;
        }

        internal static long Now() => Stopwatch.GetTimestamp();

        internal static double Since(long start) => (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
    }
}
