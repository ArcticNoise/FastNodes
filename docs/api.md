# API guide

Every member named here is public in `src/FastNodes.Wpf` or `src/FastNodes.Core`. The code samples are taken from a
sample project that was compiled against the library; they use the view models from
[Getting started](getting-started.md) (`NodeVM`, `SocketVM`, `ConnectionVM`, `GraphVM`). `view` is a
`NodeGraphView`.

- [Drawn nodes and detail levels](#drawn-nodes-and-detail-levels)
- [Live editors](#live-editors)
- [Events and undo](#events-and-undo)
- [Hit testing and queries](#hit-testing-and-queries)
- [Context menus](#context-menus)
- [Routed commands](#routed-commands)
- [Viewport helpers](#viewport-helpers)
- [Connection styles](#connection-styles)
- [Connection rules](#connection-rules)
- [Badges and NodeTheme](#badges-and-nodetheme)
- [Wire routing](#wire-routing)
- [Copy and paste](#copy-and-paste)
- [Custom gestures](#custom-gestures)
- [Groups](#groups)
- [Minimap](#minimap)
- [Auto layout](#auto-layout)
- [Subgraphs](#subgraphs)
- [Serialization](#serialization)
- [Performance notes](#performance-notes)

## Drawn nodes and detail levels

`NodeDrawer` (`INodeDrawer`) draws nodes that have no control; see
[Getting started](getting-started.md#draw-idle-nodes-with-inodedrawer). It needs `NodeLocationPath`;
`NodeSelectedPath` is optional.

```csharp
public interface INodeDrawer
{
    NodeLayout? Describe(object item);
    void Draw(DrawingContext dc, object item, NodeDrawContext context);
}
```

`NodeDrawContext` gives `IsSelected`, `DetailLevel` (`EDetailLevel`), `PixelsPerDip`, `Theme` (the view's
`NodeTheme`) and `IsConnected(object socketIdentity)`.

Zoomed out, text and sockets are too small to read but still cost rasterization. Two optional interfaces give the
drawer cheaper looks:

| Zoom | Drawer | Look |
|---|---|---|
| below `OverviewZoom` (default 0.16) | `INodeOverviewDrawer` | `DrawOverview(dc, item, context)`: a few shapes, no text, within the full drawing's bounds |
| from `OverviewZoom` to below `LabelZoom` (default 0.3) | `INodeDetailDrawer` with `SupportsDetail(EDetailLevel.NoText)` true | `Draw` with `context.DetailLevel == EDetailLevel.NoText` |
| otherwise | any | `Draw` with `EDetailLevel.Full` |

`EDetailLevel` has `Full`, `NoText` and `Overview`. Setting `OverviewZoom` or `LabelZoom` to 0 turns that level off.
`OverviewZoom` is the zoom below which nodes are no longer drawn as the full node (`NodeGraphView.DefaultOverviewZoom`,
0.16); `LabelZoom` defaults to `NodeGraphView.DefaultLabelZoom` (0.3). Change them at your own risk: lower values draw
and image full nodes at zooms where they are a few pixels wide, which on large graphs costs memory and long frames. Both
accept any non-negative number (positive infinity: always the reduced look); NaN or a negative value throws
`ArgumentException` and leaves the old value.
In both reduced levels hover, a near socket or a selection does not create a control. With an
`INodeOverviewDrawer`, a node not imaged yet below `LabelZoom` shows its overview look until its image is ready.

`INodeSelectionDrawer.GetSelectionDrawing(item)` returns a frozen drawing painted over the unselected drawing while
a node is selected, so a selection change redraws no node. Return the same instance for items that look alike.

When to create controls:

- `RealizeZoomThreshold`: at or above this zoom every node in view gets its control. Default: never (positive
  infinity). At your own risk: a low value creates a control per node in view. NaN or a negative value throws
  `ArgumentException`.
- `RealizeSelectedLimit` (16): selected nodes get controls while at most this many are selected.
- `RealizeLingerMs` (400): how long a node keeps its control after its last reason ends.
- `InvalidateNodeDrawing(item)` redraws one drawn item (null: all) after a change the item does not report.
- `RealizedNodeCount`, `DrawnNodeCount` report the current split.

## Background grid

| Property | Default | Meaning |
|---|---|---|
| `GridSpacing` | 0 (no grid) | world size of one cell at the base level |
| `GridBrush` | #30343C | dots, or minor lines |
| `GridStyle` | `EGridStyle.Dots` | `Dots` (original look) or `Lines` (Unreal-style) |
| `GridMajorEvery` | 8 | Lines: minor cells per major cell, 1..64. Zooming out, the minor lines fade out (GridLines.MinorOpacity) before the majors become the minors, and new minors start with the major look (GridLines.MinorPromotion), so the level change is continuous |
| `GridMajorBrush` | #3A3E48 | Lines: major (section) line color, a step brighter than the minor lines (#2A2D34 in the Playground); null = minor lines only |
| `GridLineThickness` / `GridMajorThickness` | 1 / 2 | screen pixels, constant while zooming, 0 < t <= 16 |

Dots keep the old doubling/halving to stay 16 to 64 px apart. Lines use `GridLines.MinorSpacing`: when a minor cell would be under 8 px on screen the majors become the minors (fold by `GridMajorEvery`), and it never subdivides below `GridSpacing`. Either style is one frozen tiled `DrawingBrush` (a single major cell) anchored at the world origin and drawn per viewport into the grid layer, so pan costs nothing and there is no visual per cell. The grid is always the bottom layer: its own visual under the group backgrounds, the wires and the nodes, never part of the wire bitmap, so translucent group fills cover it. The tile is rebuilt only when the zoom level or a grid property changes.

## Wire tile cache

With `ConnectionRendering.Tiles` the cached wires are drawn into tiles at one raster scale per zoom. When the zoom
settles at a new scale, the finished level for the old zoom can be kept ("parked") instead of discarded, and zooming
back puts it on screen without drawing a wire. The cache is on by default, but it does not keep every level:

| Rule | Why |
|---|---|
| Only settled levels are kept (the zoom stopped there and every tile finished). | Levels a zoom gesture passes through are never complete and rarely revisited. |
| A level at or below `OverviewZoom` is always kept. | Overview tiles span most of the graph: the most wires per tile, the slowest to rebuild. |
| A level above `OverviewZoom` is kept only if its tiles drew at least `WireTileParkMinConnections` connections (default 2000). | A level with few wires in view redraws in a frame or two; its bitmaps are not worth the memory. |
| At most `WireTileCacheLevels` levels (default 2; 0 turns the cache off). | Hard cap on count. |
| At most `WireTileCacheMegabytes` (default 256), estimated at 1 MB per 512 px tile. | Hard cap on memory. |
| Over either cap, the least recently used level goes first. | A level taken back and left again counts as newest. |
| Mid-gesture, a kept level within 4x of the wanted scale is shown instead of building an intermediate level. | A zoom back toward a kept zoom shows it stretched, and only the settle draws a sharp level if the zoom stops elsewhere. |
| Settled, a kept level is reused only within the 1% scale tolerance. | The settled view must be sharp. |

Any change to what tiles show empties the cache: a connection added or removed, a moved node, a stroke, style, router,
curvature or thickness change, or the tile grid moving after a drag. Negative values for any of the three properties
throw `ArgumentOutOfRangeException`. `ParkedTileLevelCount`, `ParkedTileBytes` and
`Diagnostics.StaticTileLevelReuses` report the cache. The policy itself is `FastNodes.Core.TileParkPolicy`.

## Live editors

A node with an inline editor needs no call to be edited: hover creates its control and focus keeps it. To keep a node
a live control for another reason, such as an animation:

```csharp
var first = vm.Nodes[0];
if (!view.SetNodeLive(first, true))
{
    Console.WriteLine($"more than {view.RealizeLiveLimit} live nodes");
}
view.SetNodeLive(first, false);
```

`SetNodeLive(item, live)` returns false when `RealizeLiveLimit` (default 16) nodes are already live. Each live node
is a full control in every frame, so keep the limit small. `IsNodeLive(item)` and `LiveNodeCount` read the state.

## Cutting wires

| Gesture / API | Effect |
|---|---|
| Ctrl+Alt+left drag from empty canvas or a wire | draws a dashed line (`CutStroke` dependency property, default orange red); on release every connection it crosses is sent to `DisconnectCommand`, all in one `UndoBatch.CutWires` batch. Escape cancels. |
| Alt+click a socket | disconnects every connection of that socket, one `UndoBatch.Disconnect` batch |
| `int CutConnections(IEnumerable<Point> worldPath)` | the cut line from code; returns how many were requested |
| `int DisconnectSocket(object socketItem)` | Alt+click from code; 0 for an unknown item |
| `InteractionOptions.CutButton` / `CutModifiers` | rebind the gesture (default `Left`, `Control \| Alt`); `CutModifiers = None` turns it off |

Core: `Graph.ConnectionsCrossing(path, results)` queries the connection index per segment and tests the routed polyline or the flattened bezier (24 steps), so the cost follows the wires near the line, not the wire count. A plain left drag is still the marquee; Ctrl+Alt+left on a socket or node is not a cut, so Alt+click on a socket still disconnects it.

## Events and undo

| Event | Args |
|---|---|
| `NodeAdded`, `NodeRemoved` | `GraphItemEventArgs.Item`, an item joined or left `ItemsSource` |
| `ConnectionAdded`, `ConnectionRemoved` | `GraphItemEventArgs.Item`, for `ConnectionsSource` |
| `DragStarted` | `NodeDragEventArgs` (`Items`, `From`, `To`, `Cancelled`); raised once a drag passes the threshold |
| `DragCompleted` | the drag ended, dropped or cancelled |
| `NodesMoved` | the drag dropped the nodes at new positions, or `AutoLayout()` moved them; not raised for a cancelled drag |
| `SelectionChanged` | read `GetSelectedItems()` and `GetSelectedConnections()` |
| `ViewportChanged` | `Zoom` or `ViewportOffset` changed |
| `GroupMoved` | `GroupMovedEventArgs` (`Group`, `Offset`) |
| `ContextRequested` | `ContextRequestedEventArgs` (`Hit`, `Screen`, `Handled`) |
| `CopyRequested`, `PasteRequested` | see [Copy and paste](#copy-and-paste) |

```csharp
view.NodesMoved += (s, e) => Console.WriteLine($"{e.Items.Count} nodes moved");
view.SelectionChanged += (s, e) => Console.WriteLine($"{view.GetSelectedItems().Count} selected");
view.ContextRequested += (s, e) =>
{
    if (e.Hit.Kind == EHitKind.Node)
    {
        Console.WriteLine($"menu for {((NodeVM)e.Hit.Node!).Title} at {e.Hit.World}");
    }
};
```

Undo stays in the view model. `UndoSink` (`IEditorUndoSink`) tells it which view-model changes belong to one
gesture: the editor calls `BeginBatch(name)` before the first change and `EndBatch()` after the last, in pairs and
never nested. `name` is one of the `UndoBatch` constants: `Move`, `Delete`, `Disconnect`, `Cut`, `Paste`,
`Duplicate`, `Connect`, `Layout`, `CreateSubgraph`, `ExpandSubgraph`, `MergeSubgraph`, `AddPort`.

```csharp
public sealed class UndoLog : IEditorUndoSink
{
    public List<string> Steps { get; } = new();
    private string? _open;

    public void BeginBatch(string name) => _open = name;

    public void EndBatch()
    {
        Steps.Add(_open!);
        _open = null;
    }
}
```

Ctrl+Z and Ctrl+Y run `UndoCommand` and `RedoCommand` with the routed command's parameter.


### Turning undo off

`IsUndoEnabled` (DP, default `true`). When `false` the view opens no `UndoSink` batches and leaves `ApplicationCommands.Undo`/`Redo` (Ctrl+Z, Ctrl+Y) unhandled, so they route on to the host's own bindings; `UndoCommand`/`RedoCommand` are not called. Every event and command (`NodesMoved`, `DisconnectCommand`, ...) still fires. A batch already open when it is switched off is still closed on the sink that opened it. The library records no history itself; undo always lives in the view model.

## Hit testing and queries

```csharp
EditorHit hit = view.HitTest(new Point(100, 100));
IReadOnlyList<object> inBox = view.NodesIn(new Rect(0, 0, 500, 500));
Rect? bounds = view.GetNodeBounds(first);
view.CenterOn(first);
view.ZoomTo(new Rect(0, 0, 1000, 800));
view.FitToSelection();
view.FitToContent();
Point world = view.ScreenToWorld(new Point(10, 10));
Point screen = view.WorldToScreen(world);
Rect visible = view.VisibleWorld;
```

- `HitTest(Point screen)` returns an `EditorHit`: `Kind` (`EHitKind.None`, `Node`, `Socket`, `Connection`), the
  matching `Node`, `Socket` or `Connection` item, and the `World` point. It uses the tolerance of a press.
- `NodesIn(Rect world)`, `GetNodeBounds(item)`, `ContentBounds`, `CopyNodeBounds(List<Rect>)`.
- `GetSocketPosition(socketItem)` is a socket's world position, or null.
- `GetSelectedItems()`, `GetSelectedConnections()`, `GetInnerConnections()` (connections whose two nodes are
  selected), `SelectAll()`, `ClearSelection()`, `DeleteSelection()`.

## Context menus

A right click without a pan raises `ContextRequested` and then opens the menu for what was hit:

| Property | Opened on | DataContext |
|---|---|---|
| `NodeContextMenu` | a node | the node item |
| `SocketContextMenu` | a socket | the socket item |
| `ConnectionContextMenu` | a connection | the connection item |
| `CanvasContextMenu` | empty canvas | inherited |

Set `e.Handled = true` in `ContextRequested` to show your own menu instead. `GetContextMenu(EditorHit)` returns the
property that applies to a hit. `LastContextWorldPoint` is the world point of the last request, for an add-node
or paste command run from the menu.

## Routed commands

`NodeGraphView` binds these commands; put them on menu items or buttons inside the view, or execute them with the
view as target.

| Command | Keys | What it does |
|---|---|---|
| `ApplicationCommands.Delete` | Delete, Backspace | `DeleteSelection()` |
| `ApplicationCommands.SelectAll` | Ctrl+A | `SelectAll()` |
| `ApplicationCommands.Copy`, `Cut` | Ctrl+C, Ctrl+X | `CopyRequested`, then `CopyCommand` / `CutCommand` with an `IList` of the selected node items |
| `ApplicationCommands.Paste` | Ctrl+V | `PasteRequested`, then `PasteCommand` with the world `Point` (the pointer, else the view center) |
| `ApplicationCommands.Undo`, `Redo` | Ctrl+Z, Ctrl+Y | `UndoCommand`, `RedoCommand` |
| `NodeGraphCommands.Duplicate` | Ctrl+D | `DuplicateCommand` with an `IList` of the selected node items |
| `NodeGraphCommands.FitToSelection` | | `FitToSelection()` |
| `NodeGraphCommands.FitToContent` | | `FitToContent()` |
| `NodeGraphCommands.ClearSelection` | | `ClearSelection()` |
| `NodeGraphCommands.AutoLayout` | Ctrl+L | `AutoLayout()`: the selection when two or more nodes are selected, else every node |
| `NodeGraphCommands.CreateSubgraph` | Ctrl+G | `CreateSubgraph()` from the selection |
| `NodeGraphCommands.ExpandSubgraph` | Ctrl+Shift+G | `ExpandSubgraph()` for each selected subgraph |
| `NodeGraphCommands.MergeIntoSubgraph` | Ctrl+Shift+M | `MergeIntoSubgraph()`: the other selected nodes into the one selected subgraph |
| `NodeGraphCommands.EnterSubgraph` | Ctrl+Enter | `EnterSubgraph()` when one subgraph is the whole selection |
| `NodeGraphCommands.ExitSubgraph` | Ctrl+Backspace | `ExitSubgraph()` |
| `NodeGraphCommands.AddSubgraphInput`, `AddSubgraphOutput` | | `AddSubgraphPort(ESocketDirection.Input / Output)` |

```csharp
NodeGraphCommands.FitToContent.Execute(null, view);
```

Cut, Paste, Duplicate, Delete, Auto layout and the subgraph edits (not Enter and Exit) run inside an undo batch.

## Viewport helpers

`Zoom` and `ViewportOffset` bind TwoWay, within `MinZoom` and `MaxZoom`. Helpers:

- `CenterOn(item)` pans so a node is centered, keeping the zoom; false for an unknown item.
- `CenterOnPoint(Point world)`.
- `ZoomTo(Rect world, double padding = 40)` fits a world rectangle.
- `FitToSelection(double padding = 40)`, false when nothing is selected; `FitToContent(double padding = 40)`.
- `ScreenToWorld`, `WorldToScreen`, `VisibleWorld`, and `ViewTransform` (read only).

## Connection styles

Connections are not elements. Style them with `ConnectionStroke`, `SelectedConnectionStroke`,
`PendingConnectionStroke`, `RejectedConnectionStroke`, `ConnectionThickness`, `Curvature`, per item with
`ConnectionStrokePath`, or per connection with an `IConnectionStyler`:

```csharp
public sealed class KindStyler : IConnectionStyler
{
    private static readonly Brush Float = Brushes.SkyBlue, Other = Brushes.Orange, Selected = Brushes.White;

    public ConnectionStyle GetStyle(object connection, bool isSelected)
    {
        var c = (ConnectionVM)connection;
        return new ConnectionStyle(isSelected ? Selected : c.Source.Kind == "float" ? Float : Other, isSelected ? 3 : 0);
    }
}
```

```csharp
view.ConnectionStyler = new KindStyler();
```

`ConnectionStyle(Brush? stroke, double thickness = 0, DashStyle? dash = null)`. The styler is called whenever
connection geometry is rebuilt, so it must be cheap, must not allocate, and must answer the same for the same inputs.
Use frozen brushes. After its answers change call `InvalidateConnectionStyles()`.

## Connection rules

`ConnectCommand.CanExecute` is the basic rule. `ConnectionValidator` (`IConnectionValidator`) adds a reason, checked
before the command:

```csharp
public sealed class KindValidator : IConnectionValidator
{
    private readonly NodeGraphView _view;

    public KindValidator(NodeGraphView view) => _view = view;

    public ConnectVerdict Validate(ConnectionRequest request)
    {
        var s = (SocketVM)request.Source;
        var t = (SocketVM)request.Target;
        if (s.Kind != t.Kind)
        {
            return ConnectVerdict.Reject($"{s.Kind} does not connect to {t.Kind}");
        }
        if (_view.GetConnectionCount(t) >= 1)
        {
            return ConnectVerdict.Reject("input already connected");
        }
        return ConnectVerdict.Allow;
    }
}
```

`ConnectVerdict.Allow` or `ConnectVerdict.Reject(reason)`. While a link is dragged over a rejected socket the
reason is in `PendingRejectReason` (bindable, read only) and the socket's `DropState` is `Rejected`. The validator
runs during the drag, so keep it cheap. `GetConnectionCount(socket)` supports max-links rules. `AllowCycles` is
true by default.

## Badges and NodeTheme

`NodeBadgeDrawer` (`INodeBadgeDrawer`) paints validation state over drawn nodes in its own layer, so a badge change
redraws no node. `GetBadge(item)` returns a drawing in node coordinates, or null. Share frozen drawings.

```csharp
public sealed class ErrorBadges : INodeBadgeDrawer
{
    private static readonly Drawing Error = MakeError();
    public HashSet<object> Failing { get; } = new();

    public Drawing? GetBadge(object item) => Failing.Contains(item) ? Error : null;

    private static Drawing MakeError()
    {
        var d = new GeometryDrawing(Brushes.Red, null, new EllipseGeometry(new Point(150, 0), 6, 6));
        d.Freeze();
        return d;
    }
}
```

```csharp
view.NodeBadgeDrawer = badges;
badges.Failing.Add(node);
view.InvalidateNodeBadge(node);   // null: ask again for every item
```

Realized nodes show their template, so bind the same state there too.

`NodeTheme` is any object, such as a palette class or a resource dictionary. Drawers read it through
`NodeDrawContext.Theme`. It is an inherited attached property, so node templates can bind to it:

```xml
<Border Background="{Binding (fn:NodeGraphView.NodeTheme).NodeBrush, RelativeSource={RelativeSource Self}}" />
```

`NodeGraphView.GetNodeTheme(element)` and `SetNodeTheme(element, value)` read and set it in code. Setting the
property redraws every drawn node once. If you change a theme object in place, call `InvalidateNodeDrawing()`.

## Wire routing

`WireRouter` (`IWireRouter`) replaces the Bezier curve with a polyline. Drawing, culling, hit-testing and the pending
link all use the returned points.

```csharp
public sealed class ElbowRouter : IWireRouter
{
    public Vec[]? Route(Vec source, Vec target)
    {
        double midX = (source.X + target.X) / 2;
        return new[] { source, new Vec(midX, source.Y), new Vec(midX, target.Y), target };
    }
}
```

Return null for the default curve. Call `InvalidateWireRoutes()` when the routes change for another reason than
moved nodes.

## Copy and paste

The editor does not know your data. Copy and Cut raise `CopyRequested` with the selected `Nodes`, the inner
`Connections` and `IsCut`; put your serialized form in `Data`. Paste raises `PasteRequested` with `WorldPoint` and
`Data`.

```csharp
view.ClipboardFormat = "MyApp.Nodes";
view.CopyRequested += (s, e) => { e.Data = Serialize(e.Nodes, e.Connections); };
view.PasteRequested += (s, e) => { if (e.Data is string text) { Deserialize(vm, text, e.WorldPoint); e.Handled = true; } };
```

With `ClipboardFormat` set, `Data` goes to and comes from the system clipboard under that format. With it null (the
default) the editor stays off the clipboard. `Handled = true` means the handler did the work: the editor skips
`CopyCommand` and `PasteCommand`, and for a cut deletes the selection as the Delete key does instead of running
`CutCommand`.

## Custom gestures

`InteractionTools` is a list of `IInteractionTool`. On each press while idle, the tools are asked in order, before the
built-in gestures; the first that accepts owns the gesture until `End`.

```csharp
public interface IInteractionTool
{
    bool TryBegin(HitResult hit, Vec world, EPointerButton button, EInputModifiers modifiers);
    void Move(Vec world);
    void End(Vec world, bool cancelled);
}
```

```csharp
public sealed class KnifeTool : IInteractionTool
{
    private readonly List<Vec> _path = new();

    public bool TryBegin(HitResult hit, Vec world, EPointerButton button, EInputModifiers modifiers)
    {
        if (button != EPointerButton.Left || (modifiers & EInputModifiers.Control) == 0 || hit.Kind != EHitKind.None)
        {
            return false;
        }
        _path.Clear();
        _path.Add(world);
        return true;
    }

    public void Move(Vec world) => _path.Add(world);

    public void End(Vec world, bool cancelled)
    {
        if (!cancelled)
        {
            _path.Add(world); // cut the connections the path crosses in the view model
        }
    }
}
```

```csharp
view.InteractionTools.Add(new KnifeTool());
```

`End` gets `cancelled = true` on Escape or lost capture. Tools draw their own feedback (for example in an adorner)
and change the view model themselves. `HitResult` is a `FastNodes.Core` struct with `Kind` and the graph id of what
was hit; convert a screen point with `view.HitTest` when you need the items.

## Reroute pins

A reroute pin is an ordinary node item that implements `IRerouteNode` (one member, `Angle`), with one input and one
output. Because it is your own view-model node, it saves, copies and pastes with the rest of your graph and drags like any node.

Template it as a mini node: a body with a background (so the whole body hit-tests and drags), a real input `Socket` on its
left edge and a real output `Socket` on its right edge, half outside like node sockets. Wires attach to those sockets and
dragging from them starts a wire as usual. Avoid decorative circles in the body: they read as sockets but only drag. The
Playground pin is 28 x 16 (`RerouteNode.Width/Height`) with 10 px sockets.

| Member | Meaning |
|---|---|
| `InsertRerouteCommand` (DP) | Runs with a `RerouteRequest` when a wire is double-clicked (left button, no modifiers). Null turns the gesture off. |
| `InsertReroute(object connectionItem, Point world)` | The same from code. Returns false when the command did not run. |
| `RerouteRequest` | `Connection`, `Source`, `Target`, `SourceNode`, `TargetNode`, `WorldPoint`, `WorldPoints` (pin centres source → target; one for a double-click, a chain from auto-layout). |
| `UndoBatch.InsertReroute` | The batch name for both. |
| `IRerouteNode.Angle` | Clockwise degrees, 0 = input left, output right. Store it in your view model (it is part of your saved graph) and raise `PropertyChanged`. |
| `NodeGraphCommands.RotateClockwise` / `RotateCounterClockwise` | Ctrl+R / Ctrl+Shift+R: turn the selected pins 15°. Disabled without a selected pin. |
| `RotateReroutes(int steps)` / `RotateReroute(IRerouteNode pin, int steps)` | The same from code (positive = clockwise); the second turns the selection when `pin` is in it. |
| Shift+wheel over a pin | One 15° step per wheel notch (fine touchpad deltas add up), wheel down = clockwise; turns the selection when the pin is selected. Does not zoom. |
| `UndoBatch.RotateReroute` | The batch name for rotation; undo restores the angles you captured. |
| `FastNodes.Core.RerouteRotation` | `StepDegrees` (15), `Rotate(angle, steps)` (snaps to the step grid, wraps to [0, 360)), `OutputHeading(angle)`, `RotateAbout(p, centre, angle)`, `WheelSteps(ref remainder, delta)`. |

Do not rotate the template yourself. The editor turns the whole pin container (its chrome, your template and both sockets)
about its centre by `Angle`, re-anchors the socket centres through that rotation, and wires leave the output along the angle and
enter the input against it (`Graph.SetSocketHeading`, `CubicBezier.Connection(source, sourceHeading, target, targetHeading, …)`).

Your command adds one pin per entry in `WorldPoints`, removes `Connection` and chains `Source → pin 1 → … → pin n → Target`.

When pins are deleted (Delete key or `DeleteNodesCommand`), the editor plans the bypass first: every output that fed a chain
of deleted pins is connected to every input that the chain fed. After `DeleteNodesCommand` runs, it sends those pairs to
`ConnectCommand` (after `ConnectionValidator`) in the same undo batch. `FastNodes.Core.RerouteBypass.Plan` is the planner.

## Zip ties

A zip tie gathers several wires and routes them through one point, side by side, at an angle. Ties are plain data that you own,
so they serialize with the rest of your model.

- `IZipTie`: `Point Position`, `double Angle` (degrees; 0 means the tie is vertical and wires pass through it left to right), and
  `IList Connections` (your connection items). Raise `INotifyPropertyChanged`, and use an `INotifyCollectionChanged` list for
  `Connections`, so the editor sees changes.
- `ZipTiesSource` (DP): your collection of ties.
- `CreateZipTieCommand` (DP) receives a `ZipTieRequest` (`Connections`, `Position`, `Angle`). Add a tie to `ZipTiesSource` to accept it.
- `RemoveZipTieCommand` (DP) receives the `IZipTie` to remove.
- Deleting a wire unties it. When a `Remove` or `Replace` on `ConnectionsSource` takes out a tied wire, the editor
  handles each tie that held it in the same call, so inside whatever undo batch did the delete:
  - fewer than 2 wires would remain: the tie goes through `RemoveZipTieCommand` (if set and `CanExecute`);
  - otherwise, or with no remove command: the wire is removed from `Connections`, unless that list is read-only or
    fixed-size (then the tie keeps the item and ignores it).
  A `Reset` (reload, level switch) does not prune; the app swaps the ties along with the wires.
- `ZipTieSpacing` (default 8) sets the gap between wires at a tie, and `ZipTieBrush` (default Gold) sets its colour.
- `ZipTieAt(Point world)` returns the tie at that world point. `ZipTieStroke(IReadOnlyList<Point> world)` does what the gesture
  does: it removes any ties the stroke crosses, or otherwise ties the wires it crosses. It returns how many ties it removed or
  wires it tied.
- Core: `Graph.SetConnectionWaypoints` / `GetConnectionWaypoints`, `ZipWaypoint`, `WaypointPath`, `ZipTieLayout`.

Gestures:
- Hold Z and left-drag across wires to tie them. The tie is centred on the stroke, and its angle is snapped to 15°.
- Z-drag across an existing tie to remove it. Double-clicking a tie also removes it.
- Drag a tie to move it. Shift-drag rotates it in 15° steps.
- Ties follow node drags live. A tie is carried when every wire it holds has both ends on dragged nodes; then it moves by
  the drag offset, and a cancelled drag puts it back. Any other tie on a dragged wire stays put while its wires are re-planned.
  Only ties on the dragged nodes' wires are touched each frame. Property changes on ties are coalesced into one refresh per frame.

Undo batches: `AddZipTie`, `RemoveZipTie`, `MoveZipTie`.

## Groups

`GroupsSource` is a list of your group objects; `GroupDrawer` (`INodeGroupDrawer`) gives each one's world bounds and
draws its frame below the connections.

```csharp
public sealed class GroupVM
{
    public Rect Bounds { get; set; }
    public string Title { get; set; } = "";
}

public sealed class FrameDrawer : INodeGroupDrawer
{
    private static readonly Pen Edge = new Pen(Brushes.Gray, 1);

    public Rect GetBounds(object group) => ((GroupVM)group).Bounds;

    public Drawing? Draw(object group, Rect bounds) => new GeometryDrawing(null, Edge, new RectangleGeometry(bounds));
}
```

```csharp
view.GroupDrawer = new FrameDrawer();
view.GroupsSource = groups;
view.GroupMoved += (s, e) => { var g = (GroupVM)e.Group; g.Bounds = Rect.Offset(g.Bounds, e.Offset); view.InvalidateGroups(); };
```

Dragging the top band of a frame (`GroupHeaderHeight`, world units) drags the nodes fully inside it, then raises
`GroupMoved`; the view model moves the group. A frame with no nodes inside drags on its own. `GetGroupNodes(group)`
and `GroupHeaderAt(Point world)` query groups. Call `InvalidateGroups()` after bounds or looks change.

## Minimap

```xml
<fn:NodeGraphMinimap Target="{Binding ElementName=Editor}" Width="200" Height="140" />
```

`NodeGraphMinimap` shows node boxes and the visible area; click or drag to pan. Properties: `Target`, `NodeBrush`,
`Background`, `ViewportPen`. Node boxes rebuild after nodes are added, removed, dragged or resized by their containers; call `Refresh()` after
other edits, such as moving nodes from code. `MinimapToWorld(Point)`, `PanTo(Point)` and `WorldArea` map between
the two.

## Auto layout

```csharp
view.AutoLayout();                       // every node, keeps the content's top-left corner
view.AutoLayout(selectedOnly: true);     // only the selection, placed at its old top-left corner
view.AutoLayout(options: new LayoutOptions { LayerSpacing = 120, NodeSpacing = 20 });
```

`AutoLayout` arranges nodes in layers so that connections flow left to right (Sugiyama style):

1. Cycles are broken by reversing back edges found by a depth-first walk; self loops are ignored.
2. Layers come from the longest path; a source node moves right to just before its nearest successor.
3. Barycenter sweeps (down, then up; `LayoutOptions.Sweeps`, default 4) reorder each layer, and the order with the
   fewest crossings between adjacent layers is kept.
4. Each layer becomes a column as wide as its widest node plus `LayerSpacing` (default 80). Inside a column, nodes
   keep their order and at least `NodeSpacing` (default 30) between them, and move toward the mean height of their
   neighbors. Nodes never overlap.

Edges that span several layers get no dummy nodes, so a long wire can pass behind a node in a middle column. The
result depends only on the node sizes, the connections and the node order in `ItemsSource`; the same graph gives
the same layout. With `selectedOnly`, only connections among the selected nodes count and the result can cover
unselected nodes.

The location writes form one `UndoBatch.Layout` batch on `UndoSink`, go through the same paths as a drag (container
`Location` and `NodeLocationPath`), and raise `NodesMoved` with the old and new positions. `AutoLayout` returns
false when fewer than two nodes take part.

The algorithm is also available without a view: `LayeredLayout.Arrange(sizes, edges, options)` in FastNodes.Core
takes node sizes and `LayoutEdge(source, target)` index pairs and returns top-left positions starting at (0, 0).

Measured on the development PC (Release, median of 5 calls after a warm-up, SyntheticGraph):

| Graph | `LayeredLayout.Arrange` |
|---|---|
| 500 nodes / 5 000 links | 1.6 ms |
| 10 000 nodes / 100 000 links | 32.3 ms |

`NodeGraphView.AutoLayout()` with drawn nodes, including the location writes, one call: 8.8 ms for 500 nodes /
998 links and 152 ms for 10 000 nodes / 19 998 links.


### Algorithms

`LayoutOptions.Algorithm` (`EAutoLayoutAlgorithm`) picks what `AutoLayout` and Ctrl+L do. Ctrl+L uses the `AutoLayoutOptions` DP;
null means the defaults. The planner is pure Core: `AutoLayoutPlanner.Plan(sizes, edges, options)` returns a `LayoutPlan` with
`Positions`, `Reroutes` (`LayoutReroute`: edge index, plus `Points`, the pin centres from source to target) and `Ties` (`LayoutTie`: edge indices, centre, angle).

| Value | What it does |
|---|---|
| `Layered` (default) | `LayeredLayout`, as before. |
| `LayeredWithReroutes` | Gives every forward edge that skips layers a chain of pins, two per skipped layer, at that column's left and right edges. The height is the gap nearest the straight line from source to target, at least half a `NodeSpacing` from every node in the column. Inside a column the wire runs straight and horizontal; it bends only in the empty gaps between columns, so it crosses no node between its end layers. Pins of different edges in the same column are stacked at least `LayoutOptions.RerouteSpacing` (default 20) apart; each edge takes the free height nearest its line, in edge order. |
| `LayeredWithZipTies` | Suggests zip ties for bundles of forward edges between the same two layers. A bundle is sorted by height and each run of at least `ZipTieMinWires` (default 3) wires is tried as one tie. The tie sits in the middle of the gap after the source layer, at the run's mean height. Its `Angle` is the wires' mean heading (`ZipTieLayout.AngleFor`, snapped to 15°), so the tie lies across the bundle. The planner draws each wire through the tie with `LayoutOptions.Curvature` and `ZipTieSpacing`. If any wire would enter a node, it splits the run at its widest height gap and tries both halves; a part with fewer than `ZipTieMinWires` wires gets no tie. Tied wires therefore never cross nodes. Skip-layer bundles in this mode usually get no tie, because the wires pass through the skipped columns. |
| `LayeredWithReroutesAndZipTies` | Both. A rerouted edge is never tied, because the pin replaces it with two wires. |
| `Grid` | Square-ish grid of equal cells in node order; edges are ignored. |

Auto-layout is idempotent with pins in the graph. `NodeGraphView.AutoLayout` marks the `IRerouteNode` items and passes
them with the current positions to `AutoLayoutPlanner.Plan(sizes, edges, options, reroutes, current)`. Each chain of pins
counts as the one logical edge it carries (a pin that fans out is on several), so the layering never sees pins and a second
run lays the nodes out exactly as the first. The existing pins are put back on the slots the planner picks for their edge
(chains between the same two nodes take the nearest slot), and those slots are reserved as obstacles, so no node lands on a
pin and no new pins are added to that edge. Extra pins, or pins on an edge that no longer skips a layer, go evenly on the
straight run into the gap before the target's layer; pins on no edge between nodes keep their place. The layout's
top-left is the nodes' top-left, without pins. This works with every layered algorithm, including `Layered`.

`NodeGraphView.AutoLayout` copies the options and fills in `Curvature` and `ZipTieSpacing` from the view. Suggestions go through `CreateZipTieCommand` (ties first), then `InsertRerouteCommand` with one `RerouteRequest` per edge whose `WorldPoints` lists the chain, inside the same `Layout` undo batch.
When a command is unset, or refuses, that suggestion is skipped.

## Subgraphs

A subgraph (meganode) is a node with a graph inside. Its sockets are boundary sockets: inside, each one is a named
boundary node with one socket of the opposite direction, so a subgraph input is a node with one output inside.

The editor shows one level at a time and works out what changes; the view model owns the levels and makes the
changes. Set `SubgraphHost` to an `ISubgraphHost`; with it null (the default) the subgraph commands are off.

```csharp
view.SubgraphHost = mySubgraphs;
view.CreateSubgraph();              // Ctrl+G: the selection becomes one subgraph
view.MergeIntoSubgraph();           // Ctrl+Shift+M: the other selected nodes move into the selected subgraph
view.ExpandSubgraph();              // Ctrl+Shift+G: the selected subgraph's nodes go back into this level
view.AddSubgraphPort(ESocketDirection.Input); // an unconnected socket on the subgraph being shown
view.EnterSubgraph();               // Ctrl+Enter: show the inside of the selected subgraph
view.ExitSubgraph();                // Ctrl+Backspace: back to the parent, with the viewport it had
```

The editor reads the shown level's connections from `ConnectionsSource`, turns them into `GraphLink`s, and hands the
host a plan from `SubgraphPlanner` (Core, no WPF):

| Call | Plan | What the host does |
|---|---|---|
| `CreateSubgraph(plan, bounds)` | `CollapsePlan`: `Nodes`, `Inside` links, `Removed` crossing links, `Ports` | makes the subgraph, moves `Nodes` and `Inside` in, removes `Removed`, and for each `SubgraphPort` adds a socket plus a boundary node, links `Outer` to the socket outside and the boundary node to `Inner` inside |
| `ExpandSubgraph(sub, plan)` | `ExpandPlan`: `Removed`, `Outside` inner links to keep, `Added` bridged links | removes the subgraph and `Removed`, moves the inner nodes (not the boundary nodes) and `Outside` out, adds `Added` |
| `MergeIntoSubgraph(sub, plan)` | `MergePlan`: `Nodes`, `Inside`, `Removed`, `Added` inner links, `Dropped` ports, new `Ports` | moves `Nodes` and `Inside` in, removes `Removed`, adds `Added` inside, removes `Dropped`, adds `Ports` as for a collapse |

Ports: one input per distinct outside source that feeds the selection, one output per inside source that feeds the
outside. A merge reuses the input an outside source already feeds, and drops a port whose outer links all moved
inside. `GetPorts` reports a subgraph's sockets as `PortBinding`s (outer socket, inner boundary socket, direction),
`GetInnerLinks` its inner connections, `GetSocketNode` the node a socket item belongs to.

Collapse then expand gives back the same topology: every original connection, no boundary nodes. That holds after
merges and for nested subgraphs too (`SubgraphPlannerTests`). Each edit is one undo batch; entering and exiting are
navigation, not undo steps. Copy and paste, validators and serialization work per level as before: the level shown is
an ordinary `ItemsSource` and `ConnectionsSource`, and a subgraph is an ordinary node item that serializes with its
inner level in the view model. The Playground has a full host (`SubgraphController`) with snapshot undo and a
breadcrumb.

## Serialization

FastNodes has no file format. The graph is your view model: save and load `Nodes`, `Connections` and groups with any
serializer, and the editor follows `ItemsSource`, `ConnectionsSource` and `GroupsSource` changes. To save the view,
store `Zoom` and `ViewportOffset`. Copy and paste use the same view-model serialization through `CopyRequested`
and `PasteRequested`.

## Performance notes

- Use an `INodeDrawer` for large graphs. Add `INodeOverviewDrawer` and `INodeDetailDrawer` so zoomed-out nodes skip
  text, and `INodeSelectionDrawer` so selection changes redraw no node.
- Keep drawers, stylers, validators and routers cheap and allocation-free. Return shared frozen brushes, pens and
  drawings.
- Keep node templates flat: each element is paid for once per realized node. Keep `RealizeLiveLimit` and
  `RealizeSelectedLimit` small.
- `CullNodes`, `CacheNodes`, `ConnectionRendering` (`EConnectionRenderFeatures`) and `PaceLoad` control the render
  paths; the defaults turn them on. See the Performance section of the [README](../README.md#performance) for how
  they work.
- `Diagnostics`, `DrawnConnectionCount`, `VisibleNodeCount`, `PendingNodeCount` and
  `LastConnectionRenderMilliseconds` help you measure your own app. Measured numbers for the library are in
  `docs/bench` and in the output of `verify/run-verification.ps1`.

## License

FastNodes is source-available under the custom [FastNodes License](../LICENSE): MIT-based, free to use in
commercial applications, but the library itself may not be sold. See the README's License section.
