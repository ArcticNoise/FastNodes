using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using FastNodes.Demo;

namespace FastNodes.Playground
{
    /// <summary>
    /// Opt-in showcases of the editor extension points. Every demo is off by default and switching one off restores the
    /// editor's defaults, so the stress presets measure the plain editor.
    /// </summary>
    public sealed class PlaygroundDemos
    {
        private readonly NodeGraphView _editor;
        private readonly TextBlock _log;
        private readonly NodeGraphMinimap _minimap;
        private readonly Queue<string> _lines = new Queue<string>();
        private readonly GroupDrawer _groups = new GroupDrawer();
        private int _added;
        private int _removed;

        public PlaygroundDemos(NodeGraphView editor, TextBlock log, NodeGraphMinimap minimap)
        {
            _editor = editor;
            _log = log;
            _minimap = minimap;
        }

        public void Set(string demo, bool on)
        {
            switch (demo)
            {
                case "Events": SetEvents(on); break;
                case "Menu": SetMenu(on); break;
                case "Styler": _editor.ConnectionStyler = on ? new Styler() : null; break;
                case "Validator": _editor.ConnectionValidator = on ? new Validator() : null; break;
                case "Badges": _editor.NodeBadgeDrawer = on ? new Badges() : null; break;
                case "Theme": _editor.NodeTheme = on ? ThemeFill : null; break;
                case "Groups": SetGroups(on); break;
                case "Minimap": SetMinimap(on); break;
                case "GridLines": SetGridLines(on); break;
                default: break;
            }
        }

        private static readonly Brush ThemeFill = Freeze(new SolidColorBrush(Color.FromRgb(0x24, 0x33, 0x2E)));

        private static T Freeze<T>(T f) where T : Freezable
        {
            f.Freeze();
            return f;
        }

        // ---- events log ----

        private void SetEvents(bool on)
        {
            _log.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            if (on)
            {
                _editor.DragCompleted += OnDragCompleted;
                _editor.SelectionChanged += OnSelectionChanged;
                _editor.NodeAdded += OnNodeAdded;
                _editor.NodeRemoved += OnNodeRemoved;
                _editor.ConnectionAdded += OnConnectionAdded;
                _editor.ContextRequested += OnContextLogged;
                _editor.GroupMoved += OnGroupLogged;
                Log("events log on");
            }
            else
            {
                _editor.DragCompleted -= OnDragCompleted;
                _editor.SelectionChanged -= OnSelectionChanged;
                _editor.NodeAdded -= OnNodeAdded;
                _editor.NodeRemoved -= OnNodeRemoved;
                _editor.ConnectionAdded -= OnConnectionAdded;
                _editor.ContextRequested -= OnContextLogged;
                _editor.GroupMoved -= OnGroupLogged;
            }
        }

        private void OnDragCompleted(object? sender, NodeDragEventArgs e) =>
            Log(string.Create(CultureInfo.InvariantCulture, $"drag {(e.Cancelled ? "cancelled" : "completed")}: {e.Items.Count} node(s)"));

        private void OnSelectionChanged(object? sender, EventArgs e) =>
            Log(string.Create(CultureInfo.InvariantCulture, $"selection: {_editor.GetSelectedItems().Count} node(s)"));

        // Adds and removes arrive per item during a preset load, so they are counted and logged once per dispatcher pass.
        private void OnNodeAdded(object? sender, GraphItemEventArgs e) => Count(ref _added);

        private void OnNodeRemoved(object? sender, GraphItemEventArgs e) => Count(ref _removed);

        private int _connsAdded;

        private void OnConnectionAdded(object? sender, GraphItemEventArgs e) => Count(ref _connsAdded);

        private void Count(ref int counter)
        {
            if (_added + _removed + _connsAdded == 0)
            {
                _editor.Dispatcher.BeginInvoke(new Action(FlushCounts), System.Windows.Threading.DispatcherPriority.Background);
            }
            counter++;
        }

        private void FlushCounts()
        {
            Log(string.Create(CultureInfo.InvariantCulture, $"+{_added} / -{_removed} node(s), +{_connsAdded} connection(s)"));
            _added = _removed = _connsAdded = 0;
        }

        private void OnContextLogged(object? sender, ContextRequestedEventArgs e) =>
            Log(string.Create(CultureInfo.InvariantCulture, $"context on {e.Hit.Kind} at {e.Hit.World.X:F0}, {e.Hit.World.Y:F0}"));

        private void OnGroupLogged(object? sender, GroupMovedEventArgs e) =>
            Log(string.Create(CultureInfo.InvariantCulture, $"group moved by {e.Offset.X:F0}, {e.Offset.Y:F0}"));

        private void Log(string line)
        {
            _lines.Enqueue(line);
            while (_lines.Count > 10)
            {
                _lines.Dequeue();
            }
            _log.Text = string.Join("\n", _lines);
        }

        // ---- context menu ----

        private void SetMenu(bool on)
        {
            if (on)
            {
                _editor.ContextRequested += OnContextMenu;
            }
            else
            {
                _editor.ContextRequested -= OnContextMenu;
            }
        }

        private void OnContextMenu(object? sender, ContextRequestedEventArgs e)
        {
            var menu = new ContextMenu();
            if (e.Hit.Node is NodeViewModel node)
            {
                menu.Items.Add(Item("Center on " + node.Title, () => _editor.CenterOn(node)));
                if (node is RerouteNode pin)
                {
                    menu.Items.Add(Item("Rotate 15° clockwise\tCtrl+R", () => _editor.RotateReroute(pin, 1)));
                    menu.Items.Add(Item("Rotate 15° counter-clockwise\tCtrl+Shift+R", () => _editor.RotateReroute(pin, -1)));
                }
                if (_editor.DataContext is MainViewModel vm)
                {
                    menu.Items.Add(Item("Delete", () => vm.DeleteNodesCommand.Execute(new[] { node })));
                }
            }
            menu.Items.Add(Item("Fit to content", () => _editor.FitToContent()));
            menu.PlacementTarget = _editor;
            menu.IsOpen = true;
            e.Handled = true;
        }

