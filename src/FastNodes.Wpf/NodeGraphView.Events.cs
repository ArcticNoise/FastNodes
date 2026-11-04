using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Windows;
using FastNodes.Core;

namespace FastNodes
{
    public partial class NodeGraphView
    {
        private readonly ItemSet _knownNodes = new ItemSet();
        private readonly ItemSet _knownConnections = new ItemSet();
        private string? _gesture;
        private bool _batchOpen;
        private bool _moveBatchOpen;
        // The sinks the open batches began on, so turning IsUndoEnabled off or swapping UndoSink mid-gesture still closes them.
        private IEditorUndoSink? _batchSink;
        private IEditorUndoSink? _moveBatchSink;

        /// <summary>A node item joined <see cref="System.Windows.Controls.ItemsControl.ItemsSource"/>.</summary>
        public event EventHandler<GraphItemEventArgs>? NodeAdded;

        /// <summary>A node item left <see cref="System.Windows.Controls.ItemsControl.ItemsSource"/>.</summary>
        public event EventHandler<GraphItemEventArgs>? NodeRemoved;

        /// <summary>A connection item joined <see cref="ConnectionsSource"/>.</summary>
        public event EventHandler<GraphItemEventArgs>? ConnectionAdded;

        /// <summary>A connection item left <see cref="ConnectionsSource"/>.</summary>
        public event EventHandler<GraphItemEventArgs>? ConnectionRemoved;

        /// <summary>A node drag passed the drag threshold; <see cref="NodeDragEventArgs.To"/> equals the start positions.</summary>
        public event EventHandler<NodeDragEventArgs>? DragStarted;

        /// <summary>A node drag ended, dropped or cancelled.</summary>
        public event EventHandler<NodeDragEventArgs>? DragCompleted;

        /// <summary>A node drag dropped the nodes at new positions. Not raised for a cancelled drag.</summary>
        public event EventHandler<NodeDragEventArgs>? NodesMoved;

        /// <summary>The selected nodes or connections changed; read them with <see cref="GetSelectedItems"/>.</summary>
        public event EventHandler? SelectionChanged;

        /// <summary>
        /// The view's graph gained, lost or resized a node. Raised when the graph changes, which for a new ItemsSource is
        /// a frame after <see cref="NodeAdded"/>, and for a templated node again once its container is measured.
        /// </summary>
        internal event EventHandler? GraphNodesChanged;

        private void RaiseGraphNodesChanged() => GraphNodesChanged?.Invoke(this, EventArgs.Empty);

        /// <summary><see cref="Zoom"/> or <see cref="ViewportOffset"/> changed.</summary>
        public event EventHandler? ViewportChanged;

        public static readonly DependencyProperty UndoSinkProperty = DependencyProperty.Register(
            nameof(UndoSink), typeof(IEditorUndoSink), typeof(NodeGraphView), new PropertyMetadata(null));

        /// <summary>Receives the begin and end of every gesture that changes the view model, to group it into one undo step.</summary>
        public static readonly DependencyProperty IsUndoEnabledProperty = DependencyProperty.Register(
            nameof(IsUndoEnabled), typeof(bool), typeof(NodeGraphView), new PropertyMetadata(true, (d, _) => System.Windows.Input.CommandManager.InvalidateRequerySuggested()));

        /// <summary>
        /// When false the view opens no batches on <see cref="UndoSink"/> and does not handle Undo/Redo (Ctrl+Z, Ctrl+Y),
        /// so the keys bubble to the host's own undo system. Events still fire. Default true.
        /// </summary>
        public bool IsUndoEnabled
        {
            get => (bool)GetValue(IsUndoEnabledProperty);
            set => SetValue(IsUndoEnabledProperty, value);
        }

        private IEditorUndoSink? ActiveUndoSink => IsUndoEnabled ? UndoSink : null;

        public IEditorUndoSink? UndoSink
        {
            get => (IEditorUndoSink?)GetValue(UndoSinkProperty);
            set => SetValue(UndoSinkProperty, value);
        }

        /// <summary>The selected node items, in no particular order.</summary>
        public IReadOnlyList<object> GetSelectedItems()
        {
            var list = new List<object>(_ctl.SelectedNodes.Count);
            foreach (var id in _ctl.SelectedNodes)
            {
                var item = RecOf(id)?.Item;
                if (item != null)
                {
                    list.Add(item);
                }
            }
            return list;
        }

        /// <summary>The selected connection items, in no particular order.</summary>
        public IReadOnlyList<object> GetSelectedConnections()
        {
            var list = new List<object>(_ctl.SelectedConnections.Count);
            foreach (var id in _ctl.SelectedConnections)
            {
                var item = id.Value < _connItems.Count ? _connItems[id.Value] : null;
                if (item != null)
                {
                    list.Add(item);
                }
            }
            return list;
        }

        private void RaiseNodeItems(NotifyCollectionChangedEventArgs e)
        {
            switch (e.Action)
            {
                case NotifyCollectionChangedAction.Add:
                    Joined(_knownNodes, e.NewItems, NodeAdded);
                    break;
                case NotifyCollectionChangedAction.Remove:
                    Left(_knownNodes, e.OldItems, NodeRemoved);
                    break;
                case NotifyCollectionChangedAction.Replace:
                    Left(_knownNodes, e.OldItems, NodeRemoved);
                    Joined(_knownNodes, e.NewItems, NodeAdded);
                    break;
                case NotifyCollectionChangedAction.Move:
                    break;
                default:
                    ResetItems(_knownNodes, Items, NodeRemoved, NodeAdded);
                    break;
            }
            if (_live.Count > 0)
            {
                _live.RemoveWhere(item => !_knownNodes.Contains(item));
            }
        }

