using System;
using System.Collections.Generic;

namespace FastNodes.Core
{
    /// <summary>
    /// Geometry-only mirror of the consumer's graph: node boxes, socket anchors, connection curves,
    /// and spatial indexes over nodes and curves. It knows nothing about view models; the WPF layer maps
    /// objects to these handles. Not thread-safe; owned by the UI thread.
    /// </summary>
    public sealed class Graph
    {
        private struct NodeRec
        {
            public Box Bounds;
            public double Angle;
            public int Z;
            public List<int> Sockets;
        }

        private struct SocketRec
        {
            public int Node;
            public ESocketDirection Direction;
            public Vec Offset;
            public double Radius;
            public Vec Heading;
            public List<int> Connections;
        }

        private struct ConnRec
        {
            public int Source;
            public int Target;
            public CubicBezier Curve;
            public Vec[]? Path;
            public ZipWaypoint[]? Via;
            public Box Bounds;
        }

        private readonly SlotStore<NodeRec> _nodes = new SlotStore<NodeRec>();
        private readonly SlotStore<SocketRec> _sockets = new SlotStore<SocketRec>();
        private readonly SlotStore<ConnRec> _conns = new SlotStore<ConnRec>();
        private readonly ISpatialIndex _nodeIndex;
        private readonly ISpatialIndex _connIndex;
        private readonly List<int> _scratch = new List<int>();
        private readonly Queue<int> _bfs = new Queue<int>();
        private int[] _visitStamp = new int[16];
        private int _visit;
        private int _topZ;
        private double _curvature = 0.5;
        private IWireRouter? _router;

        public Graph() : this(new GridIndex(), new GridIndex()) { }

        public Graph(ISpatialIndex nodeIndex, ISpatialIndex connectionIndex)
        {
            _nodeIndex = nodeIndex;
            _connIndex = connectionIndex;
        }

        public int NodeCount => _nodes.Count;
        public int SocketCount => _sockets.Count;
        public int ConnectionCount => _conns.Count;

        /// <summary>Incremented on any change that alters how connections render.</summary>
        public int ConnectionVersion { get; private set; }

        /// <summary>Optional polyline router; null keeps the Bezier curves.</summary>
        public IWireRouter? Router
        {
            get => _router;
            set
            {
                if (ReferenceEquals(_router, value))
                {
                    return;
                }
                _router = value;
                RerouteAll();
            }
        }

        /// <summary>Asks the <see cref="Router"/> again for every connection.</summary>
        public void RerouteAll()
        {
            for (int c = 0; c < _conns.HighWater; c++)
            {
                if (_conns.IsAlive(c))
                {
                    RecomputeCurve(c);
                }
            }
            ConnectionVersion++;
        }

        /// <summary>
        /// Forces a connection through <paramref name="waypoints"/> in order (zip ties), overriding the <see cref="Router"/>;
        /// null or empty restores the normal route. The path follows the sockets when nodes move.
        /// </summary>
        public void SetConnectionWaypoints(ConnectionId connection, IReadOnlyList<ZipWaypoint>? waypoints)
        {
            ref ConnRec rec = ref _conns[connection.Value];
            if (rec.Via == null && (waypoints == null || waypoints.Count == 0))
            {
                return;
            }
            rec.Via = waypoints == null || waypoints.Count == 0 ? null : new List<ZipWaypoint>(waypoints).ToArray();
            RecomputeCurve(connection.Value);
            ConnectionVersion++;
        }

        public IReadOnlyList<ZipWaypoint>? GetConnectionWaypoints(ConnectionId connection) => _conns[connection.Value].Via;

        /// <summary>Routed polyline of a connection, or null when it draws as <see cref="GetCurve"/>.</summary>
        public Vec[]? GetPath(ConnectionId connection) => _conns[connection.Value].Path;

        /// <summary>Conservative world bounds of what the connection draws.</summary>
        public Box GetConnectionBounds(ConnectionId connection) => _conns[connection.Value].Bounds;

        /// <summary>Horizontal tangent factor for connection curves.</summary>
        public double Curvature
        {
            get => _curvature;
            set
            {
                if (_curvature == value)
                {
                    return;
                }
                _curvature = value;
                for (int c = 0; c < _conns.HighWater; c++)
                {
                    if (_conns.IsAlive(c))
                    {
                        RecomputeCurve(c);
                    }
                }
                ConnectionVersion++;
            }
        }

