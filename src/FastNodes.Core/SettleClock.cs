using System;

namespace FastNodes.Core
{
    /// <summary>
    /// Decides when a zoom gesture has settled. The quiet period counts from the frame that showed the last zoom step,
    /// not from the input that caused it. A slow frame therefore delays the settle instead of triggering it: when one
    /// frame takes 200 ms, the countdown restarts when that frame is done, so the next wheel notch still lands inside it.
    /// Without this, a slow frame made the editor re-render its caches mid-gesture, which made the next frame slow too.
    /// Times are milliseconds on any monotonic clock.
    /// </summary>
    public sealed class SettleClock
    {
        private readonly double _delayMs;
        private readonly int _framesToShow;
        private int _framesLeft;
        private double _quietSince;

        /// <param name="delayMs">Quiet time after the last zoom step was shown.</param>
        /// <param name="framesToShow">
        /// Frames after a step whose start restarts the countdown. Two: the first frame draws the step, and the second one
        /// starts only once the first was presented.
        /// </param>
        public SettleClock(double delayMs, int framesToShow = 2)
        {
            if (!(delayMs >= 0) || double.IsInfinity(delayMs))
            {
                throw new ArgumentOutOfRangeException(nameof(delayMs));
            }
            if (framesToShow < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(framesToShow));
            }
            _delayMs = delayMs;
            _framesToShow = framesToShow;
        }

        /// <summary>A zoom gesture is running: cached layers stretch instead of re-rendering.</summary>
        public bool Settling { get; private set; }

        /// <summary>True while a recent step still needs frames to be shown. The caller must keep frames coming.</summary>
        public bool WaitingForFrames => _framesLeft > 0;

        /// <summary>A zoom step happened at <paramref name="now"/>.</summary>
        public void Step(double now)
        {
            Settling = true;
            _framesLeft = _framesToShow;
            _quietSince = now;
        }

        /// <summary>A frame started at <paramref name="now"/>.</summary>
        public void Frame(double now)
        {
            if (_framesLeft <= 0)
            {
                return;
            }
            _framesLeft--;
            _quietSince = now;
        }

        /// <summary>Milliseconds until <see cref="TrySettle"/> can succeed; 0 when it can now, infinity while frames are pending.</summary>
        public double Remaining(double now)
        {
            if (!Settling)
            {
                return 0;
            }
            if (_framesLeft > 0)
            {
                return double.PositiveInfinity;
            }
            return Math.Max(0, _delayMs - (now - _quietSince));
        }

        /// <summary>Ends the gesture if it has been quiet long enough. Returns true once per gesture, when it settles.</summary>
        public bool TrySettle(double now)
        {
            if (!Settling || _framesLeft > 0 || now - _quietSince < _delayMs)
            {
                return false;
            }
            Settling = false;
            return true;
        }

        /// <summary>Ends the gesture now, for example when the view is replaced.</summary>
        public void Reset()
        {
            Settling = false;
            _framesLeft = 0;
        }
    }
}
