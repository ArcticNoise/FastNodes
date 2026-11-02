using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using FastNodes.Core;

namespace FastNodes
{
    public partial class NodeGraphView
    {
        /// <summary>
        /// A right click (no pan) on the editor. Raised before the editor opens <see cref="NodeContextMenu"/>,
        /// <see cref="SocketContextMenu"/>, <see cref="ConnectionContextMenu"/> or <see cref="CanvasContextMenu"/>.
        /// </summary>
        public event EventHandler<ContextRequestedEventArgs>? ContextRequested;

        public static readonly DependencyProperty NodeContextMenuProperty = DependencyProperty.Register(
            nameof(NodeContextMenu), typeof(ContextMenu), typeof(NodeGraphView), new PropertyMetadata(null));

        /// <summary>Opened on a right click on a node, with the node item as its DataContext.</summary>
        public ContextMenu? NodeContextMenu
        {
            get => (ContextMenu?)GetValue(NodeContextMenuProperty);
            set => SetValue(NodeContextMenuProperty, value);
        }

        public static readonly DependencyProperty SocketContextMenuProperty = DependencyProperty.Register(
            nameof(SocketContextMenu), typeof(ContextMenu), typeof(NodeGraphView), new PropertyMetadata(null));

        /// <summary>Opened on a right click on a socket, with the socket item as its DataContext.</summary>
        public ContextMenu? SocketContextMenu
        {
            get => (ContextMenu?)GetValue(SocketContextMenuProperty);
            set => SetValue(SocketContextMenuProperty, value);
        }

        public static readonly DependencyProperty ConnectionContextMenuProperty = DependencyProperty.Register(
            nameof(ConnectionContextMenu), typeof(ContextMenu), typeof(NodeGraphView), new PropertyMetadata(null));

        /// <summary>Opened on a right click on a connection, with the connection item as its DataContext.</summary>
        public ContextMenu? ConnectionContextMenu
        {
            get => (ContextMenu?)GetValue(ConnectionContextMenuProperty);
            set => SetValue(ConnectionContextMenuProperty, value);
        }

        public static readonly DependencyProperty CanvasContextMenuProperty = DependencyProperty.Register(
            nameof(CanvasContextMenu), typeof(ContextMenu), typeof(NodeGraphView), new PropertyMetadata(null));

        /// <summary>Opened on a right click on empty canvas; it keeps the DataContext it inherits.</summary>
        public ContextMenu? CanvasContextMenu
        {
            get => (ContextMenu?)GetValue(CanvasContextMenuProperty);
            set => SetValue(CanvasContextMenuProperty, value);
        }

        /// <summary>The world point of the last context request, for a paste or an add-node command run from its menu.</summary>
        public Point LastContextWorldPoint { get; private set; }

        /// <summary>What lies under a point in editor coordinates, with the tolerance a press uses.</summary>
        /// <summary>
        /// Custom pointer gestures, asked in order on each press before the built-in ones. Tools draw their own feedback,
        /// for example in an adorner, and change the view model themselves.
        /// </summary>
        public IList<IInteractionTool> InteractionTools => _ctl.Tools;

        public EditorHit HitTest(Point screen) => ToEditorHit(_ctl.HitTest(screen.ToVec()), ScreenToWorld(screen));

        /// <summary>The node items whose bounds intersect a world rectangle.</summary>
        public IReadOnlyList<object> NodesIn(Rect world)
        {
            var ids = new List<NodeId>();
            _graph.QueryNodes(new Box(world.X, world.Y, world.Width, world.Height), ids);
            return ItemsOf(ids);
        }

        /// <summary>World bounds of a node item the editor knows, or null.</summary>
        public Rect? GetNodeBounds(object item)
        {
            if (item != null && _recByItem.TryGetValue(item, out var r))
            {
                return _graph.GetNodeBounds(r.Id).ToRect();
            }
            return null;
        }

        /// <summary>World bounds enclosing every node, or null for an empty editor.</summary>
        public Rect? ContentBounds => _graph.ContentBounds()?.ToRect();

        /// <summary>Appends the world bounds of every node the editor knows to <paramref name="results"/>.</summary>
        public void CopyNodeBounds(List<Rect> results)
        {
            foreach (var r in _recByItem.Values)
            {
                results.Add(_graph.GetNodeBounds(r.Id).ToRect());
            }
        }

