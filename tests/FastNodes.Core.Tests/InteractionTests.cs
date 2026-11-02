using System.Linq;
using Xunit;

namespace FastNodes.Core.Tests;

public class InteractionTests
{
    private readonly Graph _g = new();
    private readonly RecordingHost _host = new();
    private readonly InteractionController _c;
    private readonly NodeId _a, _b;
    private readonly SocketId _aOut, _aIn, _bIn, _bOut;

    public InteractionTests()
    {
        _c = new InteractionController(_g, _host);
        _a = _g.AddNode(new Box(0, 0, 100, 60));
        _b = _g.AddNode(new Box(300, 100, 100, 60));
        _aIn = _g.AddSocket(_a, ESocketDirection.Input, new Vec(0, 30), 6);
        _aOut = _g.AddSocket(_a, ESocketDirection.Output, new Vec(100, 30), 6);
        _bIn = _g.AddSocket(_b, ESocketDirection.Input, new Vec(0, 30), 6);
        _bOut = _g.AddSocket(_b, ESocketDirection.Output, new Vec(100, 30), 6);
    }

    private void Drag(Vec from, Vec to, EPointerButton button = EPointerButton.Left, EInputModifiers mods = EInputModifiers.None)
    {
        _c.PointerDown(from, button, mods);
        _c.PointerMove(from + (to - from) * 0.5);
        _c.PointerMove(to);
        _c.PointerUp(to, button);
    }

    [Fact]
    public void Dragging_a_node_moves_it_by_the_pointer_delta()
    {
        Drag(new Vec(50, 30), new Vec(80, 70));
        Assert.Equal(new Vec(30, 40), _g.GetNodeBounds(_a).Location);
        Assert.Equal(new[] { _a }, _host.LastMoved);
        Assert.Equal(EInteractionMode.Idle, _c.Mode);
        Assert.True(_c.IsSelected(_a));
    }

    [Fact]
    public void Drag_distance_is_converted_from_screen_to_world_at_current_zoom()
    {
        _c.SetViewport(new Viewport(2, new Vec(10, 10)));
        var press = _c.Viewport.WorldToScreen(new Vec(50, 30));
        Drag(press, press + new Vec(40, 20));
        Assert.Equal(new Vec(20, 10), _g.GetNodeBounds(_a).Location);
    }

    [Fact]
    public void Small_jitter_below_threshold_is_a_click_not_a_drag()
    {
        _c.PointerDown(new Vec(50, 30), EPointerButton.Left, EInputModifiers.None);
        _c.PointerMove(new Vec(51, 31));
        Assert.Equal(EInteractionMode.PressingNode, _c.Mode);
        _c.PointerUp(new Vec(51, 31), EPointerButton.Left);
        Assert.Equal(new Vec(0, 0), _g.GetNodeBounds(_a).Location);
        Assert.True(_c.IsSelected(_a));
    }

    [Fact]
    public void Dragging_one_selected_node_moves_the_whole_selection()
    {
        _c.PointerDown(new Vec(50, 30), EPointerButton.Left, EInputModifiers.None);
        _c.PointerUp(new Vec(50, 30), EPointerButton.Left);
        _c.PointerDown(new Vec(350, 130), EPointerButton.Left, EInputModifiers.Shift);
        _c.PointerUp(new Vec(350, 130), EPointerButton.Left);
        Assert.Equal(2, _c.SelectedNodes.Count);

        Drag(new Vec(350, 130), new Vec(360, 150));
        Assert.Equal(new Vec(10, 20), _g.GetNodeBounds(_a).Location);
        Assert.Equal(new Vec(310, 120), _g.GetNodeBounds(_b).Location);
        Assert.Equal(_b, _host.LastMoved[0]);
    }

    [Fact]
    public void Clicking_an_unselected_node_replaces_the_selection_and_ctrl_toggles()
    {
        _c.SetSelected(_a, true);
        _c.PointerDown(new Vec(350, 130), EPointerButton.Left, EInputModifiers.None);
        _c.PointerUp(new Vec(350, 130), EPointerButton.Left);
        Assert.Equal(new[] { _b }, _c.SelectedNodes);

        _c.PointerDown(new Vec(350, 130), EPointerButton.Left, EInputModifiers.Control);
        _c.PointerMove(new Vec(400, 200));
        _c.PointerUp(new Vec(400, 200), EPointerButton.Left);
        Assert.Empty(_c.SelectedNodes);
        Assert.Equal(new Vec(300, 100), _g.GetNodeBounds(_b).Location);
    }

