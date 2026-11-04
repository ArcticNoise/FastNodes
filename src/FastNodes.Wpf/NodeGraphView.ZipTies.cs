using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using FastNodes.Core;

namespace FastNodes
{
    public partial class NodeGraphView
    {
        private const double TieSnapDegrees = 15;
        private readonly List<IZipTie> _ties = new List<IZipTie>();
        private readonly HashSet<ConnectionId> _tied = new HashSet<ConnectionId>();
        private readonly List<ConnectionId> _tieScratch = new List<ConnectionId>();
        private INotifyCollectionChanged? _tiesObserved;
        private List<Vec>? _tieStroke;
        private IZipTie? _tieDrag;
        private Vector _tieGrab;
        private double _tieGrabAngle, _tieStartAngle;
        private IEditorUndoSink? _tieBatchSink;
        private bool _tiesDirty;

        public static readonly DependencyProperty ZipTiesSourceProperty = DependencyProperty.Register(
            nameof(ZipTiesSource), typeof(IEnumerable), typeof(NodeGraphView), new PropertyMetadata(null, (d, e) => ((NodeGraphView)d).OnZipTiesSourceChanged()));

        /// <summary>The zip ties, items implementing <see cref="IZipTie"/>. Observable collections update live.</summary>
        public IEnumerable? ZipTiesSource
        {
            get => (IEnumerable?)GetValue(ZipTiesSourceProperty);
            set => SetValue(ZipTiesSourceProperty, value);
        }

        public static readonly DependencyProperty CreateZipTieCommandProperty = DependencyProperty.Register(
            nameof(CreateZipTieCommand), typeof(ICommand), typeof(NodeGraphView), new PropertyMetadata(null));

        /// <summary>Runs with a <see cref="ZipTieRequest"/> when Z+left drag crosses wires. Null turns tying off.</summary>
        public ICommand? CreateZipTieCommand
        {
            get => (ICommand?)GetValue(CreateZipTieCommandProperty);
            set => SetValue(CreateZipTieCommandProperty, value);
        }

        public static readonly DependencyProperty RemoveZipTieCommandProperty = DependencyProperty.Register(
            nameof(RemoveZipTieCommand), typeof(ICommand), typeof(NodeGraphView), new PropertyMetadata(null));

        /// <summary>Runs with the <see cref="IZipTie"/> when it is double-clicked or a Z-drag crosses it.</summary>
        public ICommand? RemoveZipTieCommand
        {
            get => (ICommand?)GetValue(RemoveZipTieCommandProperty);
            set => SetValue(RemoveZipTieCommandProperty, value);
        }

        public static readonly DependencyProperty ZipTieSpacingProperty = DependencyProperty.Register(
            nameof(ZipTieSpacing), typeof(double), typeof(NodeGraphView), new PropertyMetadata(8.0, (d, e) => ((NodeGraphView)d).RefreshZipTies()));

        /// <summary>World distance between neighbouring wires in a tie. Default 8.</summary>
        public double ZipTieSpacing
        {
            get => (double)GetValue(ZipTieSpacingProperty);
            set => SetValue(ZipTieSpacingProperty, value);
        }

        public static readonly DependencyProperty ZipTieBrushProperty = DependencyProperty.Register(
            nameof(ZipTieBrush), typeof(Brush), typeof(NodeGraphView), new PropertyMetadata(Brushes.Gold, (d, e) => ((NodeGraphView)d).InvalidateOverlay()));

        /// <summary>Fill of the drawn ties and of the Z-drag line. Default gold; null hides them (they still work).</summary>
        public Brush? ZipTieBrush
        {
            get => (Brush?)GetValue(ZipTieBrushProperty);
            set => SetValue(ZipTieBrushProperty, value);
        }

