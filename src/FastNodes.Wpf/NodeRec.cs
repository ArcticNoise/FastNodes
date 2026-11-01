using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using FastNodes.Core;

namespace FastNodes
{
    internal sealed class NodeRec
    {
        public NodeId Id;
        public object Item = null!;
        public NodeContainer? C;
        /// <summary>Set when the node can be drawn: from the drawer, or from a snapshot.</summary>
        public NodeLayout? Layout;
        public BitmapSource? Snapshot;
        public bool FromSnapshot;
        /// <summary>Where the capture sits relative to the node's top-left; wider than the node when sockets overhang it.</summary>
        public Rect SnapshotRect;
        /// <summary>The node's drawing. It never moves; <see cref="Host"/> carries the node's position.</summary>
        public DrawingVisual? V;
        /// <summary>
        /// Parent of <see cref="V"/> in the node layer, offset to the node's position. Moving a DrawingVisual by its own
        /// Offset makes WPF walk its drawing again to recompute its bounds every frame (PathGeometry bounds included);
        /// moving a parent with no content of its own reuses the child's cached bounds.
        /// </summary>
        public ContainerVisual? Host;
        /// <summary>Selection overlay over <see cref="V"/>, when the drawer is an <see cref="INodeSelectionDrawer"/>.</summary>
        public DrawingVisual? Sel;
        /// <summary>Whether <see cref="V"/> was drawn with the selected look (no overlay for the item): only a redraw clears it.</summary>
        public bool BaseSelected;
        public bool Shown, Stale = true, DrawnSelected, Subscribed;
        public long DropFrame = -1;
        /// <summary>Frame the drawing was last rendered; its bitmap cache waits a frame so it does not rasterize twice.</summary>
        public long DrawnFrame = -10;
        /// <summary>Scale of the bitmap <see cref="V"/> shows, or null while it holds the drawer's vectors.</summary>
        public double? ImageScale;
    }
}
