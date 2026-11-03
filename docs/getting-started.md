# Getting started

FastNodes.Wpf is a node editor control for WPF. You keep your own view models: nodes, sockets and connections are
plain objects, and the editor reads them through bindings and property paths. It targets `net48` and
`net8.0-windows` and has no runtime dependencies.

## Install and build

Build the package from source, or reference the project.

```powershell
git clone <repository url> FastNodes
cd FastNodes
dotnet build FastNodes.sln -c Release          # or: scripts/build.ps1
dotnet test FastNodes.sln -c Release           # Wpf tests run on Windows only
dotnet pack src/FastNodes.Wpf -c Release       # writes FastNodes.Wpf.<version>.nupkg
```

On Linux or macOS add `-p:EnableWindowsTargeting=true` to build (not run) the WPF projects.

Reference it from an app:

```xml
<ItemGroup>
  <ProjectReference Include="..\FastNodes\src\FastNodes.Wpf\FastNodes.Wpf.csproj" />
</ItemGroup>
```

Namespaces: `FastNodes` (the control and its WPF types) and `FastNodes.Core` (geometry and layout types such as
`Vec`, `NodeLayout`, `SocketSpec`, `HitResult`). The XAML namespace is `https://github.com/fastnodes/wpf`, prefix `fn`.

## A first editor

View models. Nothing derives from a library type.

```csharp
public sealed class NodeVM : INotifyPropertyChanged
{
    private Point _position;
    private bool _isSelected;
    public string Title { get; set; } = "";
    public Point Position { get => _position; set { _position = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Position))); } }
    public bool IsSelected { get => _isSelected; set { _isSelected = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected))); } }
    public ObservableCollection<SocketVM> Inputs { get; } = new();
    public ObservableCollection<SocketVM> Outputs { get; } = new();
    public event PropertyChangedEventHandler? PropertyChanged;
}

public sealed class SocketVM
{
    public string Name { get; set; } = "";
    public NodeVM Owner { get; set; } = null!;
    public string Kind { get; set; } = "float";
}

public sealed class ConnectionVM
{
    public SocketVM Source { get; init; } = null!;
    public SocketVM Target { get; init; } = null!;
}

public sealed class RelayCommand : ICommand
{
    private readonly Action<object?> _run;
    private readonly Func<object?, bool>? _can;
    public RelayCommand(Action<object?> run, Func<object?, bool>? can = null) { _run = run; _can = can; }
    public event EventHandler? CanExecuteChanged { add { CommandManager.RequerySuggested += value; } remove { CommandManager.RequerySuggested -= value; } }
    public bool CanExecute(object? parameter) => _can?.Invoke(parameter) ?? true;
    public void Execute(object? parameter) => _run(parameter);
}

public sealed class GraphVM
{
    public ObservableCollection<NodeVM> Nodes { get; } = new();
    public ObservableCollection<ConnectionVM> Connections { get; } = new();

    public ICommand ConnectCommand => new RelayCommand(
        p => { var r = (ConnectionRequest)p!; Connections.Add(new ConnectionVM { Source = (SocketVM)r.Source, Target = (SocketVM)r.Target }); },
        p => p is ConnectionRequest r && r.SourceNode != r.TargetNode);

    public ICommand DisconnectCommand => new RelayCommand(p => Connections.Remove((ConnectionVM)p!));

    public ICommand DeleteNodesCommand => new RelayCommand(p =>
    {
        foreach (NodeVM n in (IList)p!)
        {
            Nodes.Remove(n);
        }
    });
}
```

The window. `NodeContainer.Location` and `IsSelected` bind TwoWay to the node item. A `Socket` identifies itself by
its `DataContext` (or by `Item` if set); connection items point at those socket objects through
`ConnectionSourcePath` and `ConnectionTargetPath`.

```xml
<Window x:Class="DocSample.MainWindow"
        xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        xmlns:fn="https://github.com/fastnodes/wpf">
  <Grid>
    <fn:NodeGraphView x:Name="Editor"
                      ItemsSource="{Binding Nodes}"
                      ConnectionsSource="{Binding Connections}"
                      ConnectionSourcePath="Source"
                      ConnectionTargetPath="Target"
                      ConnectCommand="{Binding ConnectCommand}"
                      DisconnectCommand="{Binding DisconnectCommand}"
                      DeleteNodesCommand="{Binding DeleteNodesCommand}"
                      GridSpacing="20">
      <fn:NodeGraphView.ItemContainerStyle>
        <Style TargetType="fn:NodeContainer" BasedOn="{StaticResource {x:Type fn:NodeContainer}}">
          <Setter Property="Location" Value="{Binding Position, Mode=TwoWay}" />
          <Setter Property="IsSelected" Value="{Binding IsSelected, Mode=TwoWay}" />
        </Style>
      </fn:NodeGraphView.ItemContainerStyle>
      <fn:NodeGraphView.ItemTemplate>
        <DataTemplate>
          <StackPanel Width="160" Background="#2D2D30">
            <TextBlock Text="{Binding Title}" Foreground="White" Margin="6,4" />
            <ItemsControl ItemsSource="{Binding Inputs}">
              <ItemsControl.ItemTemplate>
                <DataTemplate><fn:Socket Direction="Input" HorizontalAlignment="Left" /></DataTemplate>
              </ItemsControl.ItemTemplate>
            </ItemsControl>
            <ItemsControl ItemsSource="{Binding Outputs}">
              <ItemsControl.ItemTemplate>
                <DataTemplate><fn:Socket Direction="Output" HorizontalAlignment="Right" /></DataTemplate>
              </ItemsControl.ItemTemplate>
            </ItemsControl>
          </StackPanel>
        </DataTemplate>
      </fn:NodeGraphView.ItemTemplate>
      <fn:NodeGraphView.NodeContextMenu>
        <ContextMenu>
          <MenuItem Command="ApplicationCommands.Copy" />
          <MenuItem Command="fn:NodeGraphCommands.Duplicate" />
          <MenuItem Command="ApplicationCommands.Delete" />
        </ContextMenu>
      </fn:NodeGraphView.NodeContextMenu>
    </fn:NodeGraphView>
    <fn:NodeGraphMinimap x:Name="Map" Width="200" Height="140" HorizontalAlignment="Right" VerticalAlignment="Bottom" />
  </Grid>
</Window>
```