    [Fact]
    public void Grid_snap_snaps_the_pressed_node_and_keeps_relative_layout()
    {
        _c.Options.GridSnap = 20;
        _c.SetSelected(_a, true);
        _c.SetSelected(_b, true);
        Drag(new Vec(50, 30), new Vec(57, 44));
        Assert.Equal(new Vec(0, 20), _g.GetNodeBounds(_a).Location);
        Assert.Equal(new Vec(300, 120), _g.GetNodeBounds(_b).Location);
    }

    [Fact]
    public void Escape_during_drag_restores_original_positions()
    {
        _c.PointerDown(new Vec(50, 30), EPointerButton.Left, EInputModifiers.None);
        _c.PointerMove(new Vec(150, 130));
        Assert.Equal(new[] { _a }, _c.DraggedNodes);
        Assert.True(_c.KeyDown(EEditorKey.Escape));
        Assert.Equal(new Vec(0, 0), _g.GetNodeBounds(_a).Location);
        Assert.Equal(EInteractionMode.Idle, _c.Mode);
        Assert.Empty(_c.DraggedNodes);
        Assert.False(_c.Cancel());
    }

    [Fact]
    public void Dragging_from_output_to_input_requests_a_connection()
    {
        Drag(new Vec(100, 30), new Vec(301, 131));
        Assert.Equal(new[] { (_aOut, _bIn) }, _host.ConnectRequests);
        Assert.Null(_host.Pending);
        Assert.Null(_c.Pending);
    }

    [Fact]
    public void Dragging_from_input_to_output_is_oriented_output_to_input()
    {
        Drag(new Vec(300, 130), new Vec(100, 30));
        Assert.Equal(new[] { (_aOut, _bIn) }, _host.ConnectRequests);
    }

    [Fact]
    public void Pending_connection_follows_pointer_and_snaps_to_valid_target()
    {
        _c.PointerDown(new Vec(100, 30), EPointerButton.Left, EInputModifiers.None);
        Assert.Equal(EInteractionMode.Connecting, _c.Mode);
        _c.PointerMove(new Vec(200, 200));
        Assert.NotNull(_host.Pending);
        Assert.Null(_host.Pending!.Value.Target);
        Assert.Equal(new Vec(100, 30), _host.Pending.Value.Curve.P0);
        Assert.Equal(new Vec(200, 200), _host.Pending.Value.Curve.P3);
        Assert.False(_host.Pending.Value.CanDrop);

        _c.PointerMove(new Vec(303, 128));
        Assert.Equal(_bIn, _host.Pending!.Value.Target);
        Assert.True(_host.Pending.Value.CanDrop);
        Assert.Equal(new Vec(300, 130), _host.Pending.Value.Curve.P3);
    }

    [Fact]
    public void Pending_curve_from_an_input_ends_at_that_input()
    {
        _c.PointerDown(new Vec(300, 130), EPointerButton.Left, EInputModifiers.None);
        _c.PointerMove(new Vec(150, 300));
        Assert.Equal(new Vec(150, 300), _host.Pending!.Value.Curve.P0);
        Assert.Equal(new Vec(300, 130), _host.Pending.Value.Curve.P3);
    }

    [Fact]
    public void Dropping_on_an_invalid_target_requests_nothing()
    {
        Drag(new Vec(100, 30), new Vec(400, 130));
        Assert.Empty(_host.ConnectRequests);
        Drag(new Vec(100, 30), new Vec(250, 250));
        Assert.Empty(_host.ConnectRequests);
    }

    [Fact]
    public void Invalid_target_is_reported_with_its_verdict()
    {
        _c.PointerDown(new Vec(100, 30), EPointerButton.Left, EInputModifiers.None);
        _c.PointerMove(new Vec(400, 130));
        Assert.Equal(_bOut, _host.Pending!.Value.Target);
        Assert.Equal(EConnectVerdict.DirectionMismatch, _host.Pending.Value.Verdict);
    }

