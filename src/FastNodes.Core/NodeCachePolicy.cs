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
        /// Default visible-node count at which nodes start to cache. Run 3 measured about 0.04 ms of render-thread time per
        /// live node per frame (100 nodes 3.7 to 7.6 ms, 500 nodes 19.3 ms), so 150 live nodes cost about 6 ms a frame.
        /// </summary>
        public const int DefaultMinVisible = 150;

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
    }
}
