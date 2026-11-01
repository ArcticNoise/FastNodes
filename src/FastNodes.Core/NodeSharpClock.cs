using System;

namespace FastNodes.Core
{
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
            if (!Waiting || !allSharp)
            {
                return null;
            }
            double ms = Math.Max(0, nowMs - _since);
            _since = double.NaN;
            return ms;
        }
    }
}