    [Fact]
    public void Host_rule_can_veto_a_connection()
    {
        _host.Rule = (_, _) => false;
        _c.PointerDown(new Vec(100, 30), EPointerButton.Left, EInputModifiers.None);
        _c.PointerMove(new Vec(300, 130));
        Assert.Equal(EConnectVerdict.RejectedByHost, _host.Pending!.Value.Verdict);
        _c.PointerUp(new Vec(300, 130), EPointerButton.Left);
        Assert.Empty(_host.ConnectRequests);
    }

    [Fact]
    public void Cycle_rule_is_honored_when_cycles_are_disallowed()
    {
        _g.Connect(_aOut, _bIn);
        _c.Options.AllowCycles = false;
        Drag(new Vec(400, 130), new Vec(0, 30));
        Assert.Empty(_host.ConnectRequests);
        _c.Options.AllowCycles = true;
        Drag(new Vec(400, 130), new Vec(0, 30));
        Assert.Equal(new[] { (_bOut, _aIn) }, _host.ConnectRequests);
    }

    [Fact]
    public void Escape_while_connecting_clears_the_pending_curve()
    {
        _c.PointerDown(new Vec(100, 30), EPointerButton.Left, EInputModifiers.None);
        _c.PointerMove(new Vec(300, 130));
        _c.KeyDown(EEditorKey.Escape);
        Assert.Null(_host.Pending);
        _c.PointerUp(new Vec(300, 130), EPointerButton.Left);
        Assert.Empty(_host.ConnectRequests);
    }

    [Fact]
    public void Alt_click_on_a_connection_requests_disconnect()
    {
        var conn = _g.Connect(_aOut, _bIn);
        var mid = _g.GetCurve(conn).PointAt(0.5);
        _c.PointerDown(mid, EPointerButton.Left, EInputModifiers.Alt);
        _c.PointerUp(mid, EPointerButton.Left);
        Assert.Equal(new[] { conn }, _host.DisconnectRequests);
    }

    [Fact]
    public void Alt_click_on_a_socket_disconnects_all_its_connections()
    {
        var c1 = _g.Connect(_aOut, _bIn);
        var c2 = _g.Connect(_bOut, _aIn);
        _c.PointerDown(new Vec(300, 130), EPointerButton.Left, EInputModifiers.Alt);
        Assert.Equal(new[] { c1 }, _host.DisconnectRequests);
        Assert.DoesNotContain(c2, _host.DisconnectRequests);
    }

    [Fact]
    public void Clicking_a_connection_selects_it_and_delete_disconnects_it()
    {
        var conn = _g.Connect(_aOut, _bIn);
        var mid = _g.GetCurve(conn).PointAt(0.5);
        _c.PointerDown(mid, EPointerButton.Left, EInputModifiers.None);
        _c.PointerUp(mid, EPointerButton.Left);
        Assert.True(_c.IsSelected(conn));
        Assert.True(_c.KeyDown(EEditorKey.Delete));
        Assert.Equal(new[] { conn }, _host.DisconnectRequests);
    }

    [Fact]
    public void Ctrl_click_toggles_connection_and_shift_adds()
    {
        var c1 = _g.Connect(_aOut, _bIn);
        var far = _g.AddNode(new Box(300, 600, 100, 60));
        var farIn = _g.AddSocket(far, ESocketDirection.Input, new Vec(0, 30), 6);
        var c2 = _g.Connect(_aOut, farIn);
        var m1 = _g.GetCurve(c1).PointAt(0.5);
        var m2 = _g.GetCurve(c2).PointAt(0.5);
        Assert.Equal(c1, _g.HitTest(m1, 4).Connection);
        Assert.Equal(c2, _g.HitTest(m2, 4).Connection);
        _c.PointerDown(m1, EPointerButton.Left, EInputModifiers.None);
        _c.PointerDown(m2, EPointerButton.Left, EInputModifiers.Shift);
        Assert.Equal(2, _c.SelectedConnections.Count);
        _c.PointerDown(m1, EPointerButton.Left, EInputModifiers.Control);
        Assert.Equal(new[] { c2 }, _c.SelectedConnections);
    }

    [Fact]
    public void Delete_with_selected_nodes_asks_the_host_to_delete_them()
    {
        _c.SetSelected(_b, true);
        Assert.True(_c.KeyDown(EEditorKey.Delete));
        Assert.Equal(new[] { _b }, _host.DeleteRequests);
        _c.ClearSelection();
        Assert.False(_c.KeyDown(EEditorKey.Delete));
    }

