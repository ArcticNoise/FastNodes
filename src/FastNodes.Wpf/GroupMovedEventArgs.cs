using System;
using System.Windows;

namespace FastNodes
{
    /// <summary>A group frame was dragged. Move its bounds by <see cref="Offset"/> in the view model; its nodes have already moved.</summary>
    public sealed class GroupMovedEventArgs : EventArgs
    {
        public GroupMovedEventArgs(object group, Vector offset)
        {
            Group = group;
            Offset = offset;
        }

        public object Group { get; }

        public Vector Offset { get; }
    }
}
