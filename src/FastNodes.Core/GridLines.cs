namespace FastNodes.Core
{
    /// <summary>Spacing of a line grid (minor cells, a major line every N) that stays readable at any zoom.</summary>
    public static class GridLines
    {
        /// <summary>Default smallest on-screen minor cell in pixels; finer cells fold into the next level.</summary>
        public const double DefaultMinPixels = 8;

        /// <summary>
        /// The world minor spacing to draw at <paramref name="zoom"/>: <paramref name="baseSpacing"/> times the smallest power of
        /// <paramref name="majorEvery"/> that keeps a minor cell at least <paramref name="minPixels"/> on screen. Zooming out, the
        /// majors become the minors, as in Unreal. Never subdivides below the base. Returns 0 for no grid.
        /// </summary>
        public static double MinorSpacing(double baseSpacing, int majorEvery, double zoom, double minPixels = DefaultMinPixels)
        {
            if (!(baseSpacing > 0) || !(zoom > 0) || !(minPixels > 0) || double.IsInfinity(baseSpacing))
            {
                return 0;
            }
            int step = majorEvery < 2 ? 2 : majorEvery;
            double s = baseSpacing;
            while (s * zoom < minPixels)
            {
                s *= step;
            }
            return s;
        }
    }
}
