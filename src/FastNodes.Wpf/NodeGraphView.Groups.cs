using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using FastNodes.Core;

namespace FastNodes
{
    public partial class NodeGraphView
    {
        private DrawingLayer? _groupLayer;
        private object? _groupDrag;
        private Vector _groupOffset;

        public static readonly DependencyProperty GroupsSourceProperty = DependencyProperty.Register(
            nameof(GroupsSource), typeof(IEnumerable), typeof(NodeGraphView),
            new PropertyMetadata(null, (d, e) => ((NodeGraphView)d).OnGroupsSourceChanged(e.OldValue as IEnumerable, e.NewValue as IEnumerable)));

        /// <summary>
        /// Group frames drawn below the connections by <see cref="GroupDrawer"/>. Dragging a frame's header drags the nodes
        /// that lie fully inside it, then raises <see cref="GroupMoved"/>. A frame with no nodes inside drags on its own.
        /// </summary>
        public IEnumerable? GroupsSource
        {
            get => (IEnumerable?)GetValue(GroupsSourceProperty);
            set => SetValue(GroupsSourceProperty, value);
        }

        public static readonly DependencyProperty GroupDrawerProperty = DependencyProperty.Register(
            nameof(GroupDrawer), typeof(INodeGroupDrawer), typeof(NodeGraphView),
            new PropertyMetadata(null, (d, e) => ((NodeGraphView)d).InvalidateGroups()));

        public INodeGroupDrawer? GroupDrawer
        {
            get => (INodeGroupDrawer?)GetValue(GroupDrawerProperty);
            set => SetValue(GroupDrawerProperty, value);
        }

        public static readonly DependencyProperty GroupHeaderHeightProperty = DependencyProperty.Register(
            nameof(GroupHeaderHeight), typeof(double), typeof(NodeGraphView), new PropertyMetadata(28.0));

        /// <summary>World height of the band at the top of a frame that starts a group drag.</summary>
        public double GroupHeaderHeight
        {
            get => (double)GetValue(GroupHeaderHeightProperty);
            set => SetValue(GroupHeaderHeightProperty, value);
        }

        /// <summary>A group drag dropped; the view model moves the group's bounds.</summary>
        public event EventHandler<GroupMovedEventArgs>? GroupMoved;

        /// <summary>Redraws every frame, for example after a group's bounds or look changed.</summary>
        public void InvalidateGroups()
        {
            var drawer = GroupDrawer;
            if (drawer == null && _groupLayer == null)
            {
                return;
            }
            if (_groupLayer == null)
            {
                if (_world is not Panel panel)
                {
                    return;
                }
                _groupLayer = new DrawingLayer(1);
                panel.Children.Insert(0, _groupLayer);
            }
            using (var dc = _groupLayer[0].RenderOpen())
            {
                if (drawer == null || GroupsSource == null)
                {
                    return;
                }
                foreach (var g in GroupsSource)
                {
                    if (g == null)
                    {
                        continue;
                    }
                    var b = drawer.GetBounds(g);
                    if (ReferenceEquals(g, _groupDrag))
                    {
                        b.Offset(_groupOffset);
                    }
                    var d = drawer.Draw(g, b);
                    if (d != null)
                    {
                        dc.DrawDrawing(d);
                    }
                }
            }
            Diagnostics.GroupDraws++;
        }

        /// <summary>The topmost group whose header band contains a world point, or null.</summary>
        public object? GroupHeaderAt(Point world)
        {
            var drawer = GroupDrawer;
            if (drawer == null || GroupsSource == null)
            {
                return null;
            }
            object? found = null;
            double band = GroupHeaderHeight;
            foreach (var g in GroupsSource)
            {
                if (g == null)
                {
                    continue;
                }
                var b = drawer.GetBounds(g);
                if (world.X >= b.Left && world.X <= b.Right && world.Y >= b.Top && world.Y <= b.Top + band)
                {
                    found = g;
                }
            }
            return found;
        }

