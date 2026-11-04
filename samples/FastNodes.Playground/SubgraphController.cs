using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using FastNodes.Core;
using FastNodes.Demo;

namespace FastNodes.Playground
{
    /// <summary>
    /// The Playground's subgraph view model and undo history. It owns which level the editor shows, applies the
    /// editor's subgraph plans to the view models, and records each editor batch as a snapshot of every level for undo.
    /// The editor's connect, disconnect and delete commands point here so that they act on the level being shown.
    /// </summary>
    public sealed class SubgraphController : Observable, ISubgraphHost, IEditorUndoSink
    {
        private const double NodeWidth = 200, PortGap = 60, PortRow = 70;
        private readonly NodeGraphView _editor;
        private readonly List<GraphLevel> _path = new List<GraphLevel>();
        private readonly Stack<Snapshot> _undo = new Stack<Snapshot>();
        private readonly Stack<Snapshot> _redo = new Stack<Snapshot>();
        private Snapshot? _pending;
        private string _breadcrumb = "";
        private int _made;

        public SubgraphController(NodeGraphView editor)
        {
            _editor = editor;
            ConnectCommand = new RelayCommand(p => Connect((ConnectionRequest)p!), p => CanConnect(p as ConnectionRequest));
            DisconnectCommand = new RelayCommand(p => Current.Connections.Remove((ConnectionViewModel)p!), p => p is ConnectionViewModel);
            DeleteNodesCommand = new RelayCommand(p => DeleteNodes(((IEnumerable)p!).Cast<NodeViewModel>().ToList()), p => p is IEnumerable);
            CreateZipTieCommand = new RelayCommand(p => { var r = (ZipTieRequest)p!; Current.ZipTies.Add(new ZipTie(r.Position, r.Angle, r.Connections)); }, p => p is ZipTieRequest);
            RemoveZipTieCommand = new RelayCommand(p => Current.ZipTies.Remove((ZipTie)p!), p => p is ZipTie);
            InsertRerouteCommand = new RelayCommand(p => InsertReroute((RerouteRequest)p!), p => p is RerouteRequest { Source: SocketViewModel });
            UndoCommand = new RelayCommand(_ => Step(_undo, _redo), _ => _undo.Count > 0 && _pending == null);
            RedoCommand = new RelayCommand(_ => Step(_redo, _undo), _ => _redo.Count > 0 && _pending == null);
            ExitToCommand = new RelayCommand(p => ExitTo(Convert.ToInt32(p, CultureInfo.InvariantCulture)));
        }

        public ICommand ConnectCommand { get; }

        public ICommand DisconnectCommand { get; }

        public ICommand DeleteNodesCommand { get; }

        /// <summary>Double-clicking a wire puts a <see cref="RerouteNode"/> on it.</summary>
        public ICommand InsertRerouteCommand { get; }

        /// <summary>Z+drag across wires adds a <see cref="ZipTie"/> to the level shown.</summary>
        public ICommand CreateZipTieCommand { get; }

        public ICommand RemoveZipTieCommand { get; }

        public ICommand UndoCommand { get; }

        public ICommand RedoCommand { get; }

        /// <summary>Goes up to the given depth (0 is the top level).</summary>
        public ICommand ExitToCommand { get; }

        /// <summary>The levels from the top to the one shown, as "Top › Subgraph 1 › Subgraph 2".</summary>
        public string Breadcrumb { get => _breadcrumb; private set => Set(ref _breadcrumb, value); }

        private GraphLevel Current => _path[_path.Count - 1];

        /// <summary>Shows the top level of a freshly loaded graph and forgets the undo history.</summary>
        public void Reset(ObservableCollection<NodeViewModel> nodes, ObservableCollection<ConnectionViewModel> connections)
        {
            _path.Clear();
            _path.Add(new GraphLevel(nodes, connections, null));
            _undo.Clear();
            _redo.Clear();
            _pending = null;
            Show();
        }

        private void Show()
        {
            _editor.ItemsSource = Current.Nodes;
            _editor.ConnectionsSource = Current.Connections;
            _editor.ZipTiesSource = Current.ZipTies;
            Breadcrumb = string.Join(" › ", _path.Select(l => l.Owner?.Title ?? "Top"));
        }

        // ---- ISubgraphHost ----

        public object? GetSocketNode(object socket) => (socket as SocketViewModel)?.Node;

        public bool IsSubgraph(object node) => node is SubgraphNode;

        public IReadOnlyList<PortBinding> GetPorts(object subgraph) => ((SubgraphNode)subgraph).Ports.ToList();

