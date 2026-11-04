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

        /// <summary>Makes a subgraph of the selected nodes with <see cref="NodeGraphView.CreateSubgraph"/>. Ctrl+G.</summary>
        public static readonly RoutedUICommand CreateSubgraph = new RoutedUICommand(
            "Create subgraph", nameof(CreateSubgraph), typeof(NodeGraphCommands), new InputGestureCollection { new KeyGesture(Key.G, ModifierKeys.Control) });

        /// <summary>Dissolves the selected subgraphs with <see cref="NodeGraphView.ExpandSubgraph"/>. Ctrl+Shift+G.</summary>
        public static readonly RoutedUICommand ExpandSubgraph = new RoutedUICommand(
            "Expand subgraph", nameof(ExpandSubgraph), typeof(NodeGraphCommands), new InputGestureCollection { new KeyGesture(Key.G, ModifierKeys.Control | ModifierKeys.Shift) });

        /// <summary>Moves the selected nodes into the one selected subgraph with <see cref="NodeGraphView.MergeIntoSubgraph"/>. Ctrl+Shift+M.</summary>
        public static readonly RoutedUICommand MergeIntoSubgraph = new RoutedUICommand(
            "Merge into subgraph", nameof(MergeIntoSubgraph), typeof(NodeGraphCommands), new InputGestureCollection { new KeyGesture(Key.M, ModifierKeys.Control | ModifierKeys.Shift) });

        /// <summary>Shows the inside of the selected subgraph with <see cref="NodeGraphView.EnterSubgraph"/>. Ctrl+Enter.</summary>
        public static readonly RoutedUICommand EnterSubgraph = new RoutedUICommand(
            "Enter subgraph", nameof(EnterSubgraph), typeof(NodeGraphCommands), new InputGestureCollection { new KeyGesture(Key.Enter, ModifierKeys.Control) });

        /// <summary>Goes back to the parent level with <see cref="NodeGraphView.ExitSubgraph"/>. Ctrl+Backspace.</summary>
        public static readonly RoutedUICommand ExitSubgraph = new RoutedUICommand(
            "Exit subgraph", nameof(ExitSubgraph), typeof(NodeGraphCommands), new InputGestureCollection { new KeyGesture(Key.Back, ModifierKeys.Control) });

        /// <summary>Adds an input to the subgraph being shown with <see cref="NodeGraphView.AddSubgraphPort"/>.</summary>
        public static readonly RoutedUICommand AddSubgraphInput = new RoutedUICommand("Add subgraph input", nameof(AddSubgraphInput), typeof(NodeGraphCommands));

        /// <summary>Adds an output to the subgraph being shown with <see cref="NodeGraphView.AddSubgraphPort"/>.</summary>
        public static readonly RoutedUICommand AddSubgraphOutput = new RoutedUICommand("Add subgraph output", nameof(AddSubgraphOutput), typeof(NodeGraphCommands));

        /// <summary>Turns the selected reroute pins 15° clockwise with <see cref="NodeGraphView.RotateReroutes"/>. Ctrl+R.</summary>
        public static readonly RoutedUICommand RotateClockwise = new RoutedUICommand(
            "Rotate pin 15° clockwise", nameof(RotateClockwise), typeof(NodeGraphCommands), new InputGestureCollection { new KeyGesture(Key.R, ModifierKeys.Control) });

        /// <summary>Turns the selected reroute pins 15° counter-clockwise. Ctrl+Shift+R.</summary>
        public static readonly RoutedUICommand RotateCounterClockwise = new RoutedUICommand(
            "Rotate pin 15° counter-clockwise", nameof(RotateCounterClockwise), typeof(NodeGraphCommands), new InputGestureCollection { new KeyGesture(Key.R, ModifierKeys.Control | ModifierKeys.Shift) });

        /// <summary>Clears the selection.</summary>
        public static readonly RoutedUICommand ClearSelection = new RoutedUICommand("Clear selection", nameof(ClearSelection), typeof(NodeGraphCommands));
    }
}
