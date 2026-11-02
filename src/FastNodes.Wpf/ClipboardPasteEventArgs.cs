using System;
using System.Windows;

namespace FastNodes
{
    /// <summary>Paste is running inside an undo batch. The view model deserializes <see cref="Data"/> and adds the items.</summary>
    public sealed class ClipboardPasteEventArgs : EventArgs
    {
        public ClipboardPasteEventArgs(Point worldPoint, object? data)
        {
            WorldPoint = worldPoint;
            Data = data;
        }

        /// <summary>Where to paste: the pointer over the editor, else the view center.</summary>
        public Point WorldPoint { get; }

        /// <summary>Clipboard data in <see cref="NodeGraphView.ClipboardFormat"/>, or null when there is none or no format is set.</summary>
        public object? Data { get; }

        /// <summary>Set to skip <see cref="NodeGraphView.PasteCommand"/>.</summary>
        public bool Handled { get; set; }
    }
}
