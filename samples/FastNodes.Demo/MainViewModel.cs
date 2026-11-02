using System.Globalization;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using FastNodes.Core;

namespace FastNodes.Demo
{
    public sealed class MainViewModel : Observable
    {
        private ObservableCollection<NodeViewModel> _nodes = new ObservableCollection<NodeViewModel>();
        private ObservableCollection<ConnectionViewModel> _connections = new ObservableCollection<ConnectionViewModel>();
        private string _preset = "";

        public MainViewModel()
        {
            ConnectCommand = new RelayCommand(p => Connect((ConnectionRequest)p!), p => CanConnect(p as ConnectionRequest));
            DisconnectCommand = new RelayCommand(p => Connections.Remove((ConnectionViewModel)p!), p => p is ConnectionViewModel);
            DeleteNodesCommand = new RelayCommand(p => DeleteNodes(((IEnumerable)p!).Cast<NodeViewModel>().ToList()));
            ShowcaseCommand = new RelayCommand(_ => LoadShowcase());
            Stress100Command = new RelayCommand(_ => LoadStress(100, 1000));
            Stress500Command = new RelayCommand(_ => LoadStress(500, 5000));
            Stress10kCommand = new RelayCommand(_ => LoadStress(10_000, 100_000, longLinkFraction: 0.05));
        }

        public ObservableCollection<NodeViewModel> Nodes { get => _nodes; private set => Set(ref _nodes, value); }
        public ObservableCollection<ConnectionViewModel> Connections { get => _connections; private set => Set(ref _connections, value); }
        public string Preset { get => _preset; private set => Set(ref _preset, value); }

        public ICommand ConnectCommand { get; }
        public ICommand DisconnectCommand { get; }
        public ICommand DeleteNodesCommand { get; }
        public ICommand ShowcaseCommand { get; }
        public ICommand Stress100Command { get; }
        public ICommand Stress500Command { get; }
        public ICommand Stress10kCommand { get; }

        // Showcase handles the scenario uses.
        public NumberNode? NumberA { get; private set; }
        public NumberNode? NumberB { get; private set; }
        public MathNode? Math { get; private set; }
        public ColorNode? Color { get; private set; }
        public OutputNode? Output { get; private set; }
        public NoteNode? Note { get; private set; }

        public bool CanConnect(ConnectionRequest? r)
            => r != null && r.Source is SocketViewModel s && r.Target is SocketViewModel t && !s.IsInput && t.IsInput && t.Accepts(s);

        private void Connect(ConnectionRequest r)
        {
            var source = (SocketViewModel)r.Source;
            var target = (SocketViewModel)r.Target;
            // An input takes one connection; a new one replaces the old.
            foreach (var old in Connections.Where(c => c.Target == target).ToList())
            {
                Connections.Remove(old);
            }
            Connections.Add(new ConnectionViewModel(source, target));
        }

        private void DeleteNodes(IReadOnlyCollection<NodeViewModel> nodes)
        {
            var set = new HashSet<NodeViewModel>(nodes);
            foreach (var c in Connections.Where(c => set.Contains(c.Source.Node) || set.Contains(c.Target.Node)).ToList())
            {
                Connections.Remove(c);
            }
            foreach (var n in nodes)
            {
                Nodes.Remove(n);
            }
        }

        public void LoadShowcase()
        {
            NumberA = new NumberNode("Number A", new Point(0, 0), 3);
            NumberB = new NumberNode("Number B", new Point(0, 200), 4);
            Math = new MathNode(new Point(340, 40));
            Color = new ColorNode(new Point(340, 300));
            Output = new OutputNode(new Point(700, 140));
            Note = new NoteNode(new Point(700, 420), "Drag sockets to connect.\nAlt+click to disconnect.\nWheel zooms, right drag pans.");
            var nodes = new ObservableCollection<NodeViewModel> { NumberA, NumberB, Math, Color, Output, Note };
            var conns = new ObservableCollection<ConnectionViewModel>
            {
                new ConnectionViewModel(NumberA.Output, Math.A),
                new ConnectionViewModel(NumberB.Output, Math.B),
                new ConnectionViewModel(Math.Result, Output.Value),
                new ConnectionViewModel(Color.Output, Output.Color),
                new ConnectionViewModel(NumberB.Output, Color.R),
                new ConnectionViewModel(Note.Output, Output.Label),
            };
            Nodes = nodes;
            Connections = conns;
            Preset = "Showcase";
        }

        /// <summary>Empties the graph.</summary>
        public void Clear()
        {
            NumberA = NumberB = null; Math = null; Color = null; Output = null; Note = null;
            Nodes = new ObservableCollection<NodeViewModel>();
            Connections = new ObservableCollection<ConnectionViewModel>();
        }

        public void LoadStress(int nodeCount, int linkCount, double longLinkFraction = 0)
        {
            var spec = SyntheticGraph.Generate(nodeCount, linkCount, longLinkFraction: longLinkFraction);
            var nodes = new List<StressNode>(nodeCount);
            for (int i = 0; i < spec.Nodes.Count; i++)
            {
                var b = spec.Nodes[i].Bounds;
                nodes.Add(new StressNode(i, new Point(b.X, b.Y), spec.Nodes[i].Kind));
            }
            var conns = new List<ConnectionViewModel>(linkCount);
            foreach (var l in spec.Links)
            {
                conns.Add(new ConnectionViewModel(nodes[l.SourceNode].Outputs[l.SourceSocket], nodes[l.TargetNode].Inputs[l.TargetSocket]));
            }
            NumberA = NumberB = null; Math = null; Color = null; Output = null; Note = null;
            Nodes = new ObservableCollection<NodeViewModel>(nodes);
            Connections = new ObservableCollection<ConnectionViewModel>(conns);
            Preset = string.Create(CultureInfo.CurrentCulture, $"{nodeCount} nodes / {linkCount} connections");
        }
    }
}
