using System.Windows;

namespace FastNodes
{
    public partial class NodeGraphView
    {
        /// <summary>
        /// Inherited, so live node templates inside the view can bind to it with
        /// <c>{Binding (fn:NodeGraphView.NodeTheme), RelativeSource={RelativeSource Self}}</c>.
        /// </summary>
        public static readonly DependencyProperty NodeThemeProperty = DependencyProperty.RegisterAttached(
            nameof(NodeTheme), typeof(object), typeof(NodeGraphView),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.Inherits, OnNodeThemeChanged));

        /// <summary>
        /// Any object drawers read through <see cref="NodeDrawContext.Theme"/>, for example a resource dictionary or a
        /// palette class. Setting it redraws every drawn node once and flows to realized containers, whose templates
        /// read it through <see cref="GetNodeTheme"/>; mutate a theme in place and call
        /// <see cref="InvalidateNodeDrawing"/> yourself.
        /// </summary>
        public object? NodeTheme
        {
            get => GetValue(NodeThemeProperty);
            set => SetValue(NodeThemeProperty, value);
        }

        /// <summary>The theme inherited by <paramref name="element"/>, such as a node container or its template.</summary>
        public static object? GetNodeTheme(DependencyObject element) => element.GetValue(NodeThemeProperty);

        /// <summary>Sets the theme on <paramref name="element"/> and everything below it.</summary>
        public static void SetNodeTheme(DependencyObject element, object? value) => element.SetValue(NodeThemeProperty, value);

        private static void OnNodeThemeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is NodeGraphView view)
            {
                view.InvalidateNodeDrawing();
            }
        }

        public static readonly DependencyProperty NodeBadgeDrawerProperty = DependencyProperty.Register(
            nameof(NodeBadgeDrawer), typeof(INodeBadgeDrawer), typeof(NodeGraphView),
            new PropertyMetadata(null, (d, e) => ((NodeGraphView)d).InvalidateNodeBadge()));

        /// <summary>Optional badge layer over drawn nodes; see <see cref="INodeBadgeDrawer"/>.</summary>
        public INodeBadgeDrawer? NodeBadgeDrawer
        {
            get => (INodeBadgeDrawer?)GetValue(NodeBadgeDrawerProperty);
            set => SetValue(NodeBadgeDrawerProperty, value);
        }

        /// <summary>Asks <see cref="NodeBadgeDrawer"/> again for one item's badge, or every item's when null. Redraws no node.</summary>
        public void InvalidateNodeBadge(object? item = null)
        {
            if (item != null)
            {
                if (_recByItem.TryGetValue(item, out var r) && r.Shown)
                {
                    DrawBadge(r);
                }
                return;
            }
            foreach (var r in _recByItem.Values)
            {
                if (r.Shown || r.Badge != null)
                {
                    DrawBadge(r);
                }
            }
        }

        private void DrawBadge(NodeRec r)
        {
            var host = r.Host;
            if (host == null)
            {
                return;
            }
            var drawing = NodeBadgeDrawer?.GetBadge(r.Item);
            if (drawing == null)
            {
                if (r.Badge != null)
                {
                    host.Children.Remove(r.Badge);
                    r.Badge = null;
                }
                return;
            }
            if (r.Badge == null)
            {
                r.Badge = new System.Windows.Media.DrawingVisual();
                host.Children.Add(r.Badge);
            }
            using (var dc = r.Badge.RenderOpen())
            {
                dc.DrawDrawing(drawing);
            }
            Diagnostics.NodeBadgeDraws++;
        }
    }
}
