using System.Collections;
using System.Windows;
using System.Windows.Input;
using FastNodes.Core;

namespace FastNodes
{
    public partial class NodeGraphView
    {
        private static void RegisterCommands()
        {
            var t = typeof(NodeGraphView);
            Bind(t, ApplicationCommands.Delete, (v, _) => v.DeleteSelection(), (v, _) => v.CanDeleteSelection());
            CommandManager.RegisterClassInputBinding(t, new KeyBinding(ApplicationCommands.Delete, Key.Back, ModifierKeys.None));
            Bind(t, ApplicationCommands.SelectAll, (v, _) => v.SelectAll(), (v, _) => v._ctl.Mode == EInteractionMode.Idle && v._graph.NodeCount > 0);
            Bind(t, NodeGraphCommands.ClearSelection, (v, _) => v.ClearSelection(), (v, _) => v._ctl.SelectedNodes.Count + v._ctl.SelectedConnections.Count > 0);
            Bind(t, NodeGraphCommands.FitToSelection, (v, _) => v.FitToSelection(), (v, _) => v._ctl.SelectedNodes.Count > 0);
            Bind(t, NodeGraphCommands.FitToContent, (v, _) => v.FitToContent(), (v, _) => v._graph.NodeCount > 0);
            Bind(t, NodeGraphCommands.AutoLayout, (v, _) => v.AutoLayout(v._ctl.SelectedNodes.Count > 1, v.AutoLayoutOptions), (v, _) => v._ctl.Mode == EInteractionMode.Idle && v._graph.NodeCount > 1);
            Bind(t, NodeGraphCommands.CreateSubgraph, (v, _) => v.CreateSubgraph(), (v, _) => v.CanEditSubgraphs() && v._ctl.SelectedNodes.Count > 0);
            Bind(t, NodeGraphCommands.ExpandSubgraph, (v, _) => v.ExpandSubgraph(), (v, _) => v.CanEditSubgraphs() && v.SelectedSubgraphs(v.SubgraphHost!).Count > 0);
            Bind(t, NodeGraphCommands.MergeIntoSubgraph, (v, _) => v.MergeIntoSubgraph(), (v, _) => v.CanEditSubgraphs() && v._ctl.SelectedNodes.Count > 1 && v.SelectedSubgraphs(v.SubgraphHost!).Count == 1);
            Bind(t, NodeGraphCommands.EnterSubgraph, (v, _) => v.EnterSubgraph(), (v, _) => v.CanEnterSubgraph());
            Bind(t, NodeGraphCommands.ExitSubgraph, (v, _) => v.ExitSubgraph(), (v, _) => v.CanEditSubgraphs());
            Bind(t, NodeGraphCommands.AddSubgraphInput, (v, _) => v.AddSubgraphPort(ESocketDirection.Input), (v, _) => v.CanEditSubgraphs());
            Bind(t, NodeGraphCommands.AddSubgraphOutput, (v, _) => v.AddSubgraphPort(ESocketDirection.Output), (v, _) => v.CanEditSubgraphs());
            Bind(t, NodeGraphCommands.RotateClockwise, (v, _) => v.RotateReroutes(1), (v, _) => v.SelectedReroutes().Count > 0);
            Bind(t, NodeGraphCommands.RotateCounterClockwise, (v, _) => v.RotateReroutes(-1), (v, _) => v.SelectedReroutes().Count > 0);
            Bind(t, ApplicationCommands.Copy, (v, _) => v.RunCopy(), (v, _) => v.CanCopy(v.CopyCommand));
            Bind(t, ApplicationCommands.Cut, (v, _) => v.RunCut(), (v, _) => v.CanCopy(v.CutCommand));
            Bind(t, NodeGraphCommands.Duplicate, (v, _) => v.ForwardInBatch(UndoBatch.Duplicate, v.DuplicateCommand, v.SelectionParameter()), (v, _) => v.CanForwardSelection(v.DuplicateCommand));
            Bind(t, ApplicationCommands.Paste, (v, p) => v.RunPaste(v.PastePoint(p)), (v, p) => v.PasteRequested != null || v.CanForward(v.PasteCommand, v.PastePoint(p)));
            Bind(t, ApplicationCommands.Undo, (v, p) => v.Forward(v.UndoCommand, p), (v, p) => v.CanForward(v.UndoCommand, p), v => v.IsUndoEnabled);
            Bind(t, ApplicationCommands.Redo, (v, p) => v.Forward(v.RedoCommand, p), (v, p) => v.CanForward(v.RedoCommand, p), v => v.IsUndoEnabled);
        }

        private delegate void Run(NodeGraphView view, object? parameter);

        private delegate bool Can(NodeGraphView view, object? parameter);

        /// <summary>Binds <paramref name="command"/> on the class. While <paramref name="owns"/> is false the view leaves it unhandled, so it routes on to the host.</summary>
        private static void Bind(System.Type type, ICommand command, Run run, Can can, System.Func<NodeGraphView, bool>? owns = null)
        {
            CommandManager.RegisterClassCommandBinding(type, new CommandBinding(
                command,
                (s, e) =>
                {
                    if (s is NodeGraphView v && (owns == null || owns(v)))
                    {
                        run(v, e.Parameter);
                        e.Handled = true;
                    }
                },
                (s, e) =>
                {
                    if (s is NodeGraphView v && (owns == null || owns(v)))
                    {
                        e.CanExecute = can(v, e.Parameter);
                        e.Handled = true;
                    }
                }));
        }

