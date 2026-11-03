using System.Windows.Input;

namespace FastNodes
{
    /// <summary>
    /// Editor commands beyond <see cref="ApplicationCommands"/>. <see cref="NodeGraphView"/> also binds
    /// <see cref="ApplicationCommands.Delete"/> (Delete, Backspace), <see cref="ApplicationCommands.SelectAll"/>, Copy, Cut,
    /// Paste, Undo and Redo, so menus and buttons can target it with the standard commands.
    /// </summary>
    public static class NodeGraphCommands
    {
        /// <summary>Duplicates the selected nodes through <see cref="NodeGraphView.DuplicateCommand"/>. Ctrl+D.</summary>
        public static readonly RoutedUICommand Duplicate = new RoutedUICommand(
            "Duplicate", nameof(Duplicate), typeof(NodeGraphCommands), new InputGestureCollection { new KeyGesture(Key.D, ModifierKeys.Control) });

        /// <summary>Zooms to the selected nodes.</summary>
        public static readonly RoutedUICommand FitToSelection = new RoutedUICommand("Fit to selection", nameof(FitToSelection), typeof(NodeGraphCommands));

        /// <summary>Zooms to every node.</summary>
        public static readonly RoutedUICommand FitToContent = new RoutedUICommand("Fit to content", nameof(FitToContent), typeof(NodeGraphCommands));

        /// <summary>
        /// Arranges the nodes left to right with <see cref="NodeGraphView.AutoLayout"/>: the selected nodes when two or more
        /// are selected, else every node. Ctrl+L.
        /// </summary>
        public static readonly RoutedUICommand AutoLayout = new RoutedUICommand(
            "Auto layout", nameof(AutoLayout), typeof(NodeGraphCommands), new InputGestureCollection { new KeyGesture(Key.L, ModifierKeys.Control) });

        /// <summary>Clears the selection.</summary>
        public static readonly RoutedUICommand ClearSelection = new RoutedUICommand("Clear selection", nameof(ClearSelection), typeof(NodeGraphCommands));
    }
}
