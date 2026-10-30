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
    }
}
