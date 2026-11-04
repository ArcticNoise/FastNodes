using System;
using System.Collections.Generic;

namespace FastNodes.Core
{
    /// <summary>
    /// One layout column while <see cref="AutoLayoutPlanner"/> places reroute pins in it: the node gaps and the pin heights
    /// already taken, kept sorted so finding the free height nearest to a wanted one costs O(log n) per candidate tried
    /// instead of a scan of every node and pin per candidate. Picks exactly the height the plain scan would, ties included.
    /// </summary>
    internal sealed class RerouteColumn
    {
        private readonly double _half;
        private readonly double _spacing;
        // Node i blocks (Y - half, Y + height + half); _startsPlus is its lower bound + 1e-9 (sorted, as nodes are by Y) and
        // _endMax the running maximum of upper bounds, so the nodes starting below y block it if that maximum reaches past y.
        private readonly double[] _startsPlus;
        private readonly double[] _endMax;
        // Node candidates (above and below every node) sorted by value, keyed by their order in the plain scan.
        private readonly double[] _nodeValue;
        private readonly int[] _nodeKey;
        private readonly int _takenKeyBase;
        // Taken pin heights, sorted, with the order each was taken in.
        private readonly List<double> _taken = new();
        private readonly List<int> _takenOrder = new();
        // The union of the open ranges the taken pins block, as disjoint sorted open intervals. A search that meets a candidate
        // deep inside one skips the rest of it: in a dense stack of pins every candidate in between is blocked, and walking
        // them one by one made each search linear in the stack.
        private readonly List<double> _blockLo = new();
        private readonly List<double> _blockHi = new();
        // Skips stop this far short of a blocked range's end; the candidates near the end are checked one by one, so rounding
        // in the range bounds never skips a clear candidate.
        private const double SkipMargin = 1e-6;

        public RerouteColumn(List<int> column, Vec[] at, IReadOnlyList<Vec> sizes, double half, double spacing)
        {
            _half = half;
            _spacing = spacing;
            int n = column.Count;
            _startsPlus = new double[n];
            _endMax = new double[n];
            var cands = new (double Value, int Key)[2 * n];
            double max = double.NegativeInfinity;
            for (int i = 0; i < n; i++)
            {
                int v = column[i];
                double top = at[v].Y - half, bottom = at[v].Y + sizes[v].Y + half;
                _startsPlus[i] = top + 1e-9;
                max = Math.Max(max, bottom);
                _endMax[i] = max;
                cands[2 * i] = (top, 2 * i);
                cands[2 * i + 1] = (bottom, 2 * i + 1);
            }
            Array.Sort(cands, (a, b) => a.Value != b.Value ? a.Value.CompareTo(b.Value) : a.Key.CompareTo(b.Key));
            _nodeValue = new double[cands.Length];
            _nodeKey = new int[cands.Length];
            for (int i = 0; i < cands.Length; i++)
            {
                _nodeValue[i] = cands[i].Value;
                _nodeKey[i] = cands[i].Key;
            }
            _takenKeyBase = 2 * n;
        }

        public void Take(double y)
        {
            int i = LowerBound(_taken, y);
            _taken.Insert(i, y);
            _takenOrder.Insert(i, _takenOrder.Count);
            double r = _spacing - 1e-9;
            if (r <= 0)
            {
                return;
            }
            double lo = y - r, hi = y + r;
            int first = LowerBound(_blockHi, lo);
            if (first < _blockHi.Count && _blockHi[first] == lo)
            {
                first++; // open ranges that only touch leave the touching point clear
            }
            int last = first;
            while (last < _blockLo.Count && _blockLo[last] < hi)
            {
                lo = Math.Min(lo, _blockLo[last]);
                hi = Math.Max(hi, _blockHi[last]);
                last++;
            }
            _blockLo.RemoveRange(first, last - first);
            _blockHi.RemoveRange(first, last - first);
            _blockLo.Insert(first, lo);
            _blockHi.Insert(first, hi);
        }

        // The blocked range around v, if v lies inside one with room to skip: (lo, hi) of that range, else null.
        private (double Lo, double Hi)? BlockAround(double v)
        {
            int i = LowerBound(_blockLo, v) - 1;
            if (i < 0 || !(v < _blockHi[i]))
            {
                return null;
            }
            return (_blockLo[i], _blockHi[i]);
        }

        /// <summary>
        /// The height nearest to want that is at least half the node spacing from every node and at least the pin spacing
        /// from every taken pin, chosen among the heights just above and below each node and pin.
        /// </summary>
        public double FreeHeight(double want)
        {
            if (Clear(want))
            {
                return want;
            }
            var down = Search(want, false);
            var up = Search(want, true);
            double best = want, bestDist = double.MaxValue;
            int bestKey = int.MaxValue;
            foreach (var (found, value, key) in new[] { down, up })
            {
                if (!found)
                {
                    continue;
                }
                double d = Math.Abs(value - want);
                if (d < bestDist || (d == bestDist && key < bestKey))
                {
                    best = value;
                    bestDist = d;
                    bestKey = key;
                }
            }
            return best;
        }

