using System.Collections.Generic;
using System.Windows.Threading;
using System.Windows;
using System.Windows.Input;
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

        /// <summary>Shift+wheel over a pin turns it (and the other selected pins, when it is selected): wheel down clockwise.</summary>
        private bool TryWheelRotate(Point screen, int delta)
        {
            var hit = _ctl.HitTest(screen.ToVec());
            if (hit.Kind != EHitKind.Node || RecOf(hit.Node)?.Item is not IRerouteNode pin)
            {
                return false;
            }
            var pins = System.Linq.Enumerable.Contains(_ctl.SelectedNodes, hit.Node) ? SelectedReroutes() : new List<IRerouteNode> { pin };
            RotatePins(pins, delta < 0 ? 1 : -1);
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

        /// <summary>After the template's RotateTransform took the new angle, re-anchor the pin's sockets and turn their headings.</summary>
        private void OnRerouteAngleChanged(NodeRec r)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Render, new System.Action(() =>
            {
                var c = r.C;
                if (c == null)
                {
                    return;
                }
                foreach (var s in c.Sockets)
                {
                    UpdateSocketAnchor(c, s);
                }
                MarkAllConnectionsDirty();
                Schedule();
            }));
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
