using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace FastNodes.LoadProbe
{
    /// <summary>Median, p95, max and the count over 20 ms of a list of frame intervals, in the form scripts/bench.ps1 parses.</summary>
    internal static class FrameStats
    {
        public static string Format(IReadOnlyList<double> intervals)
        {
            if (intervals.Count == 0)
            {
                return "n=0 median=0 p95=0 max=0 over20=0";
            }
            var s = intervals.OrderBy(x => x).ToList();
            double median = s[s.Count / 2];
            double p95 = s[Math.Min(s.Count - 1, (int)Math.Ceiling(s.Count * 0.95) - 1)];
            int over = s.Count(x => x > 20);
            return string.Create(CultureInfo.InvariantCulture, $"n={s.Count} median={median:F1} p95={p95:F1} max={s[^1]:F1} over20={over}");
        }
    }
}
