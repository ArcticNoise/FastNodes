using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using FastNodes.Core;

namespace FastNodes.Demo
{
    /// <summary>
    /// What one measured phase cost, split by where the time went. Filled by the WPF scenario, formatted here.
    /// UI CPU is the UI thread; other CPU is every other thread in the process, which is mostly the WPF render thread.
    /// Render ops are Render-priority dispatcher operations: layout, CompositionTarget.Rendering handlers and the UI side of rendering.
    /// </summary>
    public sealed class PhaseCounters
    {
        public const string CsvColumns =
            "wall_ms,ui_cpu_ms,other_cpu_ms,gc0,gc1,gc2,gc_pause_ms,render_ops,render_op_ms,render_op_p95_ms,render_op_max_ms,input_op_ms,"
            + "layout_passes,canvas_measures,canvas_arranges,canvas_layout_ms,direct_arranges,container_arranges,socket_anchor_updates,"
            + "editor_frame_ms,cull_ms,static_renders,live_renders,visibility_changes,cache_mode_changes,zindex_changes,"
            + "containers_prepared,container_prepare_ms,socket_registration_ms,"
            + "static_render_ms,live_render_ms,rigid_renders,rigid_render_ms,rigid_moves,static_geometries,static_cache_w,static_cache_h,"
            + "alloc_mb,gen2_blocking,gen2_background,node_sharp_max_ms,node_soft_at_end_ms,gesture_rescales";

        public double WallMs, UiCpuMs, OtherCpuMs, GcPauseMs, RenderOpMs, RenderOpP95Ms, RenderOpMaxMs, InputOpMs, CanvasLayoutMs, EditorFrameMs, CullMs;
        public double ContainerPrepareMs, SocketRegistrationMs;
        public long ContainersPrepared;
        public long Gc0, Gc1, Gc2, RenderOps, LayoutPasses, CanvasMeasures, CanvasArranges, DirectArranges, ContainerArranges, SocketAnchorUpdates;
        public long StaticRenders, LiveRenders, VisibilityChanges, CacheModeChanges, ZIndexChanges;

        /// <summary>Cache changes on visible nodes, and node bitmap rescales after a zoom settled. Not CSV columns.</summary>
        public long VisibleCacheModeChanges, CacheScaleRefreshes;

        /// <summary>
        /// Node bitmaps re-rendered mid-gesture ahead of a zoom-in, zoom waits that ended with every visible node sharp, the
        /// longest such wait (last zoom step to sharp), and how long nodes had been soft when the phase ended (0 if sharp).
        /// </summary>
        public long GestureCacheRescales, NodeSharpEvents;
        public double NodeSharpMaxMs, NodesSoftAtEndMs;

        /// <summary>UI-thread milliseconds building connection geometry per layer. Rasterizing it happens on the render thread, in other CPU.</summary>
        public double StaticRenderMs, LiveRenderMs, RigidRenderMs;
        public long RigidRenders, RigidMoves;

        /// <summary>Geometries and bitmap size (device px, 0 = vectors) of the last static render in the phase.</summary>
        public long StaticGeometries, StaticCacheWidth, StaticCacheHeight;

        /// <summary>Managed megabytes allocated during the phase, all threads.</summary>
        public double AllocMb;

        /// <summary>1 when at least one gen2 GC of that kind ended during the phase. Blocking ones stop every thread; background ones mostly do not.</summary>
        public long Gen2Blocking, Gen2Background;

        /// <summary>Nodes the phase moves on every drag step (1 for a one-node drag, all nodes for a select-all drag). Not a CSV column.</summary>
        public int MovedNodes;

        /// <summary>Nodes in the editor during the phase, so a full panel arrange can be priced. Not a CSV column.</summary>
        public int NodeCount;

        public static string Csv(PhaseCounters? c)
        {
            if (c == null)
            {
                return string.Join(",", Enumerable.Repeat("", CsvColumns.Split(',').Length));
            }
            string F(double v) => ScenarioReport.F(v);
            string I(long v) => ScenarioReport.I(v);
            return string.Join(",", F(c.WallMs), F(c.UiCpuMs), F(c.OtherCpuMs), I(c.Gc0), I(c.Gc1), I(c.Gc2), F(c.GcPauseMs),
                I(c.RenderOps), F(c.RenderOpMs), F(c.RenderOpP95Ms), F(c.RenderOpMaxMs), F(c.InputOpMs),
                I(c.LayoutPasses), I(c.CanvasMeasures), I(c.CanvasArranges), F(c.CanvasLayoutMs), I(c.DirectArranges), I(c.ContainerArranges),
                I(c.SocketAnchorUpdates), F(c.EditorFrameMs), F(c.CullMs), I(c.StaticRenders), I(c.LiveRenders), I(c.VisibilityChanges),
                I(c.CacheModeChanges), I(c.ZIndexChanges), I(c.ContainersPrepared), F(c.ContainerPrepareMs), F(c.SocketRegistrationMs),
                F(c.StaticRenderMs), F(c.LiveRenderMs), I(c.RigidRenders), F(c.RigidRenderMs), I(c.RigidMoves),
                I(c.StaticGeometries), I(c.StaticCacheWidth), I(c.StaticCacheHeight),
                F(c.AllocMb), I(c.Gen2Blocking), I(c.Gen2Background), F(c.NodeSharpMaxMs), F(c.NodesSoftAtEndMs), I(c.GestureCacheRescales));
        }

        public string Summary(int frames)
        {
            double perFrame(double v) => frames > 0 ? v / frames : 0;
            return ScenarioReport.Line(
                $"cpu ui={UiCpuMs:F0}ms other={OtherCpuMs:F0}ms wall={WallMs:F0}ms | render ops {RenderOps} p95={RenderOpP95Ms:F2}ms max={RenderOpMaxMs:F2}ms ui-busy/frame={perFrame(RenderOpMs + InputOpMs):F2}ms | layout passes/frame={perFrame(LayoutPasses):F2} canvas measure={CanvasMeasures} arrange={CanvasArranges} ({CanvasLayoutMs:F1}ms) direct={DirectArranges} container={ContainerArranges} anchors={SocketAnchorUpdates} | editor/frame={perFrame(EditorFrameMs):F2}ms cull={CullMs:F1}ms static={StaticRenders} ({StaticRenderMs:F1}ms, {StaticGeometries} geometries, bitmap {StaticCacheWidth}x{StaticCacheHeight}) live={LiveRenders} ({LiveRenderMs:F1}ms) rigid={RigidRenders} ({RigidRenderMs:F1}ms) moved={RigidMoves} vis={VisibilityChanges} cache={CacheModeChanges} z={ZIndexChanges} | node sharp max={NodeSharpMaxMs:F0}ms soft at end={NodesSoftAtEndMs:F0}ms gesture rescales={GestureCacheRescales} | gc {Gc0}/{Gc1}/{Gc2} pause={GcPauseMs:F1}ms alloc={AllocMb:F1}MB gen2 blocking={Gen2Blocking} background={Gen2Background}");
        }
    }
}