        public IReadOnlyList<GraphLink> GetInnerLinks(object subgraph)
            => ((SubgraphNode)subgraph).Inner.Connections.Select(c => new GraphLink(c.Source, c.Target, c)).ToList();

        public object? CreateSubgraph(CollapsePlan plan, Rect bounds)
        {
            var level = Current;
            var center = bounds.IsEmpty ? new Point() : new Point(bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2);
            _made++;
            var sg = new SubgraphNode(string.Create(CultureInfo.InvariantCulture, $"Subgraph {_made}"), new Point(center.X - 90, center.Y - 40));
            foreach (NodeViewModel n in plan.Nodes)
            {
                level.Nodes.Remove(n);
                sg.Inner.Nodes.Add(n);
                n.IsSelected = false;
            }
            RemoveLinks(level, plan.Removed);
            RemoveLinks(level, plan.Inside);
            foreach (var l in plan.Inside)
            {
                sg.Inner.Connections.Add((ConnectionViewModel)l.Item!);
            }
            level.Nodes.Add(sg);
            AddPorts(sg, level, plan.Ports);
            return sg;
        }

        public void ExpandSubgraph(object subgraph, ExpandPlan plan)
        {
            var sg = (SubgraphNode)subgraph;
            var level = Current;
            RemoveLinks(level, plan.Removed);
            level.Nodes.Remove(sg);
            foreach (var n in sg.Inner.Nodes.Where(n => n is not BoundaryNode))
            {
                n.Position += sg.Offset;
                level.Nodes.Add(n);
            }
            foreach (var l in plan.Outside)
            {
                level.Connections.Add((ConnectionViewModel)l.Item!);
            }
            foreach (var l in plan.Added)
            {
                level.Connections.Add(new ConnectionViewModel((SocketViewModel)l.Source, (SocketViewModel)l.Target));
            }
        }

        public void MergeIntoSubgraph(object subgraph, MergePlan plan)
        {
            var sg = (SubgraphNode)subgraph;
            var level = Current;
            var inner = sg.Inner;
            foreach (NodeViewModel n in plan.Nodes)
            {
                level.Nodes.Remove(n);
                n.Position -= sg.Offset;
                n.IsSelected = false;
                inner.Nodes.Add(n);
            }
            RemoveLinks(level, plan.Inside);
            foreach (var l in plan.Inside)
            {
                inner.Connections.Add((ConnectionViewModel)l.Item!);
            }
            RemoveLinks(level, plan.Removed);
            foreach (var l in plan.Added)
            {
                inner.Connections.Add(new ConnectionViewModel((SocketViewModel)l.Source, (SocketViewModel)l.Target));
            }
            foreach (var d in plan.Dropped)
            {
                RemovePort(sg, level, d);
            }
            AddPorts(sg, level, plan.Ports);
        }

        public bool AddPort(ESocketDirection direction)
        {
            var sg = Current.Owner;
            if (sg == null)
            {
                return false;
            }
            bool input = direction == ESocketDirection.Input;
            int n = (input ? sg.Inputs : sg.Outputs).Count + 1;
            string name = string.Create(CultureInfo.InvariantCulture, $"{(input ? "in" : "out")} {n}");
            AddPort(sg, _path[_path.Count - 2], direction, name, EPortType.Any, Array.Empty<SocketViewModel>(), Array.Empty<SocketViewModel>());
            return true;
        }

        public bool EnterSubgraph(object subgraph)
        {
            if (subgraph is not SubgraphNode sg)
            {
                return false;
            }
            _path.Add(sg.Inner);
            Show();
            return true;
        }

        public bool ExitSubgraph()
        {
            if (_path.Count < 2)
            {
                return false;
            }
            _path.RemoveAt(_path.Count - 1);
            Show();
            return true;
        }

        private void ExitTo(int depth)
        {
            while (_path.Count > depth + 1 && _editor.ExitSubgraph())
            {
            }
        }

        // ---- view model edits ----

        private void AddPorts(SubgraphNode sg, GraphLevel parent, IReadOnlyList<SubgraphPort> ports)
        {
            foreach (var p in ports)
            {
                var key = (SocketViewModel)p.Key;
                string name = key.Node.Title + " " + key.Name;
                AddPort(sg, parent, p.Direction, name, key.Type, p.Outer.Cast<SocketViewModel>(), p.Inner.Cast<SocketViewModel>());
            }
        }

