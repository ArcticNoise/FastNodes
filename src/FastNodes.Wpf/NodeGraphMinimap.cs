using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using FastNodes.Core;

namespace FastNodes
{
    /// <summary>
    /// Opt-in overview of a <see cref="NodeGraphView"/>: node boxes, the visible area, and click or drag to pan.
    /// Node boxes are cached and rebuilt lazily, once per render, after nodes are added, removed or dragged; call <see cref="Refresh"/> after
    /// other edits, such as moving nodes from code.
    /// </summary>
    public sealed class NodeGraphMinimap : FrameworkElement
    {
        public static readonly DependencyProperty TargetProperty = DependencyProperty.Register(
            nameof(Target), typeof(NodeGraphView), typeof(NodeGraphMinimap),
            new PropertyMetadata(null, (d, e) => ((NodeGraphMinimap)d).OnTargetChanged((NodeGraphView?)e.OldValue, (NodeGraphView?)e.NewValue)));

        public NodeGraphView? Target
        {
            get => (NodeGraphView?)GetValue(TargetProperty);
            set => SetValue(TargetProperty, value);
        }

        public static readonly DependencyProperty NodeBrushProperty = DependencyProperty.Register(
            nameof(NodeBrush), typeof(Brush), typeof(NodeGraphMinimap),
            new FrameworkPropertyMetadata(Brushes.SlateGray, FrameworkPropertyMetadataOptions.AffectsRender, (d, _) => ((NodeGraphMinimap)d).Refresh()));

        public Brush NodeBrush
        {
            get => (Brush)GetValue(NodeBrushProperty);
            set => SetValue(NodeBrushProperty, value);
        }

        public static readonly DependencyProperty BackgroundProperty = DependencyProperty.Register(
            nameof(Background), typeof(Brush), typeof(NodeGraphMinimap),
            new FrameworkPropertyMetadata(new SolidColorBrush(Color.FromArgb(0xC0, 0x16, 0x18, 0x1C)), FrameworkPropertyMetadataOptions.AffectsRender));

        public Brush? Background
        {
            get => (Brush?)GetValue(BackgroundProperty);
            set => SetValue(BackgroundProperty, value);
        }

        public static readonly DependencyProperty ViewportPenProperty = DependencyProperty.Register(
            nameof(ViewportPen), typeof(Pen), typeof(NodeGraphMinimap),
            new FrameworkPropertyMetadata(new Pen(Brushes.Orange, 1.5), FrameworkPropertyMetadataOptions.AffectsRender));

        public Pen? ViewportPen
        {
            get => (Pen?)GetValue(ViewportPenProperty);
            set => SetValue(ViewportPenProperty, value);
        }

        private readonly List<Rect> _scratch = new List<Rect>();
        private DrawingGroup? _nodes;
        private Rect _world = Rect.Empty;
        private int _nodeCount = -1;

        /// <summary>How many times the node boxes were rebuilt.</summary>
        public int Rebuilds { get; private set; }

        /// <summary>World area mapped onto the minimap, or empty when the target has no nodes.</summary>
        public Rect WorldArea
        {
            get
            {
                EnsureNodes();
                return _world;
            }
        }

        /// <summary>Drops the cached node boxes so the next render rebuilds them.</summary>
        public void Refresh()
        {
            _nodes = null;
            InvalidateVisual();
        }

        /// <summary>Maps a minimap point to a world point, or null when nothing is mapped.</summary>
        public Point? MinimapToWorld(Point p)
        {
            EnsureNodes();
            if (!(GetMap() is MinimapMap map))
            {
                return null;
            }
            var w = map.ToWorld(new Vec(p.X, p.Y));
            return new Point(w.X, w.Y);
        }

        private void OnTargetChanged(NodeGraphView? oldView, NodeGraphView? newView)
        {
            if (oldView != null)
            {
                oldView.ViewportChanged -= OnViewportChanged;
                oldView.NodesMoved -= OnNodesMoved;
                oldView.GraphNodesChanged -= OnGraphNodesChanged;
            }
            if (newView != null)
            {
                newView.ViewportChanged += OnViewportChanged;
                newView.NodesMoved += OnNodesMoved;
                newView.GraphNodesChanged += OnGraphNodesChanged;
            }
            Refresh();
        }