        private bool Clear(double y)
        {
            int j = LowerBound(_startsPlus, y);
            if (j > 0 && y < _endMax[j - 1] - 1e-9)
            {
                return false;
            }
            int t = LowerBound(_taken, y);
            if (t < _taken.Count && Math.Abs(_taken[t] - y) < _spacing - 1e-9)
            {
                return false;
            }
            if (t > 0 && Math.Abs(_taken[t - 1] - y) < _spacing - 1e-9)
            {
                return false;
            }
            return true;
        }

        // Walks the candidates on one side of want, nearest first, and returns the first clear one; among clear candidates of
        // equal value, the one the plain scan meets first.
        private (bool Found, double Value, int Key) Search(double want, bool upward)
        {
            // Three sorted streams: node candidates, taken - spacing, taken + spacing.
            int a, b, c;
            if (upward)
            {
                a = LowerBound(_nodeValue, want);
                b = FirstTaken(want, -_spacing);
                c = FirstTaken(want, _spacing);
            }
            else
            {
                a = LowerBound(_nodeValue, want) - 1;
                b = FirstTaken(want, -_spacing) - 1;
                c = FirstTaken(want, _spacing) - 1;
            }
            int step = upward ? 1 : -1;
            bool found = false;
            double foundValue = 0;
            int foundKey = int.MaxValue;
            while (true)
            {
                bool hasA = a >= 0 && a < _nodeValue.Length, hasB = b >= 0 && b < _taken.Count, hasC = c >= 0 && c < _taken.Count;
                if (!hasA && !hasB && !hasC)
                {
                    break;
                }
                double va = hasA ? _nodeValue[a] : 0, vb = hasB ? _taken[b] - _spacing : 0, vc = hasC ? _taken[c] + _spacing : 0;
                int ka = hasA ? _nodeKey[a] : 0, kb = hasB ? _takenKeyBase + 2 * _takenOrder[b] : 0;
                int kc = hasC ? _takenKeyBase + 2 * _takenOrder[c] + 1 : 0;
                // Pick the next value in walking order; equal values by scan order.
                int pick = -1;
                double v = 0;
                int k = 0;
                void Consider(bool has, double cv, int ck, int id)
                {
                    if (!has)
                    {
                        return;
                    }
                    if (pick < 0 || (upward ? cv < v : cv > v) || (cv == v && ck < k))
                    {
                        pick = id;
                        v = cv;
                        k = ck;
                    }
                }
                Consider(hasA, va, ka, 0);
                Consider(hasB, vb, kb, 1);
                Consider(hasC, vc, kc, 2);
                if (found && v != foundValue)
                {
                    break;
                }
                if (found || Clear(v))
                {
                    found = true;
                    foundValue = v;
                    foundKey = Math.Min(foundKey, k);
                }
                else if (BlockAround(v) is var (lo, hi) && (upward ? v < hi - SkipMargin : v > lo + SkipMargin))
                {
                    // Every candidate strictly inside the pins' blocked range is blocked: resume near its far end.
                    if (upward)
                    {
                        double to = hi - SkipMargin;
                        a = LowerBound(_nodeValue, to);
                        b = FirstTaken(to, -_spacing);
                        c = FirstTaken(to, _spacing);
                    }
                    else
                    {
                        double to = lo + SkipMargin;
                        a = CountAtMost(_nodeValue, to) - 1;
                        b = LastTaken(to, -_spacing);
                        c = LastTaken(to, _spacing);
                    }
                    continue;
                }
                if (pick == 0)
                {
                    a += step;
                }
                else if (pick == 1)
                {
                    b += step;
                }
                else
                {
                    c += step;
                }
            }
            return (found, foundValue, foundKey);
        }

        // Index of the first taken pin whose candidate (pin + offset) is at least want.
        private int FirstTaken(double want, double offset)
        {
            int lo = 0, hi = _taken.Count;
            while (lo < hi)
            {
                int mid = (lo + hi) >> 1;
                if (_taken[mid] + offset < want)
                {
                    lo = mid + 1;
                }
                else
                {
                    hi = mid;
                }
            }
            return lo;
        }

        // Index of the last taken pin whose candidate (pin + offset) is at most bound, or -1.
        private int LastTaken(double bound, double offset)
        {
            int lo = 0, hi = _taken.Count;
            while (lo < hi)
            {
                int mid = (lo + hi) >> 1;
                if (_taken[mid] + offset <= bound)
                {
                    lo = mid + 1;
                }
                else
                {
                    hi = mid;
                }
            }
            return lo - 1;
        }

        // Count of values at most y.
        private static int CountAtMost(IReadOnlyList<double> values, double y)
        {
            int lo = 0, hi = values.Count;
            while (lo < hi)
            {
                int mid = (lo + hi) >> 1;
                if (values[mid] <= y)
                {
                    lo = mid + 1;
                }
                else
                {
                    hi = mid;
                }
            }
            return lo;
        }

        // Count of values strictly below y.
        private static int LowerBound(IReadOnlyList<double> values, double y)
        {
            int lo = 0, hi = values.Count;
            while (lo < hi)
            {
                int mid = (lo + hi) >> 1;
                if (values[mid] < y)
                {
                    lo = mid + 1;
                }
                else
                {
                    hi = mid;
                }
            }
            return lo;
        }
    }
}
