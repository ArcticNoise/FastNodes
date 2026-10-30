using System.Globalization;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using FastNodes.Core;

namespace FastNodes.Demo
{
    // Plain view models: no base class or interface from the library is required.
    public abstract class Observable : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;

        protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
        {
            if (EqualityComparer<T>.Default.Equals(field, value)) return false;
            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
            return true;
        }
    }

    public sealed class RelayCommand : ICommand
    {
        private readonly Action<object?> _execute;
        private readonly Func<object?, bool>? _canExecute;

        public RelayCommand(Action<object?> execute, Func<object?, bool>? canExecute = null)
        {
            _execute = execute;
            _canExecute = canExecute;
        }

        public event EventHandler? CanExecuteChanged
        {
            add => CommandManager.RequerySuggested += value;
            remove => CommandManager.RequerySuggested -= value;
        }

        public bool CanExecute(object? parameter) => _canExecute?.Invoke(parameter) ?? true;
        public void Execute(object? parameter) => _execute(parameter);
    }

    public enum PortType { Number, Color, Text, Any }

    public sealed class SocketViewModel
    {
        private static readonly Dictionary<PortType, Brush> Brushes = new Dictionary<PortType, Brush>
        {
            [PortType.Number] = Frozen(0x5C, 0xC8, 0xFF),
            [PortType.Color] = Frozen(0xFF, 0x7A, 0xC6),
            [PortType.Text] = Frozen(0x8B, 0xE0, 0x7B),
            [PortType.Any] = Frozen(0xC8, 0xC8, 0xC8),
        };

        public SocketViewModel(NodeViewModel node, string name, PortType type, bool isInput)
        {
            Node = node;
            Name = name;
            Type = type;
            IsInput = isInput;
        }

        public NodeViewModel Node { get; }
        public string Name { get; }
        public PortType Type { get; }
        public bool IsInput { get; }
        public Brush Brush => Brushes[Type];

        public bool Accepts(SocketViewModel output) => Type == PortType.Any || output.Type == PortType.Any || Type == output.Type;

        private static Brush Frozen(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }
    }

    public abstract class NodeViewModel : Observable
    {
        private Point _position;
        private bool _isSelected;
        private string _title;

        protected NodeViewModel(string title, Point position)
        {
            _title = title;
            _position = position;
        }

        public string Title { get => _title; set => Set(ref _title, value); }
        public Point Position { get => _position; set => Set(ref _position, value); }
        public bool IsSelected { get => _isSelected; set => Set(ref _isSelected, value); }
        public ObservableCollection<SocketViewModel> Inputs { get; } = new ObservableCollection<SocketViewModel>();
        public ObservableCollection<SocketViewModel> Outputs { get; } = new ObservableCollection<SocketViewModel>();

        protected SocketViewModel In(string name, PortType type) { var s = new SocketViewModel(this, name, type, true); Inputs.Add(s); return s; }
        protected SocketViewModel Out(string name, PortType type) { var s = new SocketViewModel(this, name, type, false); Outputs.Add(s); return s; }
    }

    public sealed class NumberNode : NodeViewModel
    {
        private double _value;
        public NumberNode(string title, Point p, double value) : base(title, p) { _value = value; Output = Out("Value", PortType.Number); }
        public double Value { get => _value; set => Set(ref _value, value); }
        public SocketViewModel Output { get; }
    }

    public sealed class MathNode : NodeViewModel
    {
        private string _operation = "Add";
        public MathNode(Point p) : base("Math", p) { A = In("A", PortType.Number); B = In("B", PortType.Number); Result = Out("Result", PortType.Number); }
        public static IReadOnlyList<string> Operations { get; } = new[] { "Add", "Subtract", "Multiply", "Divide" };
        public string Operation { get => _operation; set => Set(ref _operation, value); }
        public SocketViewModel A { get; }
        public SocketViewModel B { get; }
        public SocketViewModel Result { get; }
    }

    public sealed class ColorNode : NodeViewModel
    {
        public ColorNode(Point p) : base("Color", p) { R = In("R", PortType.Number); G = In("G", PortType.Number); B = In("B", PortType.Number); Output = Out("Color", PortType.Color); }
        public SocketViewModel R { get; }
        public SocketViewModel G { get; }
        public SocketViewModel B { get; }
        public SocketViewModel Output { get; }
        public Brush Swatch { get; } = new SolidColorBrush(Color.FromRgb(0xFF, 0x7A, 0xC6));
    }

    public sealed class OutputNode : NodeViewModel
    {
        public OutputNode(Point p) : base("Output", p) { Value = In("Value", PortType.Number); Color = In("Color", PortType.Color); Label = In("Label", PortType.Text); }
        public SocketViewModel Value { get; }
        public SocketViewModel Color { get; }
        public SocketViewModel Label { get; }
    }

    public sealed class NoteNode : NodeViewModel
    {
        private string _text;
        public NoteNode(Point p, string text) : base("Note", p) { _text = text; Output = Out("Text", PortType.Text); }
        public string Text { get => _text; set => Set(ref _text, value); }
        public SocketViewModel Output { get; }
    }

    /// <summary>Uniform node used by the stress presets: four inputs and four outputs.</summary>
    public sealed class StressNode : NodeViewModel
    {
        private static readonly PortType[] Kinds = { PortType.Number, PortType.Color, PortType.Text, PortType.Any };

        public StressNode(int index, Point p, int kind) : base("Node " + index.ToString(CultureInfo.CurrentCulture), p)
        {
            Kind = kind;
            var t = Kinds[kind % Kinds.Length];
            for (int i = 0; i < SyntheticGraph.SocketsPerSide; i++) In("in " + i.ToString(CultureInfo.CurrentCulture), t);
            for (int i = 0; i < SyntheticGraph.SocketsPerSide; i++) Out("out " + i.ToString(CultureInfo.CurrentCulture), t);
        }

        public int Kind { get; }

        // Plain properties for the stress template. An indexer path such as Inputs[0] on an ObservableCollection
        // makes every binding subscribe to CollectionChanged through a weak event manager: 24 subscriptions per node.
        public SocketViewModel I0 => Inputs[0];
        public SocketViewModel I1 => Inputs[1];
        public SocketViewModel I2 => Inputs[2];
        public SocketViewModel I3 => Inputs[3];
        public SocketViewModel O0 => Outputs[0];
        public SocketViewModel O1 => Outputs[1];
        public SocketViewModel O2 => Outputs[2];
        public SocketViewModel O3 => Outputs[3];
    }

    public sealed class ConnectionViewModel
    {
        public ConnectionViewModel(SocketViewModel source, SocketViewModel target)
        {
            Source = source;
            Target = target;
        }

        public SocketViewModel Source { get; }
        public SocketViewModel Target { get; }
        public Brush Stroke => Source.Brush;
    }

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
            foreach (var old in Connections.Where(c => c.Target == target).ToList()) Connections.Remove(old);
            Connections.Add(new ConnectionViewModel(source, target));
        }

        private void DeleteNodes(IReadOnlyCollection<NodeViewModel> nodes)
        {
            var set = new HashSet<NodeViewModel>(nodes);
            foreach (var c in Connections.Where(c => set.Contains(c.Source.Node) || set.Contains(c.Target.Node)).ToList()) Connections.Remove(c);
            foreach (var n in nodes) Nodes.Remove(n);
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

        public void LoadStress(int nodeCount, int linkCount)
        {
            var spec = SyntheticGraph.Generate(nodeCount, linkCount);
            var nodes = new List<StressNode>(nodeCount);
            for (int i = 0; i < spec.Nodes.Count; i++)
            {
                var b = spec.Nodes[i].Bounds;
                nodes.Add(new StressNode(i, new Point(b.X, b.Y), spec.Nodes[i].Kind));
            }
            var conns = new List<ConnectionViewModel>(linkCount);
            foreach (var l in spec.Links)
                conns.Add(new ConnectionViewModel(nodes[l.SourceNode].Outputs[l.SourceSocket], nodes[l.TargetNode].Inputs[l.TargetSocket]));
            NumberA = NumberB = null; Math = null; Color = null; Output = null; Note = null;
            Nodes = new ObservableCollection<NodeViewModel>(nodes);
            Connections = new ObservableCollection<ConnectionViewModel>(conns);
            Preset = string.Create(CultureInfo.CurrentCulture, $"{nodeCount} nodes / {linkCount} connections");
        }
    }
}