        public static readonly DependencyProperty CopyCommandProperty = DependencyProperty.Register(
            nameof(CopyCommand), typeof(ICommand), typeof(NodeGraphView), new PropertyMetadata(null));

        /// <summary>Receives an <see cref="IList"/> of the selected node items on Copy (Ctrl+C).</summary>
        public ICommand? CopyCommand
        {
            get => (ICommand?)GetValue(CopyCommandProperty);
            set => SetValue(CopyCommandProperty, value);
        }

        public static readonly DependencyProperty CutCommandProperty = DependencyProperty.Register(
            nameof(CutCommand), typeof(ICommand), typeof(NodeGraphView), new PropertyMetadata(null));

        /// <summary>Receives an <see cref="IList"/> of the selected node items on Cut (Ctrl+X), inside an undo batch.</summary>
        public ICommand? CutCommand
        {
            get => (ICommand?)GetValue(CutCommandProperty);
            set => SetValue(CutCommandProperty, value);
        }

        public static readonly DependencyProperty PasteCommandProperty = DependencyProperty.Register(
            nameof(PasteCommand), typeof(ICommand), typeof(NodeGraphView), new PropertyMetadata(null));

        /// <summary>
        /// Receives the world <see cref="Point"/> to paste at on Paste (Ctrl+V), inside an undo batch: the pointer when it is
        /// over the editor, else the center of the view. A <see cref="Point"/> command parameter is used as given.
        /// </summary>
        public ICommand? PasteCommand
        {
            get => (ICommand?)GetValue(PasteCommandProperty);
            set => SetValue(PasteCommandProperty, value);
        }

        public static readonly DependencyProperty DuplicateCommandProperty = DependencyProperty.Register(
            nameof(DuplicateCommand), typeof(ICommand), typeof(NodeGraphView), new PropertyMetadata(null));

        /// <summary>Receives an <see cref="IList"/> of the selected node items on Duplicate (Ctrl+D), inside an undo batch.</summary>
        public ICommand? DuplicateCommand
        {
            get => (ICommand?)GetValue(DuplicateCommandProperty);
            set => SetValue(DuplicateCommandProperty, value);
        }

        public static readonly DependencyProperty UndoCommandProperty = DependencyProperty.Register(
            nameof(UndoCommand), typeof(ICommand), typeof(NodeGraphView), new PropertyMetadata(null));

        /// <summary>Runs on Undo (Ctrl+Z) with the routed command's parameter.</summary>
        public ICommand? UndoCommand
        {
            get => (ICommand?)GetValue(UndoCommandProperty);
            set => SetValue(UndoCommandProperty, value);
        }

        public static readonly DependencyProperty RedoCommandProperty = DependencyProperty.Register(
            nameof(RedoCommand), typeof(ICommand), typeof(NodeGraphView), new PropertyMetadata(null));

        /// <summary>Runs on Redo (Ctrl+Y) with the routed command's parameter.</summary>
        public ICommand? RedoCommand
        {
            get => (ICommand?)GetValue(RedoCommandProperty);
            set => SetValue(RedoCommandProperty, value);
        }

        /// <summary>Deletes the selection as the Delete key does. Returns false when nothing was deleted.</summary>
        public bool DeleteSelection() => InGesture(UndoBatch.Delete, () => _ctl.KeyDown(EEditorKey.Delete));

        private bool CanDeleteSelection()
            => _ctl.Mode == EInteractionMode.Idle
            && ((_ctl.SelectedNodes.Count > 0 && DeleteNodesCommand != null) || (_ctl.SelectedConnections.Count > 0 && DisconnectCommand != null));

        private IList? SelectionParameter()
        {
            if (_ctl.SelectedNodes.Count == 0)
            {
                return null;
            }
            return (IList)GetSelectedItems();
        }

        private Point PastePoint(object? parameter)
        {
            if (parameter is Point given)
            {
                return given;
            }
            var p = Mouse.GetPosition(this);
            if (IsMouseOver && p.X >= 0 && p.Y >= 0 && p.X <= ActualWidth && p.Y <= ActualHeight)
            {
                return ScreenToWorld(p);
            }
            return ScreenToWorld(new Point(ActualWidth / 2, ActualHeight / 2));
        }

        private bool CanCopy(ICommand? command) => (CopyRequested != null && _ctl.SelectedNodes.Count > 0) || CanForwardSelection(command);

        private bool CanForwardSelection(ICommand? command)
        {
            var items = command == null ? null : SelectionParameter();
            return items != null && command!.CanExecute(items);
        }

        private bool CanForward(ICommand? command, object? parameter) => command != null && command.CanExecute(parameter);

        private void Forward(ICommand? command, object? parameter)
        {
            if (command != null && command.CanExecute(parameter))
            {
                command.Execute(parameter);
            }
        }

        private void ForwardInBatch(string name, ICommand? command, object? parameter)
            => InGesture(name, () =>
            {
                if (command != null && command.CanExecute(parameter))
                {
                    EnsureBatch();
                    command.Execute(parameter);
                }
                return true;
            });
    }
}