        private void RaiseConnectionItems(NotifyCollectionChangedEventArgs? e)
        {
            switch (e?.Action)
            {
                case NotifyCollectionChangedAction.Add:
                    Joined(_knownConnections, e.NewItems, ConnectionAdded);
                    break;
                case NotifyCollectionChangedAction.Remove:
                    Left(_knownConnections, e.OldItems, ConnectionRemoved);
                    break;
                case NotifyCollectionChangedAction.Replace:
                    Left(_knownConnections, e.OldItems, ConnectionRemoved);
                    Joined(_knownConnections, e.NewItems, ConnectionAdded);
                    break;
                case NotifyCollectionChangedAction.Move:
                    break;
                default:
                    ResetItems(_knownConnections, ConnectionsSource, ConnectionRemoved, ConnectionAdded);
                    break;
            }
        }

        private void Joined(ItemSet set, System.Collections.IList? items, EventHandler<GraphItemEventArgs>? handler)
        {
            if (items == null)
            {
                return;
            }
            foreach (var item in items)
            {
                if (set.Add(item))
                {
                    handler?.Invoke(this, new GraphItemEventArgs(item!));
                }
            }
        }

        private void Left(ItemSet set, System.Collections.IList? items, EventHandler<GraphItemEventArgs>? handler)
        {
            if (items == null)
            {
                return;
            }
            foreach (var item in items)
            {
                if (set.Remove(item))
                {
                    handler?.Invoke(this, new GraphItemEventArgs(item!));
                }
            }
        }

        private void ResetItems(ItemSet set, System.Collections.IEnumerable? source, EventHandler<GraphItemEventArgs>? removedHandler, EventHandler<GraphItemEventArgs>? addedHandler)
        {
            var removed = new List<object>();
            var added = new List<object>();
            set.Reset(source, removed, added);
            foreach (var item in removed)
            {
                removedHandler?.Invoke(this, new GraphItemEventArgs(item));
            }
            foreach (var item in added)
            {
                addedHandler?.Invoke(this, new GraphItemEventArgs(item));
            }
        }

        private void RaiseSelectionChanged() => SelectionChanged?.Invoke(this, EventArgs.Empty);

        private void RaiseViewportChanged() => ViewportChanged?.Invoke(this, EventArgs.Empty);

        private void OnDragStartedCore(IReadOnlyList<NodeId> nodes, IReadOnlyList<Vec> from)
        {
            var sink = ActiveUndoSink;
            if (sink != null && !_moveBatchOpen)
            {
                _moveBatchOpen = true;
                _moveBatchSink = sink;
                sink.BeginBatch(UndoBatch.Move);
            }
            var handler = DragStarted;
            if (handler != null)
            {
                var start = Points(from);
                handler(this, new NodeDragEventArgs(ItemsOf(nodes), start, start, false));
            }
        }

        private void OnDragEndedCore(IReadOnlyList<NodeId> nodes, IReadOnlyList<Vec> from, bool cancelled)
        {
            if (DragCompleted != null || (!cancelled && NodesMoved != null))
            {
                var to = new List<Point>(nodes.Count);
                for (int i = 0; i < nodes.Count; i++)
                {
                    to.Add(_graph.GetNodeBounds(nodes[i]).Location.ToPoint());
                }
                var args = new NodeDragEventArgs(ItemsOf(nodes), Points(from), to, cancelled);
                DragCompleted?.Invoke(this, args);
                if (!cancelled)
                {
                    NodesMoved?.Invoke(this, args);
                }
            }
            if (!cancelled)
            {
                MoveTiesWithNodes(nodes, from);
            }
            EndGroupDrag(cancelled);
            if (_moveBatchOpen)
            {
                _moveBatchOpen = false;
                var open = _moveBatchSink;
                _moveBatchSink = null;
                open?.EndBatch();
            }
        }

        private List<object> ItemsOf(IReadOnlyList<NodeId> nodes)
        {
            var list = new List<object>(nodes.Count);
            for (int i = 0; i < nodes.Count; i++)
            {
                var item = RecOf(nodes[i])?.Item;
                if (item != null)
                {
                    list.Add(item);
                }
            }
            return list;
        }

        private static List<Point> Points(IReadOnlyList<Vec> from)
        {
            var list = new List<Point>(from.Count);
            for (int i = 0; i < from.Count; i++)
            {
                list.Add(from[i].ToPoint());
            }
            return list;
        }

        /// <summary>Runs a controller call that may change the view model, naming the undo batch its changes fall into.</summary>
        private T InGesture<T>(string name, Func<T> call)
        {
            string? outer = _gesture;
            _gesture = name;
            try
            {
                return call();
            }
            finally
            {
                _gesture = outer;
                if (outer == null && _batchOpen)
                {
                    _batchOpen = false;
                    var open = _batchSink;
                    _batchSink = null;
                    open?.EndBatch();
                }
            }
        }

        /// <summary>Opens the current gesture's undo batch before its first view-model change.</summary>
        private void EnsureBatch()
        {
            if (_batchOpen || _moveBatchOpen)
            {
                return;
            }
            var sink = ActiveUndoSink;
            if (sink != null)
            {
                _batchOpen = true;
                _batchSink = sink;
                sink.BeginBatch(_gesture ?? UndoBatch.Delete);
            }
        }
    }
}