        /// <summary>Pans, keeping the zoom, so a world point sits at the center of the editor.</summary>
        public void CenterOnPoint(Point world)
        {
            var vp = _ctl.Viewport;
            _ctl.SetViewport(new Viewport(vp.Zoom, new Vec(ActualWidth / 2 - world.X * vp.Zoom, ActualHeight / 2 - world.Y * vp.Zoom)));
        }

        /// <summary>Pans, keeping the zoom, so a node item sits at the center of the editor. Returns false for an unknown item.</summary>
        public bool CenterOn(object item)
        {
            var b = GetNodeBounds(item);
            if (!b.HasValue)
            {
                return false;
            }
            UpdateLayout();
            var vp = _ctl.Viewport;
            var c = new Vec(b.Value.X + b.Value.Width / 2, b.Value.Y + b.Value.Height / 2);
            _ctl.SetViewport(new Viewport(vp.Zoom, new Vec(ActualWidth / 2 - c.X * vp.Zoom, ActualHeight / 2 - c.Y * vp.Zoom)));
            return true;
        }

        /// <summary>Zooms and pans so a world rectangle fills the editor, within <see cref="MinZoom"/> and <see cref="MaxZoom"/>.</summary>
        public void ZoomTo(Rect world, double padding = 40)
        {
            UpdateLayout();
            if (world.IsEmpty || ActualWidth <= 0 || ActualHeight <= 0)
            {
                return;
            }
            _ctl.SetViewport(Viewport.FitTo(new Box(world.X, world.Y, world.Width, world.Height), ActualWidth, ActualHeight, padding, MinZoom, MaxZoom));
        }

        /// <summary>Zooms and pans so every selected node is visible. Returns false when nothing is selected.</summary>
        public bool FitToSelection(double padding = 40)
        {
            Box? all = null;
            foreach (var id in _ctl.SelectedNodes)
            {
                var b = _graph.GetNodeBounds(id);
                all = all.HasValue ? all.Value.Union(b) : b;
            }
            if (!all.HasValue)
            {
                return false;
            }
            ZoomTo(all.Value.ToRect(), padding);
            return true;
        }

        private EditorHit ToEditorHit(HitResult hit, Point world)
        {
            switch (hit.Kind)
            {
                case EHitKind.Node:
                    return new EditorHit(EHitKind.Node, RecOf(hit.Node)?.Item, null, null, world);
                case EHitKind.Socket:
                    var s = hit.Socket;
                    object? socket = s.Value < _socketItems.Count ? _socketItems[s.Value] : null;
                    return new EditorHit(EHitKind.Socket, RecOf(_graph.GetSocketNode(s))?.Item, socket, null, world);
                case EHitKind.Connection:
                    var c = hit.Connection;
                    return new EditorHit(EHitKind.Connection, null, null, c.Value < _connItems.Count ? _connItems[c.Value] : null, world);
                default:
                    return new EditorHit(EHitKind.None, null, null, null, world);
            }
        }

        private void OnContextRequestedCore(Vec screen, HitResult hit)
        {
            var sp = screen.ToPoint();
            var eh = ToEditorHit(hit, ScreenToWorld(sp));
            LastContextWorldPoint = eh.World;
            var handler = ContextRequested;
            if (handler != null)
            {
                var args = new ContextRequestedEventArgs(eh, sp);
                handler(this, args);
                if (args.Handled)
                {
                    return;
                }
            }
            var menu = GetContextMenu(eh);
            if (menu == null)
            {
                return;
            }
            menu.DataContext = eh.Node ?? eh.Socket ?? eh.Connection ?? DataContext;
            menu.PlacementTarget = this;
            menu.Placement = PlacementMode.MousePoint;
            menu.IsOpen = true;
        }

        /// <summary>The context menu property that applies to <paramref name="hit"/>, or null when none is set.</summary>
        public ContextMenu? GetContextMenu(EditorHit hit)
        {
            switch (hit.Kind)
            {
                case EHitKind.Node:
                    return NodeContextMenu;
                case EHitKind.Socket:
                    return SocketContextMenu;
                case EHitKind.Connection:
                    return ConnectionContextMenu;
                default:
                    return CanvasContextMenu;
            }
        }
    }
}