        // ---- nodes ----

        public NodeId AddNode(Box bounds)
        {
            int id = _nodes.Add(new NodeRec { Bounds = bounds, Z = ++_topZ, Sockets = new List<int>(4) });
            _nodeIndex.Set(id, bounds);
            return new NodeId(id);
        }

        public bool Contains(NodeId node) => _nodes.IsAlive(node.Value);
        public bool Contains(SocketId socket) => _sockets.IsAlive(socket.Value);
        public bool Contains(ConnectionId connection) => _conns.IsAlive(connection.Value);

        public void RemoveNode(NodeId node)
        {
            List<int> sockets = _nodes[node.Value].Sockets;
            while (sockets.Count > 0)
            {
                RemoveSocket(new SocketId(sockets[sockets.Count - 1]));
            }
            _nodeIndex.Remove(node.Value);
            _nodes.Remove(node.Value);
        }

        public Box GetNodeBounds(NodeId node) => _nodes[node.Value].Bounds;

        /// <summary>Moves or resizes a node and re-routes its connections. Returns false when nothing changed.</summary>
        public bool SetNodeBounds(NodeId node, Box bounds)
        {
            ref NodeRec n = ref _nodes[node.Value];
            if (n.Bounds == bounds)
            {
                return false;
            }
            n.Bounds = bounds;
            _nodeIndex.Set(node.Value, RerouteRotation.RotatedBounds(bounds, n.Angle));
            List<int> sockets = n.Sockets;
            bool any = false;
            for (int i = 0; i < sockets.Count; i++)
            {
                List<int> conns = _sockets[sockets[i]].Connections;
                for (int j = 0; j < conns.Count; j++)
                {
                    RecomputeCurve(conns[j]);
                    any = true;
                }
            }
            if (any)
            {
                ConnectionVersion++;
            }
            return true;
        }

        /// <summary>
        /// Turns the node's shape by <paramref name="angle"/> degrees clockwise about its bounds centre for hit tests and
        /// queries (a rotated reroute pin). Socket offsets are not touched: their owner sets them already turned.
        /// </summary>
        public void SetNodeAngle(NodeId node, double angle)
        {
            ref NodeRec n = ref _nodes[node.Value];
            if (n.Angle == angle)
            {
                return;
            }
            n.Angle = angle;
            _nodeIndex.Set(node.Value, RerouteRotation.RotatedBounds(n.Bounds, angle));
        }

        /// <summary>The angle set with <see cref="SetNodeAngle"/>; 0 by default.</summary>
        public double GetNodeAngle(NodeId node) => _nodes[node.Value].Angle;

        public bool MoveNode(NodeId node, Vec location) => SetNodeBounds(node, GetNodeBounds(node).WithLocation(location));

        public int GetZ(NodeId node) => _nodes[node.Value].Z;

        public void BringToFront(NodeId node) => _nodes[node.Value].Z = ++_topZ;

        public IReadOnlyList<int> SocketsOfNodeRaw(NodeId node) => _nodes[node.Value].Sockets;

        // ---- sockets ----

        /// <param name="offset">Anchor relative to the node's top-left corner.</param>
        /// <param name="radius">Hit radius in world units.</param>
        public SocketId AddSocket(NodeId node, ESocketDirection direction, Vec offset, double radius)
        {
            int id = _sockets.Add(new SocketRec
            {
                Node = node.Value,
                Direction = direction,
                Offset = offset,
                Radius = radius,
                Connections = new List<int>(2),
            });
            _nodes[node.Value].Sockets.Add(id);
            return new SocketId(id);
        }

        public void RemoveSocket(SocketId socket)
        {
            ref SocketRec s = ref _sockets[socket.Value];
            while (s.Connections.Count > 0)
            {
                Disconnect(new ConnectionId(s.Connections[s.Connections.Count - 1]));
            }
            _nodes[s.Node].Sockets.Remove(socket.Value);
            _sockets.Remove(socket.Value);
        }

