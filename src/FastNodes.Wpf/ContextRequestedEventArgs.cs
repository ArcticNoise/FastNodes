using System;
using System.Windows;

namespace FastNodes
{
    /// <summary>A right click on the editor; set <see cref="Handled"/> to keep the editor from opening its own menu.</summary>
    public sealed class ContextRequestedEventArgs : EventArgs
    {
        public ContextRequestedEventArgs(EditorHit hit, Point screen)
        {
            Hit = hit;
            Screen = screen;
        }

        /// <summary>What lies under the click. A node or connection hit is already the selection.</summary>
        public EditorHit Hit { get; }

        /// <summary>The click in editor coordinates; <see cref="EditorHit.World"/> holds it in world coordinates.</summary>
        public Point Screen { get; }

        public bool Handled { get; set; }
    }
}