        private static MenuItem Item(string header, Action run)
        {
            var item = new MenuItem { Header = header };
            item.Click += (_, _) => run();
            return item;
        }

        // ---- groups ----

        private void SetGroups(bool on)
        {
            if (!on)
            {
                _editor.GroupMoved -= OnGroupMoved;
                _editor.GroupsSource = null;
                _editor.GroupDrawer = null;
                return;
            }
            var nodes = _editor.Items.OfType<NodeViewModel>().Take(4).ToList();
            Rect area = Rect.Empty;
            foreach (var n in nodes)
            {
                var b = _editor.GetNodeBounds(n);
                if (b.HasValue)
                {
                    area.Union(b.Value);
                }
            }
            if (area.IsEmpty)
            {
                return;
            }
            area.Inflate(24, 24);
            area.Y -= _editor.GroupHeaderHeight;
            area.Height += _editor.GroupHeaderHeight;
            var group = new Group("Group: first 4 nodes", area);
            _editor.GroupDrawer = _groups;
            _editor.GroupMoved += OnGroupMoved;
            _editor.GroupsSource = new[] { group };
        }

        private void OnGroupMoved(object? sender, GroupMovedEventArgs e)
        {
            var g = (Group)e.Group;
            g.Bounds = Rect.Offset(g.Bounds, e.Offset);
            _editor.InvalidateGroups();
        }

        private sealed class Group
        {
            public Group(string title, Rect bounds)
            {
                Title = title;
                Bounds = bounds;
            }

            public string Title { get; }

            public Rect Bounds { get; set; }
        }

        private sealed class GroupDrawer : INodeGroupDrawer
        {
            private static readonly Brush Fill = Freeze(new SolidColorBrush(Color.FromArgb(0x30, 0x5A, 0x8F, 0xD0)));
            private static readonly Brush Header = Freeze(new SolidColorBrush(Color.FromArgb(0x90, 0x2F, 0x5F, 0xA0)));
            private static readonly Pen Edge = Freeze(new Pen(new SolidColorBrush(Color.FromRgb(0x5A, 0x8F, 0xD0)), 1.5));

            public Rect GetBounds(object group) => ((Group)group).Bounds;

            public Drawing? Draw(object group, Rect bounds)
            {
                var d = new DrawingGroup();
                using (var dc = d.Open())
                {
                    dc.DrawRoundedRectangle(Fill, Edge, bounds, 6, 6);
                    dc.DrawRectangle(Header, null, new Rect(bounds.X, bounds.Y, bounds.Width, 28));
                    var text = new FormattedText(((Group)group).Title, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                        new Typeface("Segoe UI"), 13, Brushes.White, 1.0);
                    dc.DrawText(text, new Point(bounds.X + 10, bounds.Y + 6));
                }
                d.Freeze();
                return d;
            }
        }

        // ---- minimap ----

        private void SetMinimap(bool on)
        {
            _minimap.Target = on ? _editor : null;
            _minimap.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        }

        // ---- styler, validator, badges ----

        private sealed class Styler : IConnectionStyler
        {
            private static readonly DashStyle Dash = Freeze(new DashStyle(new double[] { 3, 2 }, 0));

            public ConnectionStyle GetStyle(object connection, bool isSelected) =>
                connection is ConnectionViewModel c && c.Source.Type == EPortType.Number
                    ? new ConnectionStyle(c.Stroke, 1.5, Dash)
                    : default;
        }

        private sealed class Validator : IConnectionValidator
        {
            public ConnectVerdict Validate(ConnectionRequest request) =>
                request.SourceNode != null && ReferenceEquals(request.SourceNode, request.TargetNode)
                    ? ConnectVerdict.Reject("A node cannot feed itself")
                    : ConnectVerdict.Allow;
        }

        private sealed class Badges : INodeBadgeDrawer
        {
            private static readonly Drawing Dot = Freeze(new GeometryDrawing(Brushes.OrangeRed, new Pen(Brushes.White, 1.5), new EllipseGeometry(new Point(0, 0), 7, 7)));

            public Drawing? GetBadge(object item) => (RuntimeHelpers.GetHashCode(item) & 7) == 0 ? Dot : null;
        }

        /// <summary>Unreal-style background: 16-unit minor cells in a faint grey, a slightly brighter section line (#3A3E48 over #2A2D34) every 8.</summary>
        private void SetGridLines(bool on)
        {
            _editor.GridStyle = on ? Core.EGridStyle.Lines : Core.EGridStyle.Dots;
            _editor.GridSpacing = on ? 16 : 32;
            _editor.GridMajorEvery = 8;
            _editor.GridBrush = on ? MinorLine : DotBrush;
            _editor.GridMajorBrush = MajorLine;
        }

        private static readonly Brush DotBrush = Frozen(Color.FromRgb(0x30, 0x34, 0x3C));
        private static readonly Brush MinorLine = Frozen(Color.FromRgb(0x2A, 0x2D, 0x34));
        private static readonly Brush MajorLine = Frozen(Color.FromRgb(0x3A, 0x3E, 0x48));

        private static Brush Frozen(Color c)
        {
            var b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }
    }
}