        public void SetSocketAnchor(SocketId socket, Vec offset, double radius)
        {
            ref SocketRec s = ref _sockets[socket.Value];
            if (s.Offset == offset && s.Radius == radius)
            {
                return;
            }
            s.Offset = offset;
            s.Radius = radius;
            if (s.Connections.Count == 0)
            {
                return;
            }
            for (int i = 0; i < s.Connections.Count; i++)
            {
                RecomputeCurve(s.Connections[i]);
            }
            ConnectionVersion++;
        }

        public void SetSocketDirection(SocketId socket, ESocketDirection direction) => _sockets[socket.Value].Direction = direction;

        public ESocketDirection GetSocketDirection(SocketId socket) => _sockets[socket.Value].Direction;

        /// <summary>
        /// The unit direction a wire leaves <paramref name="socket"/> in, pointing away from its node. <see cref="Vec.Zero"/>
        /// (the default) means the usual: outputs to the right, inputs to the left. A rotated reroute pin sets it.
        /// </summary>
        public void SetSocketHeading(SocketId socket, Vec heading)
        {
            ref SocketRec s = ref _sockets[socket.Value];
            if (s.Heading == heading)
            {
                return;
            }
            s.Heading = heading;
            if (s.Connections.Count == 0)
            {
                return;
            }
            for (int i = 0; i < s.Connections.Count; i++)
            {
                RecomputeCurve(s.Connections[i]);
            }
            ConnectionVersion++;
        }

        /// <summary>The heading set with <see cref="SetSocketHeading"/>, or <see cref="Vec.Zero"/> for the default.</summary>
        public Vec GetSocketHeading(SocketId socket) => _sockets[socket.Value].Heading;

        public NodeId GetSocketNode(SocketId socket) => new NodeId(_sockets[socket.Value].Node);

        public Vec GetSocketPosition(SocketId socket)
        {
            ref SocketRec s = ref _sockets[socket.Value];
            return _nodes[s.Node].Bounds.Location + s.Offset;
        }

        public int ConnectionCountOf(SocketId socket) => _sockets[socket.Value].Connections.Count;

        public IReadOnlyList<int> ConnectionsOfSocketRaw(SocketId socket) => _sockets[socket.Value].Connections;

        // ---- connections ----

        /// <summary>
        /// Checks the built-in rules: distinct sockets on distinct nodes, compatible directions, no duplicate,
        /// and optionally no cycle. On success <paramref name="source"/>/<paramref name="target"/> are the
        /// endpoints oriented Output → Input, whichever order the user dragged them in.
        /// </summary>
        public EConnectVerdict CanConnect(SocketId a, SocketId b, bool allowCycles, out SocketId source, out SocketId target)
        {
            source = a;
            target = b;
            if (a == b)
            {
                return EConnectVerdict.SameSocket;
            }
            SocketRec sa = _sockets[a.Value], sb = _sockets[b.Value];
            if (sa.Node == sb.Node)
            {
                return EConnectVerdict.SameNode;
            }
            if (sa.Direction == ESocketDirection.Input && sb.Direction != ESocketDirection.Input || sb.Direction == ESocketDirection.Output && sa.Direction != ESocketDirection.Output)
            {
                source = b;
                target = a;
            }
            else if (sa.Direction == sb.Direction && sa.Direction != ESocketDirection.Both)
            {
                return EConnectVerdict.DirectionMismatch;
            }
            List<int> existing = _sockets[source.Value].Connections;
            for (int i = 0; i < existing.Count; i++)
            {
                ConnRec c = _conns[existing[i]];
                if (c.Source == source.Value && c.Target == target.Value)
                {
                    return EConnectVerdict.Duplicate;
                }
            }
            if (!allowCycles && PathExists(_sockets[target.Value].Node, _sockets[source.Value].Node))
            {
                return EConnectVerdict.WouldCreateCycle;
            }
            return EConnectVerdict.Allowed;
        }

        /// <summary>Adds a connection without rule checks: the consumer's collection is the source of truth.</summary>
        public ConnectionId Connect(SocketId source, SocketId target)
        {
            if (!_sockets.IsAlive(source.Value))
            {
                throw new KeyNotFoundException(source.ToString());
            }
            if (!_sockets.IsAlive(target.Value))
            {
                throw new KeyNotFoundException(target.ToString());
            }
            int id = _conns.Add(new ConnRec { Source = source.Value, Target = target.Value });
            _sockets[source.Value].Connections.Add(id);
            if (source != target)
            {
                _sockets[target.Value].Connections.Add(id);
            }
            RecomputeCurve(id);
            ConnectionVersion++;
            return new ConnectionId(id);
        }