    [Fact]
    public void Select_all_selects_every_node_and_is_ignored_mid_gesture()
    {
        Assert.True(_c.KeyDown(EEditorKey.SelectAll));
        Assert.Equal(2, _c.SelectedNodes.Count);
        _c.ClearSelection();
        _c.PointerDown(new Vec(0, 0), EPointerButton.Middle, EInputModifiers.None);
        Assert.False(_c.KeyDown(EEditorKey.SelectAll));
        Assert.Empty(_c.SelectedNodes);
        Assert.False(new InteractionController(new Graph(), _host).KeyDown(EEditorKey.SelectAll));
    }

    [Fact]
    public void Rubber_band_selects_intersecting_nodes_and_clears_on_release()
    {
        Drag(new Vec(-10, -10), new Vec(320, 120));
        Assert.Equal(new[] { _a, _b }.OrderBy(n => n.Value), _c.SelectedNodes.OrderBy(n => n.Value));
        Assert.Null(_host.SelectionRect);

        _c.PointerDown(new Vec(-50, -50), EPointerButton.Left, EInputModifiers.None);
        _c.PointerMove(new Vec(50, 50));
        Assert.Equal(new Box(-50, -50, 100, 100), _host.SelectionRect);
        Assert.Equal(new[] { _a }, _c.SelectedNodes);
    }

    [Fact]
    public void Shift_rubber_band_adds_to_the_existing_selection_and_escape_restores_it()
    {
        _c.SetSelected(_b, true);
        _c.PointerDown(new Vec(-50, -50), EPointerButton.Left, EInputModifiers.Shift);
        _c.PointerMove(new Vec(50, 50));
        Assert.Equal(2, _c.SelectedNodes.Count);
        _c.KeyDown(EEditorKey.Escape);
        Assert.Equal(new[] { _b }, _c.SelectedNodes);
        Assert.Null(_host.SelectionRect);
    }

    [Fact]
    public void Click_on_empty_space_clears_selection()
    {
        _c.SetSelected(_a, true);
        _c.PointerDown(new Vec(-200, -200), EPointerButton.Left, EInputModifiers.None);
        _c.PointerUp(new Vec(-200, -200), EPointerButton.Left);
        Assert.Empty(_c.SelectedNodes);
    }

    [Theory]
    [InlineData(EPointerButton.Middle)]
    [InlineData(EPointerButton.Right)]
    public void Middle_or_right_drag_pans_even_over_nodes(EPointerButton button)
    {
        Drag(new Vec(50, 30), new Vec(150, 80), button);
        Assert.Equal(new Vec(100, 50), _c.Viewport.Offset);
        Assert.Equal(new Vec(0, 0), _g.GetNodeBounds(_a).Location);
        Assert.True(_host.ViewportChanges > 0);
    }

    [Fact]
    public void Escape_during_pan_restores_the_viewport()
    {
        _c.PointerDown(new Vec(0, 0), EPointerButton.Middle, EInputModifiers.None);
        _c.PointerMove(new Vec(70, 70));
        _c.Cancel();
        Assert.Equal(Viewport.Identity, _c.Viewport);
    }

    [Fact]
    public void Release_of_a_different_button_does_not_end_the_gesture()
    {
        _c.PointerDown(new Vec(0, 0), EPointerButton.Middle, EInputModifiers.None);
        _c.PointerUp(new Vec(0, 0), EPointerButton.Left);
        Assert.Equal(EInteractionMode.Panning, _c.Mode);
        Assert.True(_c.PointerDown(new Vec(5, 5), EPointerButton.Left, EInputModifiers.None));
        Assert.Equal(EInteractionMode.Panning, _c.Mode);
    }

    [Fact]
    public void Wheel_zooms_around_the_cursor_within_limits()
    {
        var cursor = new Vec(200, 100);
        var before = _c.Viewport.ScreenToWorld(cursor);
        _c.Wheel(cursor, 120);
        Assert.True(_c.Viewport.Zoom > 1);
        Assert.Equal(before.X, _c.Viewport.ScreenToWorld(cursor).X, 9);
        for (int i = 0; i < 100; i++)
        {
            _c.Wheel(cursor, 120);
        }
        Assert.Equal(_c.Options.MaxZoom, _c.Viewport.Zoom);
        for (int i = 0; i < 200; i++)
        {
            _c.Wheel(cursor, -120);
        }
        Assert.Equal(_c.Options.MinZoom, _c.Viewport.Zoom);
    }

