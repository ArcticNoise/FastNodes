using System;

namespace FastNodes.Core
{
    /// <summary>
    /// How many waiting node containers to realize in the next frame. A large load shows its first frame with
    /// <see cref="FirstBatch"/> nodes and realizes the rest over the following frames: the count grows by a quarter while
    /// frames stay within <see cref="TargetFrameMs"/> and halves when one does not.
    /// </summary>
    public sealed class RealizationPacer
    {
        /// <summary>Nodes realized in the first frame of a load; a load of at most this many is not paced.</summary>
        public const int FirstBatch = 64;
        public const int MinBatch = 8;
        public const int MaxBatch = 256;
        public const double TargetFrameMs = 50;

        public int Batch { get; private set; } = MinBatch * 2;

        /// <summary>The batch for the next frame, given the last frame interval in milliseconds (0 or less if unknown).</summary>
        public int Next(double lastFrameMs)
        {
            if (lastFrameMs > TargetFrameMs) Batch = Math.Max(MinBatch, Batch / 2);
            else if (lastFrameMs > 0) Batch = Math.Min(MaxBatch, Batch + Math.Max(1, Batch / 4));
            return Batch;
        }

        public void Reset() => Batch = MinBatch * 2;
    }
}