        public void Disconnect(ConnectionId connection)
        {
            ConnRec c = _conns[connection.Value];
            _sockets[c.Source].Connections.Remove(connection.Value);
            if (c.Target != c.Source)
            {
                _sockets[c.Target].Connections.Remove(connection.Value);
            }
            _connIndex.Remove(connection.Value);
            _conns.Remove(connection.Value);
            ConnectionVersion++;
        }

        public SocketId GetSource(ConnectionId connection) => new SocketId(_conns[connection.Value].Source);
        public SocketId GetTarget(ConnectionId connection) => new SocketId(_conns[connection.Value].Target);
        public CubicBezier GetCurve(ConnectionId connection) => _conns[connection.Value].Curve;

        public void Clear()
        {
            _nodes.Clear();
            _sockets.Clear();
            _conns.Clear();
            _nodeIndex.Clear();
            _connIndex.Clear();
            ConnectionVersion++;
        }

        // ---- queries ----

        /// <summary>Appends nodes whose bounds intersect <paramref name="area"/>.</summary>
        public void QueryNodes(Box area, List<NodeId> results)
        {
            _scratch.Clear();
            _nodeIndex.Query(area, _scratch);
            for (int i = 0; i < _scratch.Count; i++)
            {
                NodeRec n = _nodes[_scratch[i]];
                if (n.Angle == 0 || RerouteRotation.Intersects(n.Bounds, n.Angle, area))
                {
                    results.Add(new NodeId(_scratch[i]));
                }
            }
        }

        /// <summary>Appends connections whose curve hull intersects <paramref name="area"/>.</summary>
        public void QueryConnections(Box area, List<ConnectionId> results)
        {
            _scratch.Clear();
            _connIndex.Query(area, _scratch);
            for (int i = 0; i < _scratch.Count; i++)
            {
                results.Add(new ConnectionId(_scratch[i]));
            }
        }

        /// <summary>Appends every connection touching any of <paramref name="nodes"/>, each once.</summary>
        public void ConnectionsOfNodes(IEnumerable<NodeId> nodes, HashSet<ConnectionId> results)
        {
            foreach (NodeId n in nodes)
            {
                List<int> sockets = _nodes[n.Value].Sockets;
                for (int i = 0; i < sockets.Count; i++)
                {
                    List<int> conns = _sockets[sockets[i]].Connections;
                    for (int j = 0; j < conns.Count; j++)
                    {
                        results.Add(new ConnectionId(conns[j]));
                    }
                }
            }
        }

        /// <summary>
        /// Topmost element under <paramref name="world"/>. Priority is socket, then node (highest Z), then connection.
        /// <paramref name="tolerance"/> widens socket and connection targets, in world units.
        /// </summary>
        public HitResult HitTest(Vec world, double tolerance)
        {
            Box probe = new Box(world.X - tolerance, world.Y - tolerance, 2 * tolerance, 2 * tolerance);
            _scratch.Clear();
            _nodeIndex.Query(probe.Inflate(SocketReach), _scratch);
            int bestSocket = -1;
            double bestSocketD = double.MaxValue;
            int bestNode = -1, bestZ = int.MinValue;
            for (int i = 0; i < _scratch.Count; i++)
            {
                NodeRec n = _nodes[_scratch[i]];
                for (int k = 0; k < n.Sockets.Count; k++)
                {
                    SocketRec s = _sockets[n.Sockets[k]];
                    double r = s.Radius + tolerance;
                    double d = (n.Bounds.Location + s.Offset - world).LengthSquared;
                    if (d <= r * r && d < bestSocketD)
                    {
                        bestSocketD = d;
                        bestSocket = n.Sockets[k];
                    }
                }
                if (n.Z > bestZ && RerouteRotation.Contains(n.Bounds, n.Angle, world))
                {
                    bestZ = n.Z;
                    bestNode = _scratch[i];
                }
            }
            if (bestSocket >= 0)
            {
                return HitResult.OfSocket(new SocketId(bestSocket));
            }
            if (bestNode >= 0)
            {
                return HitResult.OfNode(new NodeId(bestNode));
            }

            _scratch.Clear();
            _connIndex.Query(probe, _scratch);
            int bestConn = -1;
            double bestConnD = tolerance * tolerance;
            for (int i = 0; i < _scratch.Count; i++)
            {
                ref ConnRec cr = ref _conns[_scratch[i]];
                double d = cr.Path == null ? cr.Curve.DistanceSquaredTo(world) : PolylineDistanceSquared(cr.Path, world);
                if (d <= bestConnD)
                {
                    bestConnD = d;
                    bestConn = _scratch[i];
                }
            }
            return bestConn >= 0 ? HitResult.OfConnection(new ConnectionId(bestConn)) : HitResult.None;
        }