        private static void AddPort(SubgraphNode sg, GraphLevel parent, ESocketDirection direction, string name, EPortType type,
            IEnumerable<SocketViewModel> outer, IEnumerable<SocketViewModel> inner)
        {
            bool input = direction == ESocketDirection.Input;
            var outerSocket = new SocketViewModel(sg, name, type, input);
            (input ? sg.Inputs : sg.Outputs).Add(outerSocket);
            var b = new BoundaryNode(name, type, input, BoundaryPlace(sg, input));
            sg.Inner.Nodes.Add(b);
            sg.Ports.Add(new PortBinding(outerSocket, b.Socket, direction));
            foreach (var o in outer)
            {
                parent.Connections.Add(input ? new ConnectionViewModel(o, outerSocket) : new ConnectionViewModel(outerSocket, o));
            }
            foreach (var i in inner)
            {
                sg.Inner.Connections.Add(input ? new ConnectionViewModel(b.Socket, i) : new ConnectionViewModel(i, b.Socket));
            }
        }

        // Inputs stack to the left of the inner nodes, outputs to the right.
        private static Point BoundaryPlace(SubgraphNode sg, bool input)
        {
            var content = sg.Inner.Nodes.Where(n => n is not BoundaryNode).ToList();
            double left = content.Count > 0 ? content.Min(n => n.Position.X) : sg.Anchor.X;
            double right = content.Count > 0 ? content.Max(n => n.Position.X) + NodeWidth : sg.Anchor.X + NodeWidth;
            double top = content.Count > 0 ? content.Min(n => n.Position.Y) : sg.Anchor.Y;
            int row = sg.Inner.Nodes.OfType<BoundaryNode>().Count(b => b.IsSubgraphInput == input);
            return new Point(input ? left - NodeWidth - PortGap : right + PortGap, top + row * PortRow);
        }

        private static void RemovePort(SubgraphNode sg, GraphLevel parent, PortBinding port)
        {
            var outer = (SocketViewModel)port.Outer;
            var inner = (SocketViewModel)port.Inner;
            sg.Ports.Remove(port);
            (outer.IsInput ? sg.Inputs : sg.Outputs).Remove(outer);
            foreach (var c in parent.Connections.Where(c => c.Source == outer || c.Target == outer).ToList())
            {
                parent.Connections.Remove(c);
            }
            foreach (var c in sg.Inner.Connections.Where(c => c.Source == inner || c.Target == inner).ToList())
            {
                sg.Inner.Connections.Remove(c);
            }
            sg.Inner.Nodes.Remove(inner.Node);
        }

        private static void RemoveLinks(GraphLevel level, IReadOnlyList<GraphLink> links)
        {
            var gone = new HashSet<ConnectionViewModel>(links.Select(l => (ConnectionViewModel)l.Item!));
            for (int i = level.Connections.Count - 1; i >= 0 && gone.Count > 0; i--)
            {
                if (gone.Remove(level.Connections[i]))
                {
                    level.Connections.RemoveAt(i);
                }
            }
        }

        private static bool CanConnect(ConnectionRequest? r)
            => r != null && r.Source is SocketViewModel s && r.Target is SocketViewModel t && !s.IsInput && t.IsInput && t.Accepts(s);

        private void Connect(ConnectionRequest r)
        {
            var source = (SocketViewModel)r.Source;
            var target = (SocketViewModel)r.Target;
            var level = Current;
            // An input takes one connection; a new one replaces the old.
            foreach (var old in level.Connections.Where(c => c.Target == target).ToList())
            {
                level.Connections.Remove(old);
            }
            level.Connections.Add(new ConnectionViewModel(source, target));
        }

        private void InsertReroute(RerouteRequest r)
        {
            var source = (SocketViewModel)r.Source;
            var target = (SocketViewModel)r.Target;
            var level = Current;
            level.Connections.Remove((ConnectionViewModel)r.Connection);
            // Each pin is 28 x 16 units; center it on its point and chain source → pins → target.
            var from = source;
            foreach (var p in r.WorldPoints)
            {
                var pin = new RerouteNode(source.Type, new Point(p.X - RerouteNode.Width / 2, p.Y - RerouteNode.Height / 2));
                level.Nodes.Add(pin);
                level.Connections.Add(new ConnectionViewModel(from, pin.Input));
                from = pin.Output;
            }
            level.Connections.Add(new ConnectionViewModel(from, target));
        }

        private void DeleteNodes(IReadOnlyCollection<NodeViewModel> nodes)
        {
            var level = Current;
            var sg = level.Owner;
            foreach (var b in nodes.OfType<BoundaryNode>())
            {
                if (sg != null)
                {
                    var port = sg.Ports.FirstOrDefault(p => p.Inner == b.Socket);
                    if (port.Inner != null)
                    {
                        RemovePort(sg, _path[_path.Count - 2], port);
                    }
                }
            }
            var set = new HashSet<NodeViewModel>(nodes);
            foreach (var c in level.Connections.Where(c => set.Contains(c.Source.Node) || set.Contains(c.Target.Node)).ToList())
            {
                level.Connections.Remove(c);
            }
            foreach (var n in nodes)
            {
                level.Nodes.Remove(n);
            }
        }

