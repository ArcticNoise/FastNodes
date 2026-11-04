# FastNodes.Wpf

A fast node editor control for WPF. Bring your own view models, templates, styles and animations.

* One assembly, targets `net48` and `net8.0-windows`. No dependencies.
* Connections are drawn as batched `StreamGeometry` on two `DrawingVisual` layers, not as elements.
* Viewport culling for connections (uniform grid spatial index) and, optionally, for nodes.
* One `MatrixTransform` for pan and zoom. Wheel zoom keeps the point under the cursor fixed.
* Interaction (drag, connect, disconnect, rubber band, pan, zoom, keys) is a platform neutral state machine in `FastNodes.Core`, covered by unit tests.
* Idle nodes can be drawn instead of created as controls (`INodeDrawer`), with cheaper looks when zoomed out.

## Documentation

* [Getting started](docs/getting-started.md): install, build, a first editor, a node drawer.
* [API guide](docs/api.md): detail levels, live editors, events and undo, hit testing, context menus, commands,
  viewport, connection styling and validation, badges and themes, wire routing, copy and paste, custom tools,
  groups, minimap, auto layout, subgraphs, serialization, performance notes.

## Layout

```
src/FastNodes.Core        platform neutral model: geometry, viewport math, bezier, spatial index, graph store, interaction state machine
src/FastNodes.Wpf         the WPF control (compiles Core sources in, ships one dll); Themes/Generic.xaml
tests/FastNodes.Core.Tests  xUnit, runs anywhere
tests/FastNodes.Wpf.Tests   xUnit, binding and template tests, Windows only
bench/FastNodes.Bench     BenchmarkDotNet micro benchmarks of the core
samples/FastNodes.Demo    demo app: several node types, 100/1000 and 500/5000 presets, FPS overlay, scripted scenario
verify/run-verification.ps1   Windows: build, test, scenario, screenshots, MP4, perf log
scripts/build.ps1         restore + build the solution (-Configuration Release|Debug, Release by default)
scripts/run-playground.ps1  build the Playground sample and launch it
```

## Use it

Reference the package (`dotnet pack src/FastNodes.Wpf -c Release`) or the project.

```xml
<Window xmlns:fn="https://github.com/fastnodes/wpf">
  <fn:NodeGraphView ItemsSource="{Binding Nodes}"
                 ConnectionsSource="{Binding Connections}"
                 ConnectionSourcePath="Source"
                 ConnectionTargetPath="Target"
                 ConnectionStrokePath="Stroke"
                 ConnectCommand="{Binding ConnectCommand}"
                 DisconnectCommand="{Binding DisconnectCommand}"
                 DeleteNodesCommand="{Binding DeleteNodesCommand}">
    <fn:NodeGraphView.ItemContainerStyle>
      <Style TargetType="fn:NodeContainer" BasedOn="{StaticResource {x:Type fn:NodeContainer}}">
        <Setter Property="Location" Value="{Binding Position}" />
        <Setter Property="IsSelected" Value="{Binding IsSelected}" />
      </Style>
    </fn:NodeGraphView.ItemContainerStyle>
    <fn:NodeGraphView.ItemTemplate>
      <DataTemplate>
        <StackPanel Width="160">
          <TextBlock Text="{Binding Title}" />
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
  </fn:NodeGraphView>
</Window>
```

```csharp
public class NodeVM : INotifyPropertyChanged   // any class; no library base type
{
    public string Title { get; set; }
    public Point Position { get; set; }        // raise PropertyChanged; bound TwoWay by the container
    public bool IsSelected { get; set; }
    public ObservableCollection<SocketVM> Inputs { get; } = new();
    public ObservableCollection<SocketVM> Outputs { get; } = new();
}
public class SocketVM { public string Name { get; set; } }
public class ConnectionVM { public SocketVM Source { get; init; } public SocketVM Target { get; init; } public Brush Stroke { get; init; } }

public class GraphVM
{
    public ObservableCollection<NodeVM> Nodes { get; } = new();
    public ObservableCollection<ConnectionVM> Connections { get; } = new();
    // CanExecute is the connection rule. Execute adds the connection item.
    public ICommand ConnectCommand => new RelayCommand<ConnectionRequest>(
        r => Connections.Add(new ConnectionVM { Source = (SocketVM)r.Source, Target = (SocketVM)r.Target }),
        r => r is not null && r.SourceNode != r.TargetNode);
    public ICommand DisconnectCommand => new RelayCommand<ConnectionVM>(c => Connections.Remove(c));
}
```

