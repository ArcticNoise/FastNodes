using System;

namespace FastNodes
{
    /// <summary>
    /// Rendering mechanisms for the connection layer. All are on by default; turning one off is an ablation for measuring what it saves.
    /// </summary>
    [Flags]
    public enum ConnectionRenderFeatures
    {
        None = 0,

        /// <summary>
        /// Rasterize the static connections (and the grid) once into a bitmap that covers the view plus a margin. Pan and zoom
        /// move the bitmap; it is redrawn when the view leaves it, or at the new scale once zooming settles.
        /// </summary>
        Cache = 1,

        /// <summary>One geometry per stroke pen instead of one per connection.</summary>
        Batch = 2,

        /// <summary>While nodes are dragged, redraw only their connections in a separate layer; without it every connection redraws per step.</summary>
        LiveDragLayer = 4,

        /// <summary>
        /// Within the live drag layer, connections whose both ends move are drawn once and translated, so a select-all drag
        /// redraws only the connections that cross the selection edge.
        /// </summary>
        RigidDrag = 8,

        All = Cache | Batch | LiveDragLayer | RigidDrag,
    }
}