        /// <summary>Socket nearest to <paramref name="world"/> within its radius plus <paramref name="tolerance"/>, ignoring nodes.</summary>
        public SocketId? SocketAt(Vec world, double tolerance)
        {
            _scratch.Clear();
            _nodeIndex.Query(new Box(world.X, world.Y, 0, 0).Inflate(tolerance + SocketReach), _scratch);
            int best = -1;
            double bestD = double.MaxValue;
            for (int i = 0; i < _scratch.Count; i++)
            {
                NodeRec n = _nodes[_scratch[i]];
                for (int k = 0; k < n.Sockets.Count; k++)
                {
                    SocketRec s = _sockets[n.Sockets[k]];
                    double r = s.Radius + tolerance;
                    double d = (n.Bounds.Location + s.Offset - world).LengthSquared;
                    if (d <= r * r && d < bestD)
                    {
                        bestD = d;
                        best = n.Sockets[k];
                    }
                }
            }
            return best >= 0 ? new SocketId(best) : (SocketId?)null;
        }

        /// <summary>Union of all node bounds, or null when empty.</summary>
        public Box? ContentBounds()
        {
            Box? acc = null;
            for (int i = 0; i < _nodes.HighWater; i++)
            {
                if (!_nodes.IsAlive(i))
                {
                    continue;
                }
                Box b = _nodes[i].Bounds;
                acc = acc.HasValue ? acc.Value.Union(b) : b;
            }
            return acc;
        }

        /// <summary>
        /// How far a socket anchor may sit outside its node's bounds. Node queries widen by this much so
        /// edge-mounted sockets stay hittable.
        /// </summary>
        public double SocketReach { get; set; } = 32;

        private void RecomputeCurve(int c)
        {
            ref ConnRec rec = ref _conns[c];
            Vec a = GetSocketPosition(new SocketId(rec.Source));
            Vec b = GetSocketPosition(new SocketId(rec.Target));
            rec.Curve = CubicBezier.Connection(a, _sockets[rec.Source].Heading, b, _sockets[rec.Target].Heading, _curvature);
            rec.Path = rec.Via != null ? WaypointPath.Build(a, b, rec.Via, _curvature) : _router?.Route(a, b);
            if (rec.Path != null && rec.Path.Length < 2)
            {
                rec.Path = null;
            }
            rec.Bounds = rec.Path == null ? rec.Curve.Bounds : PolylineBounds(rec.Path);
            _connIndex.Set(c, rec.Bounds);
        }

        private static Box PolylineBounds(Vec[] path)
        {
            double minX = path[0].X, minY = path[0].Y, maxX = minX, maxY = minY;
            for (int i = 1; i < path.Length; i++)
            {
                minX = Math.Min(minX, path[i].X);
                minY = Math.Min(minY, path[i].Y);
                maxX = Math.Max(maxX, path[i].X);
                maxY = Math.Max(maxY, path[i].Y);
            }
            return new Box(minX, minY, maxX - minX, maxY - minY);
        }

        /// <summary>Segments a Bezier connection is split into for <see cref="ConnectionsCrossing"/>.</summary>
        private const int CrossingSteps = 24;

        private readonly HashSet<int> _crossSeen = new HashSet<int>();

