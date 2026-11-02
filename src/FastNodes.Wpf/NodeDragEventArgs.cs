using System;
using System.Collections.Generic;
using System.Windows;

namespace FastNodes
{
    /// <summary>A node drag: the dragged items with their positions before and (once it ends) after it.</summary>
    public sealed class NodeDragEventArgs : EventArgs
    {
        public NodeDragEventArgs(IReadOnlyList<object> items, IReadOnlyList<Point> from, IReadOnlyList<Point> to, bool cancelled)
        {
            Items = items;
            From = from;
            To = to;
            Cancelled = cancelled;
        }

        /// <summary>The dragged node items.</summary>
        public IReadOnlyList<object> Items { get; }

        /// <summary>World positions before the drag, in the order of <see cref="Items"/>.</summary>
        public IReadOnlyList<Point> From { get; }

        /// <summary>World positions after the drag; equal to <see cref="From"/> when the drag starts or is cancelled.</summary>
        public IReadOnlyList<Point> To { get; }

        /// <summary>The drag was cancelled (Escape or lost capture) and the nodes went back to <see cref="From"/>.</summary>
        public bool Cancelled { get; }
    }
}
