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

        /// <summary>
        /// Opacity of the minor lines when a minor cell is <paramref name="minorPixels"/> on screen: 0 at
        /// <paramref name="minPixels"/> (where <see cref="MinorSpacing"/> switches level), 1 from twice that, smooth between.
        /// The minors are already invisible when the level switches, so the switch shows no pop.
        /// </summary>
        public static double MinorOpacity(double minorPixels, double minPixels = DefaultMinPixels)
        {
            return SmoothStep(minPixels, 2 * minPixels, minorPixels);
        }

        /// <summary>
        /// How far the minor lines look like major lines (0 = minor colour and width, 1 = major), when a minor cell is
        /// <paramref name="minorPixels"/> on screen: 1 just under the level switch above, where these minors were the majors,
        /// 0 from half that size down. Zooming out across a switch the old majors keep their look and only then fade to minors.
        /// </summary>
        public static double MinorPromotion(double minorPixels, int majorEvery, double minPixels = DefaultMinPixels)
        {
            int step = majorEvery < 2 ? 2 : majorEvery;
            double top = step * minPixels;
            return SmoothStep(top / 2, top, minorPixels);
        }

        /// <summary>Hermite smoothstep of <paramref name="x"/> from <paramref name="a"/> to <paramref name="b"/>, clamped to [0, 1].</summary>
        public static double SmoothStep(double a, double b, double x)
        {
            if (!(b > a))
            {
                return x >= b ? 1 : 0;
            }
            double t = (x - a) / (b - a);
            if (t <= 0)
            {
                return 0;
            }
            if (t >= 1)
            {
                return 1;
            }
            return t * t * (3 - 2 * t);
        }
    }
}