A `Socket`'s identity is its `DataContext` (or `Item` if set). Connection items point at those socket objects through `ConnectionSourcePath` and `ConnectionTargetPath` (dotted paths work). The editor orients every connection output to input.

## Public API

The [API guide](docs/api.md) covers each feature with examples. Summary:

`NodeGraphView : ItemsControl`

| Group | Members |
|---|---|
| Data | `ItemsSource`, `ItemTemplate`, `ItemTemplateSelector`, `ItemContainerStyle` (inherited); `ConnectionsSource`, `ConnectionSourcePath`, `ConnectionTargetPath`, `ConnectionStrokePath` |
| Look | `ConnectionStroke`, `SelectedConnectionStroke`, `PendingConnectionStroke`, `RejectedConnectionStroke`, `ConnectionThickness` (world units), `Curvature`, `SelectionFill`, `SelectionStroke`, `GridSpacing` (0 = no grid), `GridBrush` (dot fill), `Background`, `Template` |
| View | `Zoom`, `ViewportOffset` (both TwoWay), `MinZoom`, `MaxZoom`, `ViewTransform` (read only, bind a grid brush to it), `FitToContent()`, `ScreenToWorld()`, `WorldToScreen()`, `VisibleWorld` |
| Behaviour | `ConnectCommand` (parameter `ConnectionRequest`, CanExecute is the rule and drives live drop feedback), `DisconnectCommand` (connection item), `DeleteNodesCommand` (list of node items), `AllowCycles`, `GridSnap`, `CullNodes`, `CacheNodes`, `NodeCacheMaxScale`, `ConnectionRendering` (flags: `Cache`, `Batch`, `LiveDragLayer`, `RigidDrag`, `GridLayer`, `SplitCached`, `Tiles`; default `All`), `WireTileCacheLevels` (2), `NodeGraphView.MaxCachePixels` (static, default 4096), `PaceLoad` (default on), `NodeGraphView.NodeCacheChangesPerFrame` (static, default 16), `NodeGraphView.ZoomSettleDelay` and `NodeGraphView.DragMergeDelay` (static) |
| Selection | `SelectAll()`, `ClearSelection()`, `NodeContainer.IsSelected` |
| Drawn nodes | `NodeDrawer`, `NodeLocationPath`, `NodeSelectedPath`, `DrawIdleNodes`, `OverviewZoom` (0.16), `LabelZoom` (0.3), `RealizeZoomThreshold`, `RealizeLingerMs`, `RealizeSelectedLimit`, `InvalidateNodeDrawing()`, `SetNodeLive()`, `IsNodeLive()`, `RealizeLiveLimit`, `LiveNodeCount`, `RealizedNodeCount`, `DrawnNodeCount` |
| Decor | `NodeTheme` (inherited attached), `NodeBadgeDrawer`, `InvalidateNodeBadge()`, `ConnectionStyler`, `InvalidateConnectionStyles()`, `WireRouter`, `InvalidateWireRoutes()`, `GroupsSource`, `GroupDrawer`, `GroupHeaderHeight`, `InvalidateGroups()` |
| Rules and undo | `ConnectionValidator`, `PendingRejectReason`, `GetConnectionCount()`, `UndoSink`, `CopyCommand`, `CutCommand`, `PasteCommand`, `DuplicateCommand`, `UndoCommand`, `RedoCommand`, `ClipboardFormat`, `DeleteSelection()` |
| Query | `HitTest()`, `NodesIn()`, `GetNodeBounds()`, `ContentBounds`, `CopyNodeBounds()`, `GetSelectedItems()`, `GetSelectedConnections()`, `GetInnerConnections()`, `GetGroupNodes()`, `GroupHeaderAt()`, `GetContextMenu()`, `LastContextWorldPoint`, `InteractionTools` |
| Layout | `AutoLayout(selectedOnly, options)`, `NodeGraphCommands.AutoLayout` (Ctrl+L), `LayoutOptions`; Core: `LayeredLayout.Arrange()` |
| Subgraphs | `SubgraphHost` (`ISubgraphHost`), `CreateSubgraph()`, `ExpandSubgraph()`, `MergeIntoSubgraph()`, `AddSubgraphPort()`, `EnterSubgraph()`, `ExitSubgraph()` and their `NodeGraphCommands`; Core: `SubgraphPlanner` |
| Viewport helpers | `CenterOn()`, `CenterOnPoint()`, `ZoomTo()`, `FitToSelection()`, `FitToContent()` |
| Diagnostics | `NodeCount`, `ConnectionCount`, `DrawnConnectionCount`, `LiveConnectionCount`, `VisibleNodeCount`, `PendingNodeCount`, `LastConnectionRenderMilliseconds`, `Mode`, `GetSocketPosition(socketItem)`, `Diagnostics` (layout, arrange, socket and render counters; `Snapshot()`, `Reset()`) |

