using System;

namespace FastNodes.Core
{
    /// <summary>
    /// Fixed-size ring of frame times in milliseconds with percentile summaries.
    /// Adding a sample never allocates, so it is safe to call every frame.
    /// </summary>
    public sealed class FrameTimeStats
    {
        private readonly double[] _ring;
        private readonly double[] _sortScratch;
        private int _next;

        public FrameTimeStats(int capacity = 600)
        {
            if (capacity < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(capacity));
            }
            _ring = new double[capacity];
            _sortScratch = new double[capacity];
        }

        public int Capacity => _ring.Length;

        /// <summary>Samples currently held (at most <see cref="Capacity"/>).</summary>
        public int Count { get; private set; }

        /// <summary>Samples added since the last reset, including ones that fell out of the ring.</summary>
        public long TotalAdded { get; private set; }

        public void Add(double milliseconds)
        {
            if (double.IsNaN(milliseconds) || milliseconds < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(milliseconds));
            }
            _ring[_next] = milliseconds;
            _next = (_next + 1) % _ring.Length;
            if (Count < _ring.Length)
            {
                Count++;
            }
            TotalAdded++;
        }

        public void Reset()
        {
            Count = 0;
            _next = 0;
            TotalAdded = 0;
        }

        public double Mean
        {
            get
            {
                if (Count == 0)
                {
                    return 0;
                }
                double sum = 0;
                for (int i = 0; i < Count; i++)
                {
                    sum += _ring[i];
                }
                return sum / Count;
            }
        }

        public double Max
        {
            get
            {
                double max = 0;
                for (int i = 0; i < Count; i++)
                {
                    if (_ring[i] > max)
                    {
                        max = _ring[i];
                    }
                }
                return max;
            }
        }

        /// <summary>Frames per second implied by the mean frame time; 0 when empty.</summary>
        public double Fps => Mean <= 0 ? 0 : 1000.0 / Mean;

        /// <summary>Nearest-rank percentile, <paramref name="p"/> in [0, 100].</summary>
        public double Percentile(double p)
        {
            if (p < 0 || p > 100 || double.IsNaN(p))
            {
                throw new ArgumentOutOfRangeException(nameof(p));
            }
            if (Count == 0)
            {
                return 0;
            }
            Array.Copy(_ring, _sortScratch, Count);
            Array.Sort(_sortScratch, 0, Count);
            int rank = (int)Math.Ceiling(p / 100.0 * Count);
            return _sortScratch[Math.Max(0, Math.Min(Count - 1, rank - 1))];
        }

        public override string ToString()
            => FormattableString.Invariant($"n={Count} mean={Mean:F2}ms p50={Percentile(50):F2} p95={Percentile(95):F2} p99={Percentile(99):F2} max={Max:F2} fps={Fps:F1}");
    }
}