        private void OnViewportChanged(object? sender, EventArgs e)
        {
            if (Target != null && Target.NodeCount != _nodeCount)
            {
                _nodes = null;
            }
            InvalidateVisual();
        }

        private void OnNodesMoved(object? sender, NodeDragEventArgs e) => Refresh();

        // Follows the graph, not the item events: a new ItemsSource reaches the graph a frame after NodeAdded, and a
        // templated node (a subgraph, say) joins with a zero size and gets its real one once its container is measured.
        // Only drops the cache, so a burst still rebuilds once, at the next render.
        private void OnGraphNodesChanged(object? sender, EventArgs e) => Refresh();

        private void EnsureNodes()
        {
            var view = Target;
            if (_nodes != null || view == null)
            {
                return;
            }
            Rebuilds++;
            _nodeCount = view.NodeCount;
            _scratch.Clear();
            view.CopyNodeBounds(_scratch);
            _world = Rect.Empty;
            var geo = new StreamGeometry();
            using (var ctx = geo.Open())
            {
                foreach (var r in _scratch)
                {
                    _world.Union(r);
                    ctx.BeginFigure(r.TopLeft, true, true);
                    ctx.LineTo(r.TopRight, false, false);
                    ctx.LineTo(r.BottomRight, false, false);
                    ctx.LineTo(r.BottomLeft, false, false);
                }
            }
            geo.Freeze();
            _nodes = new DrawingGroup();
            _nodes.Children.Add(new GeometryDrawing(NodeBrush, null, geo));
            _nodes.Freeze();
        }

        // The extent joins the nodes with the visible viewport: zoomed far out, the viewport is far larger than the graph
        // and a nodes-only extent pushed its frame off the minimap. Half the frame's stroke is kept free at the edges.
        private MinimapMap? GetMap()
        {
            var view = Target;
            if (view == null)
            {
                return null;
            }
            Box? nodes = _world.IsEmpty ? (Box?)null : new Box(_world.X, _world.Y, _world.Width, _world.Height);
            var v = view.VisibleWorld;
            Box? viewport = v.IsEmpty ? (Box?)null : new Box(v.X, v.Y, v.Width, v.Height);
            double inset = (ViewportPen?.Thickness ?? 0) / 2;
            return MinimapMap.Fit(nodes, viewport, ActualWidth, ActualHeight, inset);
        }

        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawRectangle(Background, null, new Rect(0, 0, ActualWidth, ActualHeight));
            EnsureNodes();
            var view = Target;
            if (view == null || _nodes == null || !(GetMap() is MinimapMap map))
            {
                return;
            }
            var m = new Matrix(map.Scale, 0, 0, map.Scale, map.Offset.X - map.Extent.X * map.Scale, map.Offset.Y - map.Extent.Y * map.Scale);
            dc.PushClip(new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight)));
            dc.PushTransform(new MatrixTransform(m));
            dc.DrawDrawing(_nodes);
            dc.Pop();
            var v = view.VisibleWorld;
            if (!v.IsEmpty)
            {
                v.Transform(m);
                dc.DrawRectangle(null, ViewportPen, v);
            }
            dc.Pop();
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            if (PanTo(e.GetPosition(this)))
            {
                CaptureMouse();
                e.Handled = true;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (IsMouseCaptured)
            {
                PanTo(e.GetPosition(this));
            }
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            if (IsMouseCaptured)
            {
                ReleaseMouseCapture();
                e.Handled = true;
            }
        }

        /// <summary>Centers the target on the world point under a minimap point. Returns false when nothing is mapped.</summary>
        public bool PanTo(Point minimap)
        {
            var w = MinimapToWorld(minimap);
            if (!w.HasValue || Target == null)
            {
                return false;
            }
            Target.CenterOnPoint(w.Value);
            return true;
        }
    }
}
