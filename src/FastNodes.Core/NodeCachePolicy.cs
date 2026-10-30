using System;

namespace FastNodes.Core
{
    /// <summary>
    /// Whether node containers should render through a bitmap cache. A cache makes many nodes cheap to composite, but the
    /// bitmap stretches during a zoom (soft text) and re-rendering it costs a burst of work. With few nodes on screen,
    /// drawing them live costs little and stays sharp, so the cache turns on only above a visible-node count.
    /// </summary>
    public static class NodeCachePolicy
    {
        /// <summary>
        /// Default visible-node count at which nodes start to cache: 0, so nodes cache whenever the scale allows. Run 3 measured
        /// about 0.04 ms of render-thread time per live node per frame and set 150. On a 4K screen at 150% (home run 1) 100 live
        /// nodes cost 89 Mcycles a frame on the render thread and held 100/1000 overview_pan at 33 ms; caching them (home runs
        /// C and D, minimum 0) cut that to 4.6 Mcycles and 16.7 ms with GPU 3D load near 6%.
        /// </summary>
        public const int DefaultMinVisible = 0;

        /// <summary>
        /// Wanted state for the next frame. Hysteresis: the cache turns on at <paramref name="minVisible"/> visible nodes and
        /// off below three quarters of it, so a count near the limit does not flip every frame.
        /// </summary>
        public static bool WantCache(bool enabled, bool cachedNow, int visible, double scale, double maxScale, int minVisible)
        {
            if (!enabled || scale > maxScale) return false;
            if (minVisible <= 0) return true;
            return cachedNow ? visible * 4 >= minVisible * 3 : visible >= minVisible;
        }

        /// <summary>Zoom-in past this factor of the cached scale re-renders the node bitmaps: an upscaled bitmap is soft.</summary>
        public const double RescaleUp = 1.01;

        /// <summary>
        /// Zoom-out below this factor of the cached scale re-renders them: a bitmap downscaled further starts to alias and
        /// holds more texture than it shows. Between the two the existing bitmaps are kept, so a zoom-out costs no re-render.
        /// </summary>
        public const double RescaleDown = 0.6;

        /// <summary>
        /// Whether a settled zoom at <paramref name="target"/> device scale needs the node bitmaps rendered again. Each re-render
        /// re-rasterizes every visible node on the render thread (run 5: frames of about 250 ms at 500 nodes), so a zoom-out
        /// within <see cref="RescaleDown"/> keeps the sharper, larger bitmaps instead.
        /// </summary>
        public static bool NeedsRescale(double cached, double target)
            => target > cached * RescaleUp || target < cached * RescaleDown;

        /// <summary>
        /// Default visible nodes that get a new bitmap in one frame. Run 6 at 500 nodes: frames that switched 4 visible nodes
        /// and nothing else cost 6.8 Mcycles median and 17.2 at most on the render thread, about 0.4 to 1 ms a node. 16 a
        /// frame is about 7 ms median and 16 ms at worst, and rolls 150 visible nodes out in 10 frames instead of 38.
        /// </summary>
        public const int DefaultChangesPerFrame = 16;

        /// <summary>
        /// A bitmap rendered during a zoom-in gesture is this much larger than the zoom that triggered it, so the next steps
        /// shrink it (sharp) instead of stretching it (soft), and the settle has nothing left to re-render.
        /// </summary>
        public const double GestureLead = 1.5;

        /// <summary>
        /// Scale for a node bitmap re-rendered while a zoom gesture runs, or null to keep the current one. Only a zoom-in
        /// past <see cref="RescaleUp"/> softens a bitmap; a zoom-out waits for the settle. The new scale leads the target by
        /// <see cref="GestureLead"/>, capped at <paramref name="maxScale"/>, so a steady zoom-in re-renders once per 1.5x.
        /// </summary>
        public static double? GestureRescale(double cached, double target, double maxScale)
        {
            if (!(target > cached * RescaleUp)) return null;
            double s = Math.Round(Math.Min(target * GestureLead, Math.Max(maxScale, target)), 2);
            return s > cached ? s : (double?)null;
        }

        /// <summary>
        /// Next node cache budget gain after a frame that switched caches: up a quarter when the next frame came within
        /// 20 ms (one 60 Hz vsync plus jitter), down to 60% when it took longer. Clamped to [min, max].
        /// </summary>
        public static double NextGain(double gain, double frameGapMs, double min, double max)
            => Math.Max(min, Math.Min(max, frameGapMs <= 20 ? gain + 0.25 : gain * 0.6));

        /// <summary>
        /// Whether a node drawn through a bitmap at <paramref name="cached"/> scale looks sharp at <paramref name="target"/>:
        /// live (null) or not stretched up. A bitmap shown smaller than it was rendered stays sharp.
        /// </summary>
        public static bool IsSharp(double? cached, double target) => cached == null || target <= cached.Value * RescaleUp;
    }

    /// <summary>
    /// Times how long nodes stay soft after a zoom: from the last zoom step to the first frame where every visible node is
    /// sharp (<see cref="NodeCachePolicy.IsSharp"/>). Each step restarts it. Times are milliseconds on any monotonic clock.
    /// </summary>
    public sealed class NodeSharpClock
    {
        private double _since = double.NaN;

        /// <summary>A zoom step was shown and nodes have not been seen sharp since.</summary>
        public bool Waiting => !double.IsNaN(_since);

        public void Step(double nowMs) => _since = nowMs;

        /// <summary>Milliseconds nodes have been soft so far, or 0 when not waiting.</summary>
        public double SoftFor(double nowMs) => Waiting ? Math.Max(0, nowMs - _since) : 0;

        /// <summary>One cull pass. Returns the soft time when this pass is the first to see every visible node sharp.</summary>
        public double? Frame(double nowMs, bool allSharp)
        {
            if (!Waiting || !allSharp) return null;
            double ms = Math.Max(0, nowMs - _since);
            _since = double.NaN;
            return ms;
        }
    }
}
