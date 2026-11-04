using System;
using System.Collections.Generic;
using Xunit;

namespace FastNodes.Core.Tests
{
    public class RerouteColumnTests
    {
        // The plain scan RerouteColumn replaced: try above and below every node and taken pin, keep the nearest clear one.
        private static double Scan(List<int> column, Vec[] at, Vec[] sizes, double want, double half, List<double> taken, double spacing)
        {
            bool Clear(double y)
            {
                foreach (int v in column)
                {
                    if (y > at[v].Y - half + 1e-9 && y < at[v].Y + sizes[v].Y + half - 1e-9)
                    {
                        return false;
                    }
                }
                foreach (double p in taken)
                {
                    if (Math.Abs(p - y) < spacing - 1e-9)
                    {
                        return false;
                    }
                }
                return true;
            }
            if (Clear(want))
            {
                return want;
            }
            double best = want, bestDist = double.MaxValue;
            void Try(double c)
            {
                double d = Math.Abs(c - want);
                if (d < bestDist && Clear(c))
                {
                    best = c;
                    bestDist = d;
                }
            }
            foreach (int v in column)
            {
                Try(at[v].Y - half);
                Try(at[v].Y + sizes[v].Y + half);
            }
            foreach (double p in taken)
            {
                Try(p - spacing);
                Try(p + spacing);
            }
            return best;
        }

        [Fact]
        public void FreeHeight_MatchesThePlainScan_TiesIncluded()
        {
            var rng = new Random(1);
            for (int trial = 0; trial < 2000; trial++)
            {
                int n = rng.Next(1, 12);
                var at = new Vec[n];
                var sizes = new Vec[n];
                var column = new List<int>();
                for (int i = 0; i < n; i++)
                {
                    at[i] = new Vec(0, rng.Next(0, 40) * 5);
                    sizes[i] = new Vec(10, rng.Next(1, 8) * 5);
                    column.Add(i);
                }
                column.Sort((a, b) => at[a].Y.CompareTo(at[b].Y));
                double half = rng.Next(1, 4) * 5, spacing = rng.Next(1, 4) * 5;
                var sut = new RerouteColumn(column, at, sizes, half, spacing);
                var taken = new List<double>();
                for (int k = 0; k < 30; k++)
                {
                    // Grid-aligned wants make exact ties between the heights above and below common.
                    double want = rng.Next(2) == 0 ? rng.Next(-20, 260) : rng.Next(-100, 1000) / 4.0;
                    double expected = Scan(column, at, sizes, want, half, taken, spacing);
                    Assert.Equal(expected, sut.FreeHeight(want));
                    taken.Add(expected);
                    sut.Take(expected);
                }
            }
        }

        [Fact]
        public void FreeHeight_MatchesThePlainScan_InDenseStacksOfPins()
        {
            // Many wants at a few heights build long stacks of pins that searches skip across.
            var rng = new Random(2);
            for (int trial = 0; trial < 200; trial++)
            {
                int n = rng.Next(1, 6);
                var at = new Vec[n];
                var sizes = new Vec[n];
                var column = new List<int>();
                for (int i = 0; i < n; i++)
                {
                    at[i] = new Vec(0, rng.Next(0, 60) * 5);
                    sizes[i] = new Vec(10, rng.Next(1, 8) * 5);
                    column.Add(i);
                }
                column.Sort((a, b) => at[a].Y.CompareTo(at[b].Y));
                double half = rng.Next(1, 4) * 5, spacing = rng.Next(0, 3) == 0 ? 3.7 : rng.Next(1, 4) * 5;
                var sut = new RerouteColumn(column, at, sizes, half, spacing);
                var taken = new List<double>();
                for (int k = 0; k < 150; k++)
                {
                    double want = rng.Next(4) == 0 ? rng.Next(-50, 400) / 3.0 : rng.Next(3) * 100;
                    double expected = Scan(column, at, sizes, want, half, taken, spacing);
                    Assert.Equal(expected, sut.FreeHeight(want));
                    taken.Add(expected);
                    sut.Take(expected);
                }
            }
        }

        [Fact]
        public void FreeHeight_ManyPinsInOneColumn_StaysFast()
        {
            var at = new[] { new Vec(0, 0) };
            var sizes = new[] { new Vec(10, 100) };
            var sut = new RerouteColumn(new List<int> { 0 }, at, sizes, 10, 4);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 50_000; i++)
            {
                sut.Take(sut.FreeHeight(50));
            }
            Assert.True(watch.ElapsedMilliseconds < 3000, "too slow: a search walks the whole stack of pins");
        }
    }
}
