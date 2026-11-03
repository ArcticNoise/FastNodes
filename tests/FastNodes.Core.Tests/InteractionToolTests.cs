using System.Collections.Generic;
using Xunit;

namespace FastNodes.Core.Tests;

public class InteractionToolTests
{
    private sealed class Knife : IInteractionTool
    {
        public readonly List<string> Log = new();

        public bool TryBegin(HitResult hit, Vec world, EPointerButton button, EInputModifiers modifiers)
        {
            if ((modifiers & EInputModifiers.Control) == 0)
            {
                return false;
            }
            Log.Add($"begin {hit.Kind}");
            return true;
        }

        public void Move(Vec world) => Log.Add("move " + world.X.ToString(System.Globalization.CultureInfo.InvariantCulture));

        public void End(Vec world, bool cancelled) => Log.Add(cancelled ? "cancel" : "end " + world.X.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    private readonly Graph _g = new();
    private readonly RecordingHost _host = new();
    private readonly InteractionController _c;
    private readonly Knife _knife = new();

    public InteractionToolTests()
    {
        _c = new InteractionController(_g, _host);
        _g.AddNode(new Box(0, 0, 100, 60));
        _c.Tools.Add(_knife);
    }

    [Fact]
    public void An_accepting_tool_owns_the_gesture_instead_of_a_node_drag()
    {
        _c.PointerDown(new Vec(50, 30), EPointerButton.Left, EInputModifiers.Control);
        Assert.Equal(EInteractionMode.Tool, _c.Mode);
        Assert.Same(_knife, _c.ActiveTool);
        _c.PointerMove(new Vec(70, 30));
        _c.PointerUp(new Vec(90, 30), EPointerButton.Left);

        Assert.Equal(new[] { "begin Node", "move 70", "move 90", "end 90" }, _knife.Log);
        Assert.Equal(EInteractionMode.Idle, _c.Mode);
        Assert.Equal(new Vec(0, 0), _g.GetNodeBounds(new NodeId(0)).Location);
        Assert.Empty(_c.SelectedNodes);
    }

    [Fact]
    public void A_declining_tool_leaves_the_built_in_gestures()
    {
        _c.PointerDown(new Vec(50, 30), EPointerButton.Left, EInputModifiers.None);
        Assert.Equal(EInteractionMode.PressingNode, _c.Mode);
        Assert.Empty(_knife.Log);
    }

    [Fact]
    public void Cancel_ends_the_tool_as_cancelled()
    {
        _c.PointerDown(new Vec(500, 30), EPointerButton.Left, EInputModifiers.Control);
        Assert.True(_c.Cancel());
        Assert.Equal(new[] { "begin None", "cancel" }, _knife.Log);
        Assert.Null(_c.ActiveTool);
    }
    [Fact]
    public void BeginTool_starts_a_host_tool_without_asking_the_list()
    {
        var host = new Knife();
        Assert.True(_c.BeginTool(host, new Vec(500, 500)));
        Assert.False(_c.BeginTool(_knife, new Vec(500, 500)));
        Assert.Same(host, _c.ActiveTool);
        _c.PointerMove(new Vec(520, 500));
        Assert.True(_c.Cancel());

        Assert.Equal(new[] { "move 520", "cancel" }, host.Log);
        Assert.Empty(_knife.Log);
        Assert.Equal(EInteractionMode.Idle, _c.Mode);
    }
}