```csharp
public MainWindow()
{
    InitializeComponent();
    var vm = new GraphVM();
    var a = new NodeVM { Title = "Add", Position = new Point(0, 0) };
    a.Outputs.Add(new SocketVM { Name = "Sum", Owner = a });
    var b = new NodeVM { Title = "Print", Position = new Point(300, 0) };
    b.Inputs.Add(new SocketVM { Name = "Value", Owner = b });
    vm.Nodes.Add(a);
    vm.Nodes.Add(b);
    DataContext = vm;
    Map.Target = Editor;
}
```

`ConnectCommand` receives a `ConnectionRequest` (`Source`, `Target`, `SourceNode`, `TargetNode`, oriented output to
input). Its `CanExecute` is the connection rule and drives the drop feedback while a link is dragged.
`DisconnectCommand` receives a connection item, `DeleteNodesCommand` an `IList` of node items.

## Draw idle nodes with INodeDrawer

Every node as a control is the main cost of a large graph. Set `NodeDrawer` and `NodeLocationPath`, and the editor
creates a node's control only when it is needed (hovered, near the cursor's socket, selected, dragged, focused, kept
live, or zoomed past `RealizeZoomThreshold`). The other nodes are drawn by the drawer, and the editor hit-tests,
wires and drags them from the layout the drawer describes. Make the drawing match the template so the swap is not
visible.

```csharp
public sealed class BoxDrawer : INodeOverviewDrawer, INodeDetailDrawer
{
    private const double W = 160, Header = 24, Row = 20;
    private static readonly Brush Body = Freeze(new SolidColorBrush(Color.FromRgb(45, 45, 48)));
    private static readonly Brush Title = Freeze(new SolidColorBrush(Color.FromRgb(70, 110, 160)));

    public NodeLayout? Describe(object item)
    {
        if (item is not NodeVM n)
        {
            return null;
        }
        var sockets = new List<SocketSpec>();
        for (int i = 0; i < n.Inputs.Count; i++)
        {
            sockets.Add(new SocketSpec(n.Inputs[i], ESocketDirection.Input, new Vec(0, Header + Row * i + Row / 2), 5));
        }
        for (int i = 0; i < n.Outputs.Count; i++)
        {
            sockets.Add(new SocketSpec(n.Outputs[i], ESocketDirection.Output, new Vec(W, Header + Row * i + Row / 2), 5));
        }
        return new NodeLayout(new Vec(W, Height(n)), sockets);
    }

    public void Draw(DrawingContext dc, object item, NodeDrawContext context)
    {
        var n = (NodeVM)item;
        dc.DrawRectangle(Body, null, new Rect(0, 0, W, Height(n)));
        dc.DrawRectangle(Title, null, new Rect(0, 0, W, Header));
        if (context.DetailLevel == EDetailLevel.Full)
        {
            var text = new FormattedText(n.Title, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                new Typeface("Segoe UI"), 12, Brushes.White, context.PixelsPerDip);
            dc.DrawText(text, new Point(6, 4));
        }
    }

    public void DrawOverview(DrawingContext dc, object item, NodeDrawContext context)
    {
        var n = (NodeVM)item;
        dc.DrawRectangle(Body, null, new Rect(0, 0, W, Height(n)));
        dc.DrawRectangle(Title, null, new Rect(0, 0, W, Header));
    }

    public bool SupportsDetail(EDetailLevel level) => level == EDetailLevel.NoText;

    private static double Height(NodeVM n) => Header + Row * Math.Max(n.Inputs.Count, n.Outputs.Count) + 6;

    private static Brush Freeze(Brush b)
    {
        b.Freeze();
        return b;
    }
}
```

```csharp
Editor.NodeDrawer = new BoxDrawer();
Editor.NodeLocationPath = nameof(NodeVM.Position);
Editor.NodeSelectedPath = nameof(NodeVM.IsSelected);
```

`Describe` returns the node size and its sockets. Each `SocketSpec` anchor is relative to the node's top-left corner,
where the realized `Socket` element's center will be. Return null for items the drawer does not handle; they always
get a control. `DrawIdleNodes = true` is the alternative for nodes without a drawer: each is created once,
captured to a bitmap, and dropped.

Next: the [API guide](api.md).
