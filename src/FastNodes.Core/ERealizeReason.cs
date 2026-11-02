using System;

namespace FastNodes.Core
{
    /// <summary>Why a drawn node needs its real control.</summary>
    [Flags]
    public enum ERealizeReason
    {
        None = 0,
        Hovered = 1,
        NearSocket = 2,
        Selected = 4,
        Dragged = 8,
        Focused = 16,
        Zoom = 32,
        /// <summary>The node has no drawing; it is always a control.</summary>
        Pinned = 64,
        /// <summary>The view model keeps the node a live control (an inline editor).</summary>
        Live = 128,
    }
}
