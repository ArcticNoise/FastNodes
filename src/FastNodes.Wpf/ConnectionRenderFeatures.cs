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

        /// <summary>
        /// With <see cref="Cache"/>, rasterize the grid into its own bitmap. Redrawing the static connections (drag start and
        /// end, connect, disconnect) then leaves the grid bitmap alone. It is redrawn only when the view leaves it or the scale
        /// or grid look changes.
        /// </summary>
        GridLayer = 16,

        /// <summary>
        /// With <see cref="Batch"/>, a layer that is rasterized into a bitmap (static, rigid) still draws one geometry per
        /// connection; only vector layers batch. Run 6: each re-raster of a batched cached layer was followed by a 160 to 350 ms
        /// frame at 1000 connections, while unbatched vector connections redrew every frame at a steady 33 ms. The guess is that
        /// anti-aliasing one geometry of hundreds of overlapping strokes costs far more than the strokes one by one.
        /// </summary>
        SplitCached = 32,

        All = Cache | Batch | LiveDragLayer | RigidDrag | GridLayer | SplitCached,
    }
}