`NodeContainer : ContentControl` has `Location` (TwoWay), `IsSelected` (TwoWay), `IsDragging` (read only), visual states `Selected/Unselected` and `Dragging/Idle`, and `InvalidateSocketAnchors()` for layouts that move sockets without re-arranging them.

`Socket : Control` has `Direction` (`Input`/`Output`), `Item`, `IsConnected` and `DropState` (`None`/`Allowed`/`Rejected`), all usable in triggers.

## Input

| Gesture | Action |
|---|---|
| Left drag on node | move node (moves the whole selection if it is selected) |
| Ctrl / Shift click | toggle / add to selection |
| Left drag on empty space | rubber band select (Shift adds) |
| Left drag from socket | connect, drop on a compatible socket |
| Alt click socket or connection | disconnect |
| Click connection, then Delete | disconnect |
| Delete / Backspace | delete selected nodes via `DeleteNodesCommand` |
| Ctrl+A, Escape | select all, cancel the current gesture |
| Ctrl+L | auto layout (the selection, or every node) |
| Ctrl+G, Ctrl+Shift+G, Ctrl+Shift+M | collapse the selection into a subgraph, expand it, merge more nodes into it |
| Ctrl+Enter, Ctrl+Backspace | enter the selected subgraph, go back to its parent |
| Right or middle drag | pan |
| Wheel | zoom around the cursor |

## Styling connections

Connections are not elements, by design: thousands of `Path` elements are the main cost in WPF node editors. Style them through the editor properties above, through Style triggers on the editor, and per connection through `ConnectionStrokePath` (any `Brush`, frozen brushes are fastest, animated brushes work).

## Performance

Core micro benchmarks (Linux, .NET 8, BenchmarkDotNet) are in `docs/bench`. The `Allocated` column of each report is the measured allocation per call.
Real frame times need Windows. Run `verify/run-verification.ps1`; it writes `perf-summary.md` with explicit budgets.

What keeps frames cheap:

- Pan and zoom change one `MatrixTransform`. No node is measured or arranged.
- Moving a node arranges only that node. The node panel does not re-arrange its other children.
- Socket positions are cached relative to their node and recomputed only when the node's layout changes.
- Nodes render through a `BitmapCache` at the current zoom (`CacheNodes`). A zoom-in re-renders it mid-gesture at 1.5 times the new zoom (capped at `NodeCacheMaxScale`), so the settle may not need another. After zooming settles it is refreshed if the zoom went out by more than 40%. Visible nodes switch to a new cache within a per-frame cost budget (`NodeCacheChangesPerFrame` nodes, fewer when they are large on screen), during the gesture too. Hidden nodes keep their old cache until they show. Nodes cache at any visible count by default (`NodeCacheMinVisible` 0). `Diagnostics.LastNodeSharpMs` is the time from the last zoom step until every visible node was sharp again.
- Connections are drawn into 512 px tiles anchored to the world origin, at the current zoom (`EConnectionRenderFeatures.Tiles`). Tiles in view draw first; the margin follows at about `StaticTileFrameBudget` connections a frame, never in a frame that also re-caches nodes. Mid-zoom the old tile level stays under the new one until the new one covers the view. Without `Tiles`, connections are drawn into one bitmap that covers the view plus a margin, at most `MaxCachePixels` per edge. The grid has its own bitmap of the same kind, so a connection change does not redraw it. Pan and zoom move both bitmaps. Each is redrawn when the view leaves it, mid-zoom once it is stretched twice, and at the new zoom once zooming has settled for `ZoomSettleDelay`.
- Connections are batched into one geometry per stroke brush and thickness, except in cached layers while `SplitCached` is set: there each connection is its own drawing. Compare both settings with the `ablate_nosplit_*` verification phases.
- While nodes are dragged, only their connections redraw, in a separate layer. Connections with both ends on moving nodes are drawn once and moved with a transform; only those crossing the selection edge redraw per step. The rest stay in the cached bitmap. After the drop they merge back into it once the editor has been idle for `DragMergeDelay`.
- A load of more than 64 nodes (`PaceLoad`) shows 64 in its first frame and the rest over the next frames, those in view first. `PendingNodeCount` is 0 once all are shown. Their connections appear with them.
- Keep node templates flat. Each element in a node template is paid for once per node.
- Over Remote Desktop, .NET 8 renders WPF in software unless the app sets
  `<RuntimeHostConfigurationOption Include="Switch.System.Windows.Media.EnableHardwareAccelerationInRdp" Value="true" />`.
  The demo sets it. It is an application setting, so a library cannot set it for you.
