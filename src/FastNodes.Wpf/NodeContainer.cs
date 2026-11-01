using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using FastNodes.Core;

namespace FastNodes
{
    /// <summary>
    /// Container generated for each node item. Bind <see cref="Location"/> and <see cref="IsSelected"/> to your
    /// view model through <see cref="ItemsControl.ItemContainerStyle"/>. Visual states: <c>Selected</c> and
    /// <c>Unselected</c> in the <c>SelectionStates</c> group, <c>Dragging</c> and <c>Idle</c> in <c>DragStates</c>.
    /// </summary>
    [TemplateVisualState(GroupName = "SelectionStates", Name = "Selected")]
    [TemplateVisualState(GroupName = "SelectionStates", Name = "Unselected")]
    [TemplateVisualState(GroupName = "DragStates", Name = "Dragging")]
    [TemplateVisualState(GroupName = "DragStates", Name = "Idle")]
    public class NodeContainer : ContentControl
    {
        static NodeContainer()
        {
            DefaultStyleKeyProperty.OverrideMetadata(typeof(NodeContainer), new FrameworkPropertyMetadata(typeof(NodeContainer)));
        }

        public static readonly DependencyProperty LocationProperty = DependencyProperty.Register(
            nameof(Location), typeof(Point), typeof(NodeContainer),
            new FrameworkPropertyMetadata(default(Point),
                FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
                (d, e) => ((NodeContainer)d).OnLocationChanged()));

        /// <summary>Top-left corner in world coordinates.</summary>
        public Point Location
        {
            get => (Point)GetValue(LocationProperty);
            set => SetValue(LocationProperty, value);
        }

        public static readonly DependencyProperty IsSelectedProperty = DependencyProperty.Register(
            nameof(IsSelected), typeof(bool), typeof(NodeContainer),
            new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
                (d, e) => ((NodeContainer)d).OnIsSelectedChanged()));

        public bool IsSelected
        {
            get => (bool)GetValue(IsSelectedProperty);
            set => SetValue(IsSelectedProperty, value);
        }

        private static readonly DependencyPropertyKey IsDraggingKey = DependencyProperty.RegisterReadOnly(
            nameof(IsDragging), typeof(bool), typeof(NodeContainer),
            new PropertyMetadata(false, (d, e) => ((NodeContainer)d).UpdateStates(true)));

        public static readonly DependencyProperty IsDraggingProperty = IsDraggingKey.DependencyProperty;

        /// <summary>True while this node is being dragged. Use it in triggers, for example to lift the node with a shadow.</summary>
        public bool IsDragging
        {
            get => (bool)GetValue(IsDraggingProperty);
            internal set => SetValue(IsDraggingKey, value);
        }

        internal NodeGraphView? Editor;
        internal NodeId? Id;
        internal object? Item;
        internal readonly List<Socket> Sockets = new List<Socket>();

        /// <summary>The cache the editor last put on <see cref="UIElement.CacheMode"/>. Any other non-null value is the app's and is left alone.</summary>
        internal System.Windows.Media.CacheMode? EditorCache;

        /// <summary>The editor frame in which this container first got a size, or -1. Its bitmap cache waits until it was drawn once.</summary>
        internal long SizedFrame = -1;

        /// <summary>Collapsed by a large load until the editor realizes it in a later frame.</summary>
        internal bool Pending;
        private Size _lastSize;
        private bool _socketsDirty = true;
        private bool _inArrange;

        /// <summary>
        /// Re-measures socket anchor points. The editor already does this when the node resizes or a socket moves inside
        /// its parent; call it after layout changes the editor cannot observe, such as a custom RenderTransform on a socket parent.
        /// </summary>
        public void InvalidateSocketAnchors()
        {
            _socketsDirty = true;
            InvalidateArrange();
        }

        public override void OnApplyTemplate()
        {
            base.OnApplyTemplate();
            UpdateStates(false);
        }

        protected override Size ArrangeOverride(Size arrangeBounds)
        {
            if (Editor != null)
            {
                Editor.Diagnostics.ContainerArranges++;
            }
            _inArrange = true;
            Size size = base.ArrangeOverride(arrangeBounds);
            _inArrange = false;
            if (Editor != null && Id.HasValue)
            {
                if (size != _lastSize)
                {
                    _lastSize = size;
                    _socketsDirty = true;
                    Editor.OnContainerSizeChanged(this, size);
                }
                if (_socketsDirty)
                {
                    _socketsDirty = false;
                    foreach (var s in Sockets)
                    {
                        Editor.UpdateSocketAnchor(this, s);
                    }
                }
            }
            return size;
        }

        internal void OnSocketArranged(Socket socket)
        {
            if (_inArrange)
            {
                _socketsDirty = true;
            }
            else if (Editor != null && Id.HasValue)
            {
                Editor.UpdateSocketAnchor(this, socket);
            }
        }

        internal void AddSocket(Socket socket)
        {
            if (Sockets.Contains(socket))
            {
                return;
            }
            Sockets.Add(socket);
            _socketsDirty = true;
            Editor?.RegisterSocket(this, socket);
        }

        internal void RemoveSocket(Socket socket)
        {
            if (!Sockets.Remove(socket))
            {
                return;
            }
            Editor?.UnregisterSocket(socket);
        }

        private void OnLocationChanged()
        {
            // No AffectsParentArrange: that would re-arrange every node on each move. Arrange only this one.
            var parent = System.Windows.Media.VisualTreeHelper.GetParent(this);
            if (parent is NodeCanvas canvas)
            {
                canvas.Place(this, Editor?.Diagnostics);
            }
            else
            {
                (parent as UIElement)?.InvalidateArrange();
            }
            Editor?.OnContainerLocationChanged(this);
        }

        protected override void OnIsKeyboardFocusWithinChanged(DependencyPropertyChangedEventArgs e)
        {
            base.OnIsKeyboardFocusWithinChanged(e);
            Editor?.OnContainerFocusChanged(this, (bool)e.NewValue);
        }

        private void OnIsSelectedChanged()
        {
            Editor?.OnContainerSelectionChanged(this);
            UpdateStates(true);
        }

        private void UpdateStates(bool animate)
        {
            VisualStateManager.GoToState(this, IsSelected ? "Selected" : "Unselected", animate);
            VisualStateManager.GoToState(this, IsDragging ? "Dragging" : "Idle", animate);
        }
    }
}
