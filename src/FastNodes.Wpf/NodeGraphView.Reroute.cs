using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using FastNodes.Core;

namespace FastNodes
{
    public partial class NodeGraphView
    {
        public static readonly DependencyProperty InsertRerouteCommandProperty = DependencyProperty.Register(
            nameof(InsertRerouteCommand), typeof(ICommand), typeof(NodeGraphView), new PropertyMetadata(null));

        /// <summary>
        /// Runs with a <see cref="RerouteRequest"/> when a wire is double-clicked or <see cref="InsertReroute"/> is called, in one
        /// <see cref="UndoBatch.InsertReroute"/> batch. Null turns wire double-click off.
        /// </summary>
        public ICommand? InsertRerouteCommand
        {
            get => (ICommand?)GetValue(InsertRerouteCommandProperty);
            set => SetValue(InsertRerouteCommandProperty, value);
        }

        /// <summary>Asks <see cref="InsertRerouteCommand"/> to split <paramref name="connectionItem"/> at <paramref name="worldPoint"/>. False when it did not run.</summary>
        public bool InsertReroute(object connectionItem, Point worldPoint)
        {
            if (connectionItem == null || !_connByItem.TryGetValue(connectionItem, out var id) || !_graph.Contains(id))
            {
                return false;
            }
            return InsertRerouteAt(id, worldPoint);
        }

        private bool InsertRerouteAt(ConnectionId id, Point worldPoint)
        {
            var cmd = InsertRerouteCommand;
            var req = RerouteRequestFor(id, new[] { worldPoint });
            if (cmd == null || req == null || !cmd.CanExecute(req))
            {
                return false;
            }
            return InGesture(UndoBatch.InsertReroute, () =>
            {
                EnsureBatch();
                cmd.Execute(req);
                return true;
            });
        }

        private RerouteRequest? RerouteRequestFor(ConnectionId id, IReadOnlyList<Point> worldPoints)
        {
            var item = id.Value < _connItems.Count ? _connItems[id.Value] : null;
            var s = _graph.GetSource(id);
            var t = _graph.GetTarget(id);
            object? source = s.Value < _socketItems.Count ? _socketItems[s.Value] : null;
            object? target = t.Value < _socketItems.Count ? _socketItems[t.Value] : null;
            if (item == null || source == null || target == null)
            {
                return null;
            }
            return new RerouteRequest(item, source, target, RecOf(_graph.GetSocketNode(s))?.Item, RecOf(_graph.GetSocketNode(t))?.Item, worldPoints);
        }

        /// <summary>A left double-click on a wire inserts a reroute pin there. True when it did.</summary>
        private bool TryInsertRerouteAt(Point screen)
        {
            if (InsertRerouteCommand == null)
            {
                return false;
            }
            var hit = _ctl.HitTest(screen.ToVec());
            if (hit.Kind != EHitKind.Connection)
            {
                return false;
            }
            return InsertRerouteAt(hit.Connection, _ctl.Viewport.ScreenToWorld(screen.ToVec()).ToPoint());
        }

        private bool IsReroute(NodeId id) => RecOf(id)?.Item is IRerouteNode;

        /// <summary>The selected reroute pins, in selection order.</summary>
        internal List<IRerouteNode> SelectedReroutes()
        {
            var list = new List<IRerouteNode>();
            foreach (var id in _ctl.SelectedNodes)
            {
                if (RecOf(id)?.Item is IRerouteNode pin)
                {
                    list.Add(pin);
                }
            }
            return list;
        }

        /// <summary>
        /// Turns the selected reroute pins by <paramref name="steps"/> × 15° (positive = clockwise) in one
        /// <see cref="UndoBatch.RotateReroute"/> batch. False when no pin is selected.
        /// </summary>
        public bool RotateReroutes(int steps) => RotatePins(SelectedReroutes(), steps);

        /// <summary>
        /// Turns <paramref name="pin"/> by <paramref name="steps"/> × 15°; when it is selected, all selected pins turn with it.
        /// </summary>
        public bool RotateReroute(IRerouteNode pin, int steps)
        {
            var selected = SelectedReroutes();
            return RotatePins(selected.Contains(pin) ? selected : new List<IRerouteNode> { pin }, steps);
        }

        private bool RotatePins(List<IRerouteNode> pins, int steps)
        {
            if (pins.Count == 0 || steps == 0)
            {
                return false;
            }
            return InGesture(UndoBatch.RotateReroute, () =>
            {
                EnsureBatch();
                foreach (var pin in pins)
                {
                    pin.Angle = RerouteRotation.Rotate(pin.Angle, steps);
                }
                return true;
            });
        }

        /// <summary>Wheel delta not yet turned into a rotation step (touchpads send fractions of a notch).</summary>
        private int _rotateWheelRemainder;