        /// <summary>The connection as drawn: its routed path, or its curve sampled as <see cref="ConnectionsCrossing"/> samples it.</summary>
        public Vec[] GetConnectionPolyline(ConnectionId connection)
        {
            ref ConnRec c = ref _conns[connection.Value];
            if (c.Path != null)
            {
                return c.Path;
            }
            var pts = new Vec[CrossingSteps + 1];
            for (int i = 0; i <= CrossingSteps; i++)
            {
                pts[i] = c.Curve.PointAt(i / (double)CrossingSteps);
            }
            return pts;
        }

        /// <summary>
        /// Appends every connection the polyline <paramref name="path"/> (world space) crosses, each once, in the order found.
        /// Each segment queries the connection index with its own bounds, so the cost follows the wires near the path, not the graph.
        /// </summary>
        public void ConnectionsCrossing(IReadOnlyList<Vec> path, List<ConnectionId> results)
        {
            _crossSeen.Clear();
            for (int s = 0; s + 1 < path.Count; s++)
            {
                Vec a = path[s], b = path[s + 1];
                _scratch.Clear();
                _connIndex.Query(Box.FromCorners(a, b).Inflate(1), _scratch); // a straight wire or cut has a zero-size box
                for (int i = 0; i < _scratch.Count; i++)
                {
                    int id = _scratch[i];
                    if (_crossSeen.Contains(id) || !Crosses(ref _conns[id], a, b))
                    {
                        continue;
                    }
                    _crossSeen.Add(id);
                    results.Add(new ConnectionId(id));
                }
            }
        }

        private static bool Crosses(ref ConnRec c, Vec a, Vec b)
        {
            if (c.Path != null)
            {
                for (int i = 0; i + 1 < c.Path.Length; i++)
                {
                    if (SegmentsIntersect(a, b, c.Path[i], c.Path[i + 1]))
                    {
                        return true;
                    }
                }
                return false;
            }
            Vec prev = c.Curve.P0;
            for (int i = 1; i <= CrossingSteps; i++)
            {
                Vec next = c.Curve.PointAt(i / (double)CrossingSteps);
                if (SegmentsIntersect(a, b, prev, next))
                {
                    return true;
                }
                prev = next;
            }
            return false;
        }

        private static double Cross(Vec o, Vec a, Vec b) => (a.X - o.X) * (b.Y - o.Y) - (a.Y - o.Y) * (b.X - o.X);

        private static bool SegmentsIntersect(Vec p1, Vec p2, Vec q1, Vec q2)
        {
            double d1 = Cross(q1, q2, p1), d2 = Cross(q1, q2, p2), d3 = Cross(p1, p2, q1), d4 = Cross(p1, p2, q2);
            // Half-open sides: a vertex exactly on the other line counts for one of the two segments sharing it, not none.
            return (d1 >= 0) != (d2 >= 0) && (d3 >= 0) != (d4 >= 0);
        }

        private static double PolylineDistanceSquared(Vec[] path, Vec p)
        {
            double best = double.MaxValue;
            for (int i = 1; i < path.Length; i++)
            {
                best = Math.Min(best, CubicBezier.SegmentDistanceSquared(p, path[i - 1], path[i]));
            }
            return best;
        }

        private bool PathExists(int fromNode, int toNode)
        {
            if (fromNode == toNode)
            {
                return true;
            }
            if (_visitStamp.Length < _nodes.HighWater)
            {
                Array.Resize(ref _visitStamp, Math.Max(_nodes.HighWater, _visitStamp.Length * 2));
            }
            int v = ++_visit;
            _bfs.Clear();
            _bfs.Enqueue(fromNode);
            _visitStamp[fromNode] = v;
            while (_bfs.Count > 0)
            {
                List<int> sockets = _nodes[_bfs.Dequeue()].Sockets;
                for (int i = 0; i < sockets.Count; i++)
                {
                    List<int> conns = _sockets[sockets[i]].Connections;
                    for (int j = 0; j < conns.Count; j++)
                    {
                        ConnRec c = _conns[conns[j]];
                        if (c.Source != sockets[i])
                        {
                            continue;
                        }
                        int next = _sockets[c.Target].Node;
                        if (next == toNode)
                        {
                            return true;
                        }
                        if (_visitStamp[next] == v)
                        {
                            continue;
                        }
                        _visitStamp[next] = v;
                        _bfs.Enqueue(next);
                    }
                }
            }
            return false;
        }
    }
}
