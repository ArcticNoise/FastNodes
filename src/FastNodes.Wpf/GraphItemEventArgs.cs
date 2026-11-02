using System;

namespace FastNodes
{
    /// <summary>A node or connection item that joined or left the editor.</summary>
    public sealed class GraphItemEventArgs : EventArgs
    {
        public GraphItemEventArgs(object item)
        {
            Item = item;
        }

        /// <summary>The view-model item from <c>ItemsSource</c> or <c>ConnectionsSource</c>.</summary>
        public object Item { get; }
    }
}
