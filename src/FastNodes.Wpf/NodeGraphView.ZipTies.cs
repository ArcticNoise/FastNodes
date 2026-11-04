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
        private bool _tiesMuted;

        // Live drag state: ties carried by the drag (every wire end on a dragged node) with their start positions, and the
        // ties whose waypoints a frame must recompute (any tie sharing a wire with a carried or touched tie).
        private List<(IZipTie Tie, Point Start)>? _tiesCarried;
        private List<IZipTie>? _tiesTouched;
        private NodeId _tiesAnchor;
        private Vec _tiesAnchorStart;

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
            // The tie sits where the stroke crossed the wires, not at the stroke's midpoint: a stroke drawn from the
            // node's sockets outward put the tie on the sockets and bent every wire back into them.
            var wires = new List<IReadOnlyList<Vec>>(_tieScratch.Count);
            foreach (var id in _tieScratch)
            {
                wires.Add(_graph.GetConnectionPolyline(id));
            }
            Vec center = ZipTieLayout.CenterFor(path, wires) ?? (path[0] + path[path.Count - 1]) * 0.5;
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

        /// <summary>The tie waypoints the view gave a connection item's wire (tests).</summary>
        internal IReadOnlyList<ZipWaypoint>? WaypointsOf(object connectionItem)
            => _connByItem.TryGetValue(connectionItem, out var id) && _graph.Contains(id) ? _graph.GetConnectionWaypoints(id) : null;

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

        // An add appends and coalesces the refresh into the next frame: a layout that creates many ties pays for one
        // refresh, not one per tie over all ties so far. An insert before the end or any other change resyncs from the source.
        private void OnZipTiesCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            if (e.Action != NotifyCollectionChangedAction.Add || e.NewItems == null || e.NewStartingIndex != _ties.Count)
            {
                ResyncTies();
                return;
            }
            foreach (var item in e.NewItems)
            {
                if (item is IZipTie t)
                {
                    _ties.Add(t);
                    Watch(t, true);
                }
            }
            _tieIndex = null;
            _tiesDirty = true;
            Schedule();
        }

        private void ResyncTies()
        {
            foreach (var t in _ties)
            {
                Watch(t, false);
            }
            _ties.Clear();
            _tieIndex = null;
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

        // Coalesced: many property writes in one frame cost one refresh.
        private void OnTieChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (!_tiesMuted)
            {
                _tiesDirty = true;
                Schedule();
            }
        }

        private void OnTieConnectionsChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            _tieIndex = null;
            _tiesDirty = true;
            Schedule();
        }

        /// <summary>Recomputes the waypoints of every tied wire. Cost is linear in tied wires; untied wires are not touched.</summary>
        private void RefreshZipTies()
        {
            if (_ties.Count == 0 && _tied.Count == 0)
            {
                return;
            }
            var via = TieWaypoints(_ties);
            // Only the tiles under the tied wires, before and after, redraw. A full redraw re-rasterized every tile in one
            // frame: 8 strokes on 10k nodes / 100k wires held the first frame after them for 3.9 s.
            bool local = !(_drag.Active && !_dragHeld) && CanRefreshTilesLocally();
            List<ConnectionId>? touched = null;
            if (local)
            {
                touched = new List<ConnectionId>(_tied.Count + via.Count);
                foreach (var c in _tied)
                {
                    if (_graph.Contains(c))
                    {
                        touched.Add(c);
                    }
                }
                foreach (var c in via.Keys)
                {
                    if (!_tied.Contains(c))
                    {
                        touched.Add(c);
                    }
                }
                StaleCellsUnder(touched);
            }
            foreach (var old in _tied)
            {
                if (!via.ContainsKey(old) && _graph.Contains(old))
                {
                    _graph.SetConnectionWaypoints(old, null);
                }
            }
            _tied.Clear();
            ApplyTieWaypoints(via);
            _tied.UnionWith(via.Keys);
            if (touched != null)
            {
                StaleCellsUnder(touched);
                _drawnConnVersion = _graph.ConnectionVersion; // the stale tiles cover the whole change
                _tileWork = true;
                Schedule();
            }
            else
            {
                MarkAllConnectionsDirty();
            }
            InvalidateOverlay();
        }

        private Dictionary<ConnectionId, List<ZipWaypoint>> TieWaypoints(List<IZipTie> ties)
        {
            var via = new Dictionary<ConnectionId, List<ZipWaypoint>>();
            var ids = new List<ConnectionId>();
            var ends = new List<(Vec, Vec)>();
            foreach (var t in ties)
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
            return via;
        }

        private void ApplyTieWaypoints(Dictionary<ConnectionId, List<ZipWaypoint>> via)
        {
            foreach (var pair in via)
            {
                if (pair.Value.Count > 1)
                {
                    ZipTieLayout.SortAlong(_graph.GetSocketPosition(_graph.GetSource(pair.Key)), _graph.GetSocketPosition(_graph.GetTarget(pair.Key)), pair.Value);
                }
                _graph.SetConnectionWaypoints(pair.Key, pair.Value);
            }
        }

        private void InvalidateOverlay()
        {
            _overlayDirty = true;
            Schedule();
        }

        /// <summary>
        /// At drag start: finds the ties the drag affects, by walking only the wires of the dragged nodes. A tie is carried
        /// (moves with the nodes) when every wire it holds ends on dragged nodes at both sides; otherwise its wires are
        /// only re-planned each frame. Cost per frame is linear in the wires of affected ties, not in all ties.
        /// </summary>
        private void BeginTieDrag(IReadOnlyList<NodeId> nodes, IReadOnlyList<Vec> from)
        {
            _tiesCarried = null;
            _tiesTouched = null;
            if (_ties.Count == 0 || nodes.Count == 0)
            {
                return;
            }
            var index = TieIndex();
            var moved = new HashSet<NodeId>(nodes);
            var conns = new HashSet<ConnectionId>();
            _graph.ConnectionsOfNodes(nodes, conns);
            var affected = new HashSet<IZipTie>();
            foreach (var c in conns)
            {
                var item = ConnItem(c);
                if (item != null && index.TryGetValue(item, out var holders))
                {
                    affected.UnionWith(holders);
                }
            }
            if (affected.Count == 0)
            {
                return;
            }
            var carried = new List<(IZipTie, Point)>();
            var touched = new HashSet<IZipTie>(affected);
            foreach (var t in affected)
            {
                bool all = true;
                foreach (var item in t.Connections)
                {
                    if (item == null || !_connByItem.TryGetValue(item, out var id))
                    {
                        continue;
                    }
                    if (!moved.Contains(_graph.GetSocketNode(_graph.GetSource(id))) || !moved.Contains(_graph.GetSocketNode(_graph.GetTarget(id))))
                    {
                        all = false;
                    }
                    // a wire held by several ties gets its waypoints from all of them
                    if (index.TryGetValue(item, out var others))
                    {
                        touched.UnionWith(others);
                    }
                }
                if (all)
                {
                    carried.Add((t, t.Position));
                }
            }
            _tiesCarried = carried;
            _tiesTouched = new List<IZipTie>(touched);
            _tiesAnchor = nodes[0];
            _tiesAnchorStart = from[0];
        }

        /// <summary>Each drag frame: carried ties take the drag delta; affected wires are re-planned. No full refresh.</summary>
        private void UpdateTieDrag()
        {
            if (_tiesTouched == null || !_graph.Contains(_tiesAnchor))
            {
                return;
            }
            Vec delta = _graph.GetNodeBounds(_tiesAnchor).Location - _tiesAnchorStart;
            _tiesMuted = true;
            try
            {
                foreach (var (t, start) in _tiesCarried!)
                {
                    t.Position = new Point(start.X + delta.X, start.Y + delta.Y);
                }
            }
            finally
            {
                _tiesMuted = false;
            }
            ApplyTieWaypoints(TieWaypoints(_tiesTouched));
            InvalidateOverlay();
        }

        /// <summary>Drag end: a cancelled drag puts carried ties back; either way one full refresh settles the static layer.</summary>
        private void EndTieDrag(bool cancelled)
        {
            if (_tiesTouched == null)
            {
                return;
            }
            if (cancelled)
            {
                foreach (var (t, start) in _tiesCarried!)
                {
                    t.Position = start;
                }
            }
            _tiesCarried = null;
            _tiesTouched = null;
            RefreshZipTies();
        }

        // A wire removed from ConnectionsSource leaves every tie holding it, in the same call (so inside whatever undo
        // batch removed it). A tie left with fewer than two wires is removed through RemoveZipTieCommand; without that
        // command, or when the tie's list is read-only, the tie keeps the item and simply stops drawing it.
        // Reset is not pruned: a reload or level switch swaps the whole set and the ties come with it.
        private void PruneTies(System.Collections.IList removed)
        {
            if (_ties.Count == 0 || removed.Count == 0)
            {
                return;
            }
            var index = TieIndex();
            List<IZipTie>? hit = null;
            foreach (var item in removed)
            {
                if (item != null && index.TryGetValue(item, out var list))
                {
                    hit ??= new List<IZipTie>();
                    foreach (var t in list)
                    {
                        if (!hit.Contains(t))
                        {
                            hit.Add(t);
                        }
                    }
                }
            }
            if (hit == null)
            {
                return;
            }
            var gone = new HashSet<object>();
            foreach (var item in removed)
            {
                if (item != null)
                {
                    gone.Add(item);
                }
            }
            var remove = RemoveZipTieCommand;
            foreach (var t in hit)
            {
                int left = 0;
                foreach (var c in t.Connections)
                {
                    if (c != null && !gone.Contains(c))
                    {
                        left++;
                    }
                }
                if (left < 2 && remove != null && remove.CanExecute(t))
                {
                    remove.Execute(t);
                    continue;
                }
                var wires = t.Connections;
                if (wires.IsReadOnly || wires.IsFixedSize)
                {
                    continue;
                }
                for (int i = wires.Count - 1; i >= 0; i--)
                {
                    if (wires[i] != null && gone.Contains(wires[i]!))
                    {
                        wires.RemoveAt(i);
                    }
                }
            }
            _tieIndex = null;
        }

        // Connection item -> ties holding it. Rebuilt lazily after the tie set or a tie's wires change.
        private Dictionary<object, List<IZipTie>>? _tieIndex;

        private Dictionary<object, List<IZipTie>> TieIndex()
        {
            if (_tieIndex != null)
            {
                return _tieIndex;
            }
            var index = new Dictionary<object, List<IZipTie>>();
            foreach (var t in _ties)
            {
                foreach (var item in t.Connections)
                {
                    if (item == null)
                    {
                        continue;
                    }
                    if (!index.TryGetValue(item, out var list))
                    {
                        index[item] = list = new List<IZipTie>(1);
                    }
                    if (!list.Contains(t))
                    {
                        list.Add(t);
                    }
                }
            }
            return _tieIndex = index;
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
