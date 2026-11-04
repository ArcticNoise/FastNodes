using System.Collections.Generic;
using Xunit;

namespace FastNodes.Core.Tests;

public class CutTests
{
    private readonly Graph _g = new();
    private readonly RecordingHost _host = new();
    private readonly InteractionController _c;
    private readonly ConnectionId _top, _bottom, _far;

    public CutTests()
    {
        _c = new InteractionController(_g, _host);
        var a = _g.AddNode(new Box(0, 0, 100, 200));
        var b = _g.AddNode(new Box(300, 0, 100, 200));
        var c = _g.AddNode(new Box(0, 1000, 100, 100));
        var d = _g.AddNode(new Box(300, 1000, 100, 100));
        _top = _g.Connect(_g.AddSocket(a, ESocketDirection.Output, new Vec(100, 40), 6), _g.AddSocket(b, ESocketDirection.Input, new Vec(0, 40), 6));
        _bottom = _g.Connect(_g.AddSocket(a, ESocketDirection.Output, new Vec(100, 160), 6), _g.AddSocket(b, ESocketDirection.Input, new Vec(0, 160), 6));
        _far = _g.Connect(_g.AddSocket(c, ESocketDirection.Output, new Vec(100, 50), 6), _g.AddSocket(d, ESocketDirection.Input, new Vec(0, 50), 6));
    }

    private const EInputModifiers CtrlAlt = EInputModifiers.Control | EInputModifiers.Alt;

    [Fact]
    public void Ctrl_alt_left_drag_cuts_every_crossed_connection_once()
    {
        _c.PointerDown(new Vec(200, -20), EPointerButton.Left, CtrlAlt);
        Assert.Equal(EInteractionMode.Cutting, _c.Mode);
        _c.PointerMove(new Vec(200, 100));
        _c.PointerMove(new Vec(210, 220));
        Assert.NotNull(_host.CutPath);
        _c.PointerUp(new Vec(190, -20), EPointerButton.Left); // back across both: still each once
        Assert.Null(_host.CutPath);
        Assert.Equal(2, _host.DisconnectRequests.Count);
        Assert.Contains(_top, _host.DisconnectRequests);
        Assert.Contains(_bottom, _host.DisconnectRequests);
        Assert.Equal(EInteractionMode.Idle, _c.Mode);
    }

    [Fact]
    public void A_cut_that_crosses_nothing_disconnects_nothing_and_does_not_pan()
    {
        var before = _c.Viewport;
        _c.PointerDown(new Vec(200, 400), EPointerButton.Left, CtrlAlt);
        _c.PointerMove(new Vec(260, 600));
        _c.PointerUp(new Vec(260, 600), EPointerButton.Left);
        Assert.Empty(_host.DisconnectRequests);
        Assert.Equal(before, _c.Viewport);
        Assert.Empty(_host.ContextRequests);
    }

    [Fact]
    public void Escape_cancels_a_cut()
    {
        _c.PointerDown(new Vec(200, -20), EPointerButton.Left, CtrlAlt);
        _c.PointerMove(new Vec(200, 220));
        Assert.True(_c.KeyDown(EEditorKey.Escape));
        Assert.Null(_host.CutPath);
        _c.PointerUp(new Vec(200, 220), EPointerButton.Left);
        Assert.Empty(_host.DisconnectRequests);
    }

    [Fact]
    public void Left_drag_without_modifiers_is_still_the_marquee()
    {
        _c.PointerDown(new Vec(200, -20), EPointerButton.Left, EInputModifiers.None);
        _c.PointerMove(new Vec(260, 300));
        Assert.Equal(EInteractionMode.Selecting, _c.Mode);
    }

    [Fact]
    public void Ctrl_alt_left_on_a_socket_still_disconnects_it_and_on_a_node_does_not_cut()
    {
        _c.PointerDown(new Vec(100, 40), EPointerButton.Left, CtrlAlt); // _top's output socket
        Assert.NotEqual(EInteractionMode.Cutting, _c.Mode);
        Assert.Equal(new[] { _top }, _host.DisconnectRequests);
        _c.PointerUp(new Vec(100, 40), EPointerButton.Left);

        _c.PointerDown(new Vec(50, 100), EPointerButton.Left, CtrlAlt); // inside node a
        Assert.NotEqual(EInteractionMode.Cutting, _c.Mode);
    }

    [Fact]
    public void Ctrl_alt_left_on_a_wire_starts_a_cut()
    {
        _c.PointerDown(_g.GetCurve(_far).PointAt(0.5), EPointerButton.Left, CtrlAlt);
        Assert.Equal(EInteractionMode.Cutting, _c.Mode);
    }

    [Fact]
    public void Cut_modifiers_none_turns_the_gesture_off()
    {
        _c.Options.CutModifiers = EInputModifiers.None;
        _c.PointerDown(new Vec(200, -20), EPointerButton.Left, CtrlAlt);
        Assert.NotEqual(EInteractionMode.Cutting, _c.Mode);
    }

    [Fact]
    public void Cut_api_takes_a_world_path()
    {
        Assert.Equal(1, _c.Cut(new List<Vec> { new Vec(200, 950), new Vec(200, 1200) }));
        Assert.Equal(new[] { _far }, _host.DisconnectRequests);
    }

    [Fact]
    public void Routed_polyline_connections_are_cut_by_their_path()
    {
        _g.Router = new StepRouter();
        _g.RerouteAll();
        var found = new List<ConnectionId>();
        _g.ConnectionsCrossing(new List<Vec> { new Vec(150, 0), new Vec(150, 200) }, found);
        Assert.Equal(new[] { _top, _bottom }, found);
    }

    private sealed class StepRouter : IWireRouter
    {
        public Vec[]? Route(Vec source, Vec target)
        {
            double mx = (source.X + target.X) / 2;
            return new[] { source, new Vec(mx, source.Y), new Vec(mx, target.Y), target };
        }
    }
}