        /// <summary>The tie under a world point, or null.</summary>
        public IZipTie? ZipTieAt(Point world)
        {
            double tol = 6 / _ctl.Viewport.Zoom + 3;
            for (int i = _ties.Count - 1; i >= 0; i--)
            {
                var (a, b) = TieSegment(_ties[i]);
                if (ZipTieLayout.SegmentDistanceSquared(world.ToVec(), a, b) <= tol * tol)
                {
                    return _ties[i];
                }
            }
            return null;
        }

        /// <summary>
        /// What a Z-drag along <paramref name="worldPath"/> does: removes the ties it crosses, or else ties the wires it
        /// crosses. Returns the number of ties removed or wires tied.
        /// </summary>
        public int ZipTieStroke(IReadOnlyList<Point> worldPath)
        {
            var path = new List<Vec>(worldPath.Count);
            foreach (var p in worldPath)
            {
                path.Add(p.ToVec());
            }
            return ApplyTieStroke(path);
        }

        private int ApplyTieStroke(List<Vec> path)
        {
            if (path.Count < 2)
            {
                return 0;
            }
            var crossedTies = new List<IZipTie>();
            foreach (var t in _ties)
            {
                var (a, b) = TieSegment(t);
                if (ZipTieLayout.Crosses(a, b, path))
                {
                    crossedTies.Add(t);
                }
            }
            if (crossedTies.Count > 0)
            {
                var remove = RemoveZipTieCommand;
                return remove == null ? 0 : InGesture(UndoBatch.RemoveZipTie, () => RunRemove(remove, crossedTies));
            }
            var create = CreateZipTieCommand;
            if (create == null)
            {
                return 0;
            }
            _tieScratch.Clear();
            _graph.ConnectionsCrossing(path, _tieScratch);
            _tieScratch.Sort((x, y) => x.Value.CompareTo(y.Value));
            var items = new List<object>();
            var ends = new List<(Vec, Vec)>();
            foreach (var id in _tieScratch)
            {
                int c = id.Value;
                var item = c < _connItems.Count ? _connItems[c] : null;
                if (item != null)
                {
                    items.Add(item);
                    ends.Add((_graph.GetSocketPosition(_graph.GetSource(id)), _graph.GetSocketPosition(_graph.GetTarget(id))));
                }
            }
            if (items.Count == 0)
            {
                return 0;
            }
            Vec center = (path[0] + path[path.Count - 1]) * 0.5;
            var req = new ZipTieRequest(items, center.ToPoint(), ZipTieLayout.AngleFor(ends, TieSnapDegrees));
            if (!create.CanExecute(req))
            {
                return 0;
            }
            return InGesture(UndoBatch.AddZipTie, () =>
            {
                EnsureBatch();
                create.Execute(req);
                return items.Count;
            });
        }

        private int RunRemove(ICommand remove, List<IZipTie> ties)
        {
            int n = 0;
            foreach (var t in ties)
            {
                if (remove.CanExecute(t))
                {
                    EnsureBatch();
                    remove.Execute(t);
                    n++;
                }
            }
            return n;
        }

        private (Vec A, Vec B) TieSegment(IZipTie t)
        {
            int n = 0;
            foreach (var item in t.Connections)
            {
                if (item != null && _connByItem.ContainsKey(item))
                {
                    n++;
                }
            }
            return ZipTieLayout.Segment(t.Position.ToVec(), t.Angle, n, ZipTieSpacing);
        }

        // ---- source tracking ----

        private void OnZipTiesSourceChanged()
        {
            if (_tiesObserved != null)
            {
                _tiesObserved.CollectionChanged -= OnZipTiesCollectionChanged;
            }
            _tiesObserved = ZipTiesSource as INotifyCollectionChanged;
            if (_tiesObserved != null)
            {
                _tiesObserved.CollectionChanged += OnZipTiesCollectionChanged;
            }
            ResyncTies();
        }

        private void OnZipTiesCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => ResyncTies();

        private void ResyncTies()
        {
            foreach (var t in _ties)
            {
                Watch(t, false);
            }
            _ties.Clear();
            var source = ZipTiesSource;
            if (source != null)
            {
                foreach (var item in source)
                {
                    if (item is IZipTie t)
                    {
                        _ties.Add(t);
                        Watch(t, true);
                    }
                }
            }
            RefreshZipTies();
        }

