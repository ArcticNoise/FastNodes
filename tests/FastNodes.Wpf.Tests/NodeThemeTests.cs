using System.Windows.Media;
using Xunit;

namespace FastNodes.Wpf.Tests;

public class NodeThemeTests
{
    [Fact]
    public void The_theme_flows_to_realized_containers_and_clears() => TEditor.Run(f =>
    {
        var e = f.Editor;
        var theme = Brushes.Teal;
        e.NodeTheme = theme;
        // A node realized after the theme was set inherits it, and later changes reach it too.
        Assert.True(e.SetNodeLive(f.Nodes[0], true));
        f.Settle();
        var c = (NodeContainer)e.ItemContainerGenerator.ContainerFromItem(f.Nodes[0]);
        Assert.NotNull(c);
        Assert.Same(theme, NodeGraphView.GetNodeTheme(c));
        Assert.Same(theme, e.NodeTheme);

        e.NodeTheme = null;
        Assert.Null(NodeGraphView.GetNodeTheme(c));
    });
}