        /// <summary>Node items lying fully inside a group's bounds.</summary>
        public IReadOnlyList<object> GetGroupNodes(object group) => ItemsOf(GroupNodeIds(group));

        private List<NodeId> GroupNodeIds(object group)
        {
            var ids = new List<NodeId>();
            var drawer = GroupDrawer;
            if (drawer == null)
            {
                return ids;
            }
            var r = drawer.GetBounds(group);
            var box = new Box(r.X, r.Y, r.Width, r.Height);
            _graph.QueryNodes(box, ids);
            ids.RemoveAll(id =>
            {
                var b = _graph.GetNodeBounds(id);
                return b.X < box.X || b.Y < box.Y || b.X + b.Width > box.X + box.Width || b.Y + b.Height > box.Y + box.Height;
            });
            return ids;
        }

        private bool TryPressGroup(Point screen, EPointerButton button)
        {
            if (GroupDrawer == null || button != EPointerButton.Left || _ctl.Mode != EInteractionMode.Idle)
            {
                return false;
            }
            if (_ctl.HitTest(screen.ToVec()).Kind != EHitKind.None)
            {
                return false;
            }
            var group = GroupHeaderAt(ScreenToWorld(screen));
            if (group == null)
            {
                return false;
            }
            var ids = GroupNodeIds(group);
            bool began = ids.Count > 0
                ? _ctl.BeginNodeDrag(ids, screen.ToVec(), button)
                : _ctl.BeginTool(new EmptyFrameTool(this, ScreenToWorld(screen).ToVec()), screen.ToVec());
            if (!began)
            {
                return false;
            }
            _groupDrag = group;
            _groupOffset = default;
            return true;
        }

        private void OnGroupNodesMoved()
        {
            if (_groupDrag == null || _ctl.DragStartPositions.Count == 0 || _ctl.DraggedNodes.Count == 0)
            {
                return;
            }
            var now = _graph.GetNodeBounds(_ctl.DraggedNodes[0]).Location - _ctl.DragStartPositions[0];
            _groupOffset = new Vector(now.X, now.Y);
            InvalidateGroups();
        }

        private void EndGroupDrag(bool cancelled)
        {
            var group = _groupDrag;
            if (group == null)
            {
                return;
            }
            var offset = _groupOffset;
            _groupDrag = null;
            _groupOffset = default;
            if (!cancelled && offset != default(Vector))
            {
                GroupMoved?.Invoke(this, new GroupMovedEventArgs(group, offset));
            }
            InvalidateGroups();
        }

        /// <summary>Moves a frame that holds no nodes: the frame follows the pointer and drops through GroupMoved.</summary>
        private sealed class EmptyFrameTool : IInteractionTool
        {
            private readonly NodeGraphView _view;
            private readonly Vec _start;

            public EmptyFrameTool(NodeGraphView view, Vec start)
            {
                _view = view;
                _start = start;
            }

            public bool TryBegin(HitResult hit, Vec world, EPointerButton button, EInputModifiers modifiers) => false;

            public void Move(Vec world)
            {
                _view._groupOffset = new Vector(world.X - _start.X, world.Y - _start.Y);
                _view.InvalidateGroups();
            }

            public void End(Vec world, bool cancelled)
            {
                if (!cancelled)
                {
                    Move(world);
                }
                _view.EndGroupDrag(cancelled);
            }
        }

        private void OnGroupsSourceChanged(IEnumerable? oldValue, IEnumerable? newValue)
        {
            if (oldValue is INotifyCollectionChanged o)
            {
                o.CollectionChanged -= OnGroupsChanged;
            }
            if (newValue is INotifyCollectionChanged n)
            {
                n.CollectionChanged += OnGroupsChanged;
            }
            InvalidateGroups();
        }

        private void OnGroupsChanged(object? sender, NotifyCollectionChangedEventArgs e) => InvalidateGroups();
    }
}