        private void Watch(IZipTie t, bool on)
        {
            if (t is INotifyPropertyChanged pc)
            {
                pc.PropertyChanged -= OnTieChanged;
                if (on)
                {
                    pc.PropertyChanged += OnTieChanged;
                }
            }
            if (t.Connections is INotifyCollectionChanged cc)
            {
                cc.CollectionChanged -= OnTieConnectionsChanged;
                if (on)
                {
                    cc.CollectionChanged += OnTieConnectionsChanged;
                }
            }
        }

        private void OnTieChanged(object? sender, PropertyChangedEventArgs e) => RefreshZipTies();

        private void OnTieConnectionsChanged(object? sender, NotifyCollectionChangedEventArgs e) => RefreshZipTies();

        /// <summary>Recomputes the waypoints of every tied wire. Cost is linear in tied wires; untied wires are not touched.</summary>
        private void RefreshZipTies()
        {
            if (_ties.Count == 0 && _tied.Count == 0)
            {
                return;
            }
            var via = new Dictionary<ConnectionId, List<ZipWaypoint>>();
            var ids = new List<ConnectionId>();
            var ends = new List<(Vec, Vec)>();
            foreach (var t in _ties)
            {
                ids.Clear();
                ends.Clear();
                foreach (var item in t.Connections)
                {
                    if (item != null && _connByItem.TryGetValue(item, out var id) && _graph.Contains(id))
                    {
                        ids.Add(id);
                        ends.Add((_graph.GetSocketPosition(_graph.GetSource(id)), _graph.GetSocketPosition(_graph.GetTarget(id))));
                    }
                }
                var w = ZipTieLayout.Plan(t.Position.ToVec(), t.Angle, ends, ZipTieSpacing);
                for (int i = 0; i < ids.Count; i++)
                {
                    if (!via.TryGetValue(ids[i], out var list))
                    {
                        via[ids[i]] = list = new List<ZipWaypoint>(1);
                    }
                    list.Add(w[i]);
                }
            }
            foreach (var old in _tied)
            {
                if (!via.ContainsKey(old) && _graph.Contains(old))
                {
                    _graph.SetConnectionWaypoints(old, null);
                }
            }
            _tied.Clear();
            foreach (var pair in via)
            {
                if (pair.Value.Count > 1)
                {
                    ZipTieLayout.SortAlong(_graph.GetSocketPosition(_graph.GetSource(pair.Key)), _graph.GetSocketPosition(_graph.GetTarget(pair.Key)), pair.Value);
                }
                _graph.SetConnectionWaypoints(pair.Key, pair.Value);
                _tied.Add(pair.Key);
            }
            MarkAllConnectionsDirty();
            InvalidateOverlay();
        }

        private void InvalidateOverlay()
        {
            _overlayDirty = true;
            Schedule();
        }

        /// <summary>After a node drag: ties whose wires all end on moved nodes move with them, inside the Move batch.</summary>
        private void MoveTiesWithNodes(IReadOnlyList<NodeId> nodes, IReadOnlyList<Vec> from)
        {
            if (_ties.Count == 0 || nodes.Count == 0)
            {
                return;
            }
            Vec delta = _graph.GetNodeBounds(nodes[0]).Location - from[0];
            if (delta.LengthSquared == 0)
            {
                return;
            }
            var moved = new HashSet<NodeId>(nodes);
            foreach (var t in new List<IZipTie>(_ties))
            {
                bool any = false, all = true;
                foreach (var item in t.Connections)
                {
                    if (item == null || !_connByItem.TryGetValue(item, out var id))
                    {
                        continue;
                    }
                    any = true;
                    if (!moved.Contains(_graph.GetSocketNode(_graph.GetSource(id))) || !moved.Contains(_graph.GetSocketNode(_graph.GetTarget(id))))
                    {
                        all = false;
                        break;
                    }
                }
                if (any && all)
                {
                    t.Position = new Point(t.Position.X + delta.X, t.Position.Y + delta.Y);
                }
            }
        }