        // ---- undo ----

        public void BeginBatch(string name) => _pending = Capture();

        public void EndBatch()
        {
            if (_pending != null)
            {
                _undo.Push(_pending);
                _redo.Clear();
                _pending = null;
            }
        }

        private void Step(Stack<Snapshot> from, Stack<Snapshot> to)
        {
            to.Push(Capture());
            Restore(from.Pop());
        }

        private Snapshot Capture()
        {
            var s = new Snapshot(_path.ToArray());
            var todo = new Stack<GraphLevel>();
            todo.Push(_path[0]);
            while (todo.Count > 0)
            {
                var level = todo.Pop();
                s.Levels.Add((level, level.Nodes.ToArray(), level.Connections.ToArray()));
                s.Ties.Add((level, level.ZipTies.ToArray()));
                foreach (var t in level.ZipTies)
                {
                    s.TieStates.Add((t, t.Position, t.Angle, t.Wires.ToArray()));
                }
                foreach (var n in level.Nodes)
                {
                    s.Positions.Add((n, n.Position));
                    if (n is RerouteNode pin)
                    {
                        s.PinAngles.Add((pin, pin.Angle));
                    }
                    if (n is SubgraphNode sg)
                    {
                        s.Subgraphs.Add((sg, sg.Inputs.ToArray(), sg.Outputs.ToArray(), sg.Ports.ToArray()));
                        todo.Push(sg.Inner);
                    }
                }
            }
            return s;
        }

        private void Restore(Snapshot s)
        {
            foreach (var (level, _, conns) in s.Levels)
            {
                Sync(level.Connections, Array.Empty<ConnectionViewModel>(), keep: conns);
            }
            foreach (var (sg, ins, outs, ports) in s.Subgraphs)
            {
                Sync(sg.Inputs, ins);
                Sync(sg.Outputs, outs);
                sg.Ports.Clear();
                sg.Ports.AddRange(ports);
            }
            foreach (var (level, nodes, conns) in s.Levels)
            {
                Sync(level.Nodes, nodes);
                Sync(level.Connections, conns);
            }
            foreach (var (n, p) in s.Positions)
            {
                n.Position = p;
            }
            foreach (var (pin, a) in s.PinAngles)
            {
                pin.Angle = a;
            }
            foreach (var (level, ties) in s.Ties)
            {
                Sync(level.ZipTies, ties);
            }
            foreach (var (t, p, a, wires) in s.TieStates)
            {
                t.Position = p;
                t.Angle = a;
                Sync(t.Wires, wires);
            }
            if (!_path.SequenceEqual(s.Path))
            {
                _path.Clear();
                _path.AddRange(s.Path);
                Show();
            }
        }

        // Makes the collection hold the wanted items with as few changes as possible. With keep, it only removes the items
        // not in keep (connections go before their nodes, so the editor never sees a connection without its sockets).
        private static void Sync<T>(ObservableCollection<T> list, T[] want, T[]? keep = null) where T : class
        {
            var wanted = new HashSet<T>(keep ?? want);
            for (int i = list.Count - 1; i >= 0; i--)
            {
                if (!wanted.Contains(list[i]))
                {
                    list.RemoveAt(i);
                }
            }
            if (keep != null)
            {
                return;
            }
            var have = new HashSet<T>(list);
            foreach (var w in want)
            {
                if (have.Add(w))
                {
                    list.Add(w);
                }
            }
        }

        private sealed class Snapshot
        {
            public Snapshot(GraphLevel[] path) => Path = path;

            public GraphLevel[] Path { get; }

            public List<(GraphLevel Level, NodeViewModel[] Nodes, ConnectionViewModel[] Connections)> Levels { get; } = new();

            public List<(NodeViewModel Node, Point Position)> Positions { get; } = new();

            public List<(RerouteNode Pin, double Angle)> PinAngles { get; } = new();

            public List<(GraphLevel Level, ZipTie[] Ties)> Ties { get; } = new();

            public List<(ZipTie Tie, Point Position, double Angle, ConnectionViewModel[] Wires)> TieStates { get; } = new();

            public List<(SubgraphNode Node, SocketViewModel[] Inputs, SocketViewModel[] Outputs, PortBinding[] Ports)> Subgraphs { get; } = new();
        }
    }
}