        /// <summary>
        /// Shift+wheel over a pin turns it (and the other selected pins, when it is selected): one 15° step per wheel notch,
        /// wheel down clockwise. True when the wheel was over a pin, so it does not zoom as well.
        /// </summary>
        private bool TryWheelRotate(Point screen, int delta)
        {
            var hit = _ctl.HitTest(screen.ToVec());
            if (hit.Kind != EHitKind.Node || RecOf(hit.Node)?.Item is not IRerouteNode pin)
            {
                _rotateWheelRemainder = 0;
                return false;
            }
            int steps = RerouteRotation.WheelSteps(ref _rotateWheelRemainder, delta);
            if (steps != 0)
            {
                var pins = System.Linq.Enumerable.Contains(_ctl.SelectedNodes, hit.Node) ? SelectedReroutes() : new List<IRerouteNode> { pin };
                RotatePins(pins, steps);
            }
            return true;
        }

        /// <summary>A pin's wires leave along its rotated edges: output along the angle, input against it.</summary>
        private void ApplyRerouteHeading(SocketId id, object? nodeItem)
        {
            if (nodeItem is not IRerouteNode pin)
            {
                return;
            }
            var h = RerouteRotation.OutputHeading(pin.Angle);
            _graph.SetSocketHeading(id, _graph.GetSocketDirection(id) == ESocketDirection.Input ? new Vec(-h.X, -h.Y) : h);
        }

        /// <summary>
        /// Turns the whole pin container (body chrome, template and sockets) about its centre. The template must not rotate
        /// itself: the container's chrome sits outside it and stayed level when only the template turned.
        /// </summary>
        private static void ApplyRerouteTransform(NodeContainer c, object? item)
        {
            double angle = item is IRerouteNode pin ? pin.Angle : 0;
            if (angle == 0)
            {
                if (c.RenderTransform is RotateTransform)
                {
                    c.ClearValue(RenderTransformProperty);
                    c.ClearValue(RenderTransformOriginProperty);
                }
                return;
            }
            var t = new RotateTransform(angle);
            t.Freeze();
            c.RenderTransformOrigin = new Point(0.5, 0.5);
            c.RenderTransform = t;
        }

        /// <summary>
        /// A socket centre in node space after the pin's rotation. TransformToAncestor(container) stops below the container's
        /// own RenderTransform, so the rotation is applied here.
        /// </summary>
        private static Point RotateRerouteAnchor(NodeContainer c, object? item, Point center)
        {
            if (item is not IRerouteNode pin || pin.Angle == 0)
            {
                return center;
            }
            var mid = new Vec(c.ActualWidth / 2, c.ActualHeight / 2);
            var p = RerouteRotation.RotateAbout(center.ToVec(), mid, pin.Angle);
            return new Point(p.X, p.Y);
        }

        /// <summary>The pin's angle, or 0 for any other item.</summary>
        private static double RerouteAngle(object? item) => item is IRerouteNode pin ? pin.Angle : 0;

        /// <summary>A described socket's centre in node space, turned with the pin about the layout's centre.</summary>
        private static Vec SpecAnchor(object? item, NodeLayout layout, SocketSpec spec)
        {
            double angle = RerouteAngle(item);
            return angle == 0 ? spec.Center : RerouteRotation.RotateAbout(spec.Center, new Vec(layout.Size.X / 2, layout.Size.Y / 2), angle);
        }

        /// <summary>
        /// Turns a drawn pin's visual (vectors, image, placeholder or overview look, selection overlay and badge) about its
        /// centre, as <see cref="ApplyRerouteTransform"/> turns the realized container.
        /// </summary>
        private static void ApplyRerouteHostTransform(NodeRec r, Box b)
        {
            if (r.Host == null)
            {
                return;
            }
            double angle = RerouteAngle(r.Item);
            if (angle == 0)
            {
                if (r.Host.Transform != null)
                {
                    r.Host.Transform = null;
                }
                return;
            }
            var t = new RotateTransform(angle, b.Width / 2, b.Height / 2);
            t.Freeze();
            r.Host.Transform = t;
        }

        /// <summary>
        /// The pin's angle changed (a rotate command, the wheel, or undo): turn its hit shape, the container or drawn visual,
        /// and re-anchor its sockets and headings.
        /// </summary>
        private void OnRerouteAngleChanged(NodeRec r)
        {
            _graph.SetNodeAngle(r.Id, RerouteAngle(r.Item));
            ApplyRerouteHostTransform(r, _graph.GetNodeBounds(r.Id));
            var c = r.C;
            if (c != null)
            {
                ApplyRerouteTransform(c, r.Item);
                foreach (var s in c.Sockets)
                {
                    UpdateSocketAnchor(c, s);
                }
            }
            else if (r.Layout != null)
            {
                foreach (var spec in r.Layout.Sockets)
                {
                    if (_socketIdByItem.TryGetValue(spec.Identity, out var sid) && _graph.GetSocketNode(sid) == r.Id)
                    {
                        RestoreSpecAnchor(sid);
                    }
                }
            }
            MarkAllConnectionsDirty();
            Schedule();
        }

        /// <summary>Joins what fed deleted reroute pins to what they fed. Call after the nodes were deleted, inside the batch.</summary>
        private void BypassReroutes(List<(SocketId Source, SocketId Target)> plan)
        {
            var cmd = ConnectCommand;
            if (cmd == null)
            {
                return;
            }
            foreach (var (s, t) in plan)
            {
                var req = MakeRequest(s, t);
                if (req != null && Validate(req).Allowed && cmd.CanExecute(req))
                {
                    EnsureBatch();
                    cmd.Execute(req);
                }
            }
        }
    }
}