- A tiled grid brush with a scaling `Transform` is re-rasterized at every zoom step. The demo resizes the tile instead.

## Verify on Windows

```powershell
# from the repo root, on a Windows machine with the .NET 8 SDK
powershell -ExecutionPolicy Bypass -File verify/run-verification.ps1            # Windows PowerShell 5.1
pwsh -File verify/run-verification.ps1                                         # or PowerShell 7
pwsh -File verify/run-verification.ps1 -SkipVideo                              # no ffmpeg
```

Do not touch the mouse while it runs. The scenario uses real OS input.
Outputs: `perf-summary.md`, `summary.csv`, `measure/` (log, perf.csv, screenshots), `fastnodes-demo.mp4`
(only the demo's monitor, 20 fps, at most 1080 lines, kept under 25 MB) and `artifacts-small.zip` (everything except the video, under 25 MB; screenshots over 3 MB go in as JPEG, the PNGs stay in the output folder). The video pass logs its timings as `VIDEO-TIMING`, not as budgets.
A failing stage does not stop the run. The script ends with a summary table (also in `artifacts/summary.csv`)
and exits 1 if any stage failed. Only a failed build stops it early.
`measure/frames.csv` has one row per frame of the measured phases. `node_sharp_ms` is set on the frame a zoom wait ended.
`perf.csv` adds `node_sharp_max_ms`, `node_soft_at_end_ms` and `gesture_rescales` per phase. Zoom phases must show nodes sharp within 300 ms.

## Diagnose UI Automation clients on a PC

`verify/uia-diagnose.ps1` finds which programs on a Windows PC act as UI Automation clients.
It is read-only and needs no admin rights. It does not need the repo or the .NET SDK, so copy the one file to the PC.

```powershell
powershell -ExecutionPolicy Bypass -File uia-diagnose.ps1            # report
powershell -ExecutionPolicy Bypass -File uia-diagnose.ps1 -Bisect    # then close programs one by one yourself
powershell -ExecutionPolicy Bypass -File uia-diagnose.ps1 -SelfTest  # checks the script's own row handling, exit 0 = pass
```

It lists processes with UIA or MSAA modules loaded, known assistive and automation programs, accessibility settings,
input services, and UIA-related crashes in the event log. A child process opens a WPF window with 2000 TextBlocks and
reports `AutomationPeer.ListenerExists` for each event. It writes `uia-diag-<machine>-<timestamp>/` with `summary.md`
(the verdict comes first) and a zip. The user name in paths is replaced with `%USERNAME%`.
If the probe fails, the child's stderr, stdout and last stage are in the console, `summary.md` and `probe.json`.
The probe child gets its code through `-EncodedCommand`, so a downloaded copy (Mark of the Web) or the execution policy does not block it. `-Bisect` never falls back to an in-process probe, because WPF listener flags can stay on inside one process.

## Culture

Text that a program reads back (`scenario.log`, `perf.csv`, every `ToString` in the library) is written with
`CultureInfo.InvariantCulture`, so a comma-decimal locale such as ru-RU produces the same files as en-US.
The build enforces this. `.editorconfig` makes CA1304, CA1305, CA1307, CA1309, CA1310, CA1311 and the Meziantou
culture rules (MA0011, MA0074, MA0075, MA0076, including inside `ToString` overrides) errors.
The Core test assembly runs under ru-RU on every machine and fails if the runtime has no real culture data.
UI text in the demo (the FPS overlay, node titles) uses `CultureInfo.CurrentCulture` on purpose.

## License

FastNodes is source-available under the [FastNodes License](LICENSE) (MIT-based, Copyright (c) 2026 Vitaly Chernyshev).
It is not an OSI-approved open source license.

- You may use, copy, modify, fork, build and distribute it, including inside commercial applications and products.
- You may not sell the library itself (or a modified version or fork): no paid standalone library, SDK, component or
  asset package, and no licensing it for a fee. Distribute it free of charge, or as an integrated part of a larger
  application whose primary value is not FastNodes.
- No warranty. The LICENSE file is the binding text.

## Contributing

External pull requests and contributions are not accepted; the project is developed by its authors only.
Forks are welcome under the terms of the license.