        // ---- gestures ----

        /// <summary>Z+left drag strokes, tie double-click and tie drag. True when the press was taken.</summary>
        private bool TryPressZipTie(Point screen, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left || _activeButton.HasValue || _tieStroke != null || _tieDrag != null)
            {
                return false;
            }
            Point world = _ctl.Viewport.ScreenToWorld(screen.ToVec()).ToPoint();
            if (Keyboard.IsKeyDown(Key.Z) && (CreateZipTieCommand != null || RemoveZipTieCommand != null)
                && _graph.HitTest(world.ToVec(), _ctl.Options.HitTolerance / _ctl.Viewport.Zoom).Kind is EHitKind.None or EHitKind.Connection)
            {
                _tieStroke = new List<Vec> { world.ToVec() };
                ((IInteractionHost)this).OnCutPathChanged(_tieStroke);
                CaptureMouse();
                return true;
            }
            var tie = ZipTieAt(world);
            if (tie == null)
            {
                return false;
            }
            if (e.ClickCount == 2)
            {
                var remove = RemoveZipTieCommand;
                if (remove != null)
                {
                    InGesture(UndoBatch.RemoveZipTie, () => RunRemove(remove, new List<IZipTie> { tie }));
                }
                return true;
            }
            _tieDrag = tie;
            _tieGrab = tie.Position - world;
            _tieStartAngle = tie.Angle;
            _tieGrabAngle = AngleTo(tie.Position, world);
            CaptureMouse();
            return true;
        }

        private static double AngleTo(Point center, Point p) => Math.Atan2(p.Y - center.Y, p.X - center.X) * 180 / Math.PI;

        private bool TryMoveZipTie(Point screen)
        {
            Point world = _ctl.Viewport.ScreenToWorld(screen.ToVec()).ToPoint();
            if (_tieStroke != null)
            {
                double step = _ctl.Options.DragThreshold / _ctl.Viewport.Zoom;
                if ((world.ToVec() - _tieStroke[_tieStroke.Count - 1]).LengthSquared >= step * step)
                {
                    _tieStroke.Add(world.ToVec());
                    ((IInteractionHost)this).OnCutPathChanged(_tieStroke);
                }
                return true;
            }
            if (_tieDrag == null)
            {
                return false;
            }
            if (_tieBatchSink == null && ActiveUndoSink is { } sink)
            {
                _tieBatchSink = sink;
                sink.BeginBatch(UndoBatch.MoveZipTie);
            }
            if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0)
            {
                _tieDrag.Angle = ZipTieLayout.Snap(_tieStartAngle + AngleTo(_tieDrag.Position, world) - _tieGrabAngle, TieSnapDegrees);
            }
            else
            {
                _tieDrag.Position = world + _tieGrab;
            }
            return true;
        }

        private bool TryReleaseZipTie(Point screen)
        {
            if (_tieStroke == null && _tieDrag == null)
            {
                return false;
            }
            TryMoveZipTie(screen);
            var stroke = _tieStroke;
            _tieStroke = null;
            _tieDrag = null;
            if (stroke != null)
            {
                ((IInteractionHost)this).OnCutPathChanged(null);
                ApplyTieStroke(stroke);
            }
            var open = _tieBatchSink;
            _tieBatchSink = null;
            open?.EndBatch();
            if (IsMouseCaptured)
            {
                ReleaseMouseCapture();
            }
            return true;
        }

        private void RenderZipTies(DrawingContext dc)
        {
            var brush = ZipTieBrush;
            if (brush == null || _ties.Count == 0)
            {
                return;
            }
            var pen = new Pen(brush, 5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            pen.Freeze();
            foreach (var t in _ties)
            {
                var (a, b) = TieSegment(t);
                dc.DrawLine(pen, a.ToPoint(), b.ToPoint());
            }
        }
    }
}
