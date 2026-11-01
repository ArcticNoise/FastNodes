using System;
using System.Collections.Generic;

namespace FastNodes.Core
{
    /// <summary>Tunables. Distances are in screen pixels so they feel the same at every zoom.</summary>
    public sealed class InteractionOptions
    {
        public double MinZoom { get; set; } = 0.1;
        public double MaxZoom { get; set; } = 4;
        public double DragThreshold { get; set; } = 3;
        public double HitTolerance { get; set; } = 4;
        /// <summary>World-unit grid that dragged nodes snap to. 0 disables snapping.</summary>
        public double GridSnap { get; set; }
        public bool AllowCycles { get; set; } = true;
    }
}