    [Fact]
    public void Setting_the_same_viewport_does_not_notify()
    {
        _c.SetViewport(Viewport.Identity);
        Assert.Equal(0, _host.ViewportChanges);
    }

    [Fact]
    public void Hit_tolerance_is_constant_in_screen_pixels()
    {
        var conn = _g.Connect(_aOut, _bIn);
        var mid = _g.GetCurve(conn).PointAt(0.5);
        _c.SetViewport(new Viewport(0.25, Vec.Zero));
        var screen = _c.Viewport.WorldToScreen(mid) + new Vec(0, 3);
        _c.PointerDown(screen, EPointerButton.Left, EInputModifiers.None);
        Assert.True(_c.IsSelected(conn));
    }

    [Fact]
    public void Selection_api_notifies_only_on_change_and_forget_drops_handles()
    {
        _c.SetSelected(_a, true);
        _c.SetSelected(_a, true);
        Assert.Equal(1, _host.SelectionChanges);
        var conn = _g.Connect(_aOut, _bIn);
        _c.SetSelected(conn, true);
        _c.Forget(conn);
        _c.Forget(_a);
        Assert.Empty(_c.SelectedNodes);
        Assert.Empty(_c.SelectedConnections);
        Assert.False(_c.IsSelected(conn));
        _c.ClearSelection();
        Assert.Equal(4, _host.SelectionChanges);
    }

    [Fact]
    public void A_drag_reports_start_and_end_once()
    {
        _c.PointerDown(new Vec(50, 30), EPointerButton.Left, EInputModifiers.None);
        _c.PointerMove(new Vec(60, 40));
        _c.PointerMove(new Vec(70, 50));
        _c.PointerUp(new Vec(80, 60), EPointerButton.Left);
        Assert.Equal(new[] { ("start", 1, new Vec(0, 0)), ("end", 1, new Vec(0, 0)) }, _host.Drags);
    }

    [Fact]
    public void A_click_reports_no_drag_and_a_cancelled_drag_says_so()
    {
        _c.PointerDown(new Vec(50, 30), EPointerButton.Left, EInputModifiers.None);
        _c.PointerUp(new Vec(50, 30), EPointerButton.Left);
        Assert.Empty(_host.Drags);
        _c.PointerDown(new Vec(50, 30), EPointerButton.Left, EInputModifiers.None);
        _c.PointerMove(new Vec(150, 130));
        _c.Cancel();
        Assert.Equal(2, _host.Drags.Count);
        Assert.Equal(("cancel", 1, new Vec(0, 0)), _host.Drags[1]);
    }

    [Fact]
    public void A_right_click_requests_a_context_and_selects_the_node_under_it()
    {
        _c.SetSelected(_b, true);
        _c.PointerDown(new Vec(50, 30), EPointerButton.Right, EInputModifiers.None);
        _c.PointerMove(new Vec(51, 31));
        _c.PointerUp(new Vec(51, 31), EPointerButton.Right);
        var r = Assert.Single(_host.ContextRequests);
        Assert.Equal(EHitKind.Node, r.Hit.Kind);
        Assert.Equal(_a, r.Hit.Node);
        Assert.True(_c.IsSelected(_a));
        Assert.False(_c.IsSelected(_b));
        Assert.Equal(new Vec(0, 0), _c.Viewport.Offset);
    }

    [Fact]
    public void A_right_drag_pans_without_a_context_request()
    {
        _c.PointerDown(new Vec(500, 300), EPointerButton.Right, EInputModifiers.None);
        _c.PointerMove(new Vec(540, 300));
        _c.PointerUp(new Vec(501, 300), EPointerButton.Right);
        Assert.Empty(_host.ContextRequests);
        _c.PointerDown(new Vec(500, 300), EPointerButton.Middle, EInputModifiers.None);
        _c.PointerUp(new Vec(500, 300), EPointerButton.Middle);
        Assert.Empty(_host.ContextRequests);
    }
}
