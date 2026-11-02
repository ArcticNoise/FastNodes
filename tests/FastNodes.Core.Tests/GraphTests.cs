using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace FastNodes.Core.Tests;

public class GraphTests
{
    private static (Graph g, NodeId a, NodeId b, SocketId aOut, SocketId bIn) TwoNodes()
    {
        var g = new Graph();
        var a = g.AddNode(new Box(0, 0, 100, 60));
        var b = g.AddNode(new Box(300, 100, 100, 60));
        var aOut = g.AddSocket(a, ESocketDirection.Output, new Vec(100, 30), 6);
        var bIn = g.AddSocket(b, ESocketDirection.Input, new Vec(0, 30), 6);
        return (g, a, b, aOut, bIn);
    }

    [Fact]
    public void Socket_position_follows_its_node()
    {
        var (g, a, _, aOut, _) = TwoNodes();
        Assert.Equal(new Vec(100, 30), g.GetSocketPosition(aOut));
        g.MoveNode(a, new Vec(50, 50));
        Assert.Equal(new Vec(150, 80), g.GetSocketPosition(aOut));
        Assert.Equal(a, g.GetSocketNode(aOut));
    }

    [Fact]
    public void Connection_curve_is_rerouted_when_either_node_moves()
    {
        var (g, a, b, aOut, bIn) = TwoNodes();
        var c = g.Connect(aOut, bIn);
        Assert.Equal(new Vec(100, 30), g.GetCurve(c).P0);
        Assert.Equal(new Vec(300, 130), g.GetCurve(c).P3);
        int v = g.ConnectionVersion;
        g.MoveNode(b, new Vec(500, 0));
        Assert.Equal(new Vec(500, 30), g.GetCurve(c).P3);
        Assert.True(g.ConnectionVersion > v);
    }

    [Fact]
    public void Moving_a_node_to_the_same_place_is_a_no_op()
    {
        var (g, a, _, aOut, bIn) = TwoNodes();
        g.Connect(aOut, bIn);
        int v = g.ConnectionVersion;
        Assert.False(g.MoveNode(a, new Vec(0, 0)));
        Assert.Equal(v, g.ConnectionVersion);
    }

    [Fact]
    public void Moving_an_unconnected_node_does_not_bump_connection_version()
    {
        var (g, a, _, _, _) = TwoNodes();
        int v = g.ConnectionVersion;
        Assert.True(g.MoveNode(a, new Vec(9, 9)));
        Assert.Equal(v, g.ConnectionVersion);
    }

    [Fact]
    public void Socket_anchor_change_reroutes_its_connections()
    {
        var (g, _, _, aOut, bIn) = TwoNodes();
        var c = g.Connect(aOut, bIn);
        g.SetSocketAnchor(aOut, new Vec(100, 10), 8);
        Assert.Equal(new Vec(100, 10), g.GetCurve(c).P0);
    }

    [Fact]
    public void Can_connect_orients_output_to_input_whichever_end_was_dragged()
    {
        var (g, _, _, aOut, bIn) = TwoNodes();
        Assert.Equal(EConnectVerdict.Allowed, g.CanConnect(bIn, aOut, false, out var s, out var t));
        Assert.Equal(aOut, s);
        Assert.Equal(bIn, t);
        Assert.Equal(EConnectVerdict.Allowed, g.CanConnect(aOut, bIn, false, out s, out t));
        Assert.Equal(aOut, s);
        Assert.Equal(bIn, t);
    }

    [Fact]
    public void Built_in_rules_reject_invalid_pairs()
    {
        var (g, a, b, aOut, bIn) = TwoNodes();
        var aIn = g.AddSocket(a, ESocketDirection.Input, new Vec(0, 30), 6);
        var bOut = g.AddSocket(b, ESocketDirection.Output, new Vec(100, 30), 6);
        Assert.Equal(EConnectVerdict.SameSocket, g.CanConnect(aOut, aOut, true, out _, out _));
        Assert.Equal(EConnectVerdict.SameNode, g.CanConnect(aOut, aIn, true, out _, out _));
        Assert.Equal(EConnectVerdict.DirectionMismatch, g.CanConnect(aOut, bOut, true, out _, out _));
        Assert.Equal(EConnectVerdict.DirectionMismatch, g.CanConnect(aIn, bIn, true, out _, out _));
        g.Connect(aOut, bIn);
        Assert.Equal(EConnectVerdict.Duplicate, g.CanConnect(bIn, aOut, true, out _, out _));
        Assert.Equal(EConnectVerdict.WouldCreateCycle, g.CanConnect(bOut, aIn, false, out _, out _));
        Assert.Equal(EConnectVerdict.Allowed, g.CanConnect(bOut, aIn, true, out _, out _));
    }

    [Fact]
    public void Cycle_detection_follows_multi_hop_paths()
    {
        var g = new Graph();
        var nodes = Enumerable.Range(0, 5).Select(i => g.AddNode(new Box(i * 200, 0, 100, 50))).ToArray();
        var ins = nodes.Select(n => g.AddSocket(n, ESocketDirection.Input, new Vec(0, 25), 5)).ToArray();
        var outs = nodes.Select(n => g.AddSocket(n, ESocketDirection.Output, new Vec(100, 25), 5)).ToArray();
        for (int i = 0; i < 4; i++)
        {
            g.Connect(outs[i], ins[i + 1]);
        }
        Assert.Equal(EConnectVerdict.WouldCreateCycle, g.CanConnect(outs[4], ins[0], false, out _, out _));
        Assert.Equal(EConnectVerdict.Allowed, g.CanConnect(outs[0], ins[4], false, out _, out _));
    }

    [Fact]
    public void Bidirectional_sockets_connect_either_way()
    {
        var g = new Graph();
        var a = g.AddNode(new Box(0, 0, 10, 10));
        var b = g.AddNode(new Box(50, 0, 10, 10));
        var sa = g.AddSocket(a, ESocketDirection.Both, Vec.Zero, 3);
        var sb = g.AddSocket(b, ESocketDirection.Input, Vec.Zero, 3);
        Assert.Equal(EConnectVerdict.Allowed, g.CanConnect(sb, sa, true, out var s, out var t));
        Assert.Equal(sa, s);
        Assert.Equal(sb, t);
        var sc = g.AddSocket(b, ESocketDirection.Both, Vec.Zero, 3);
        Assert.Equal(EConnectVerdict.Allowed, g.CanConnect(sa, sc, true, out s, out t));
        Assert.Equal(sa, s);
        g.SetSocketDirection(sc, ESocketDirection.Output);
        Assert.Equal(ESocketDirection.Output, g.GetSocketDirection(sc));
    }

    [Fact]
    public void Removing_a_node_removes_its_sockets_and_connections()
    {
        var (g, _, b, aOut, bIn) = TwoNodes();
        var c = g.Connect(aOut, bIn);
        g.RemoveNode(b);
        Assert.False(g.Contains(b));
        Assert.False(g.Contains(bIn));
        Assert.False(g.Contains(c));
        Assert.Equal(0, g.ConnectionCountOf(aOut));
        Assert.Equal(0, g.ConnectionCount);
        var hits = new List<ConnectionId>();
        g.QueryConnections(new Box(-1000, -1000, 5000, 5000), hits);
        Assert.Empty(hits);
    }

    [Fact]
    public void Disconnect_updates_counts_and_index()
    {
        var (g, _, _, aOut, bIn) = TwoNodes();
        var c = g.Connect(aOut, bIn);
        Assert.Equal(1, g.ConnectionCountOf(bIn));
        Assert.Equal(aOut, g.GetSource(c));
        Assert.Equal(bIn, g.GetTarget(c));
        g.Disconnect(c);
        Assert.Equal(0, g.ConnectionCountOf(bIn));
        Assert.Throws<KeyNotFoundException>(() => g.GetCurve(c));
    }

    [Fact]
    public void Connect_rejects_dead_sockets()
    {
        var (g, _, _, aOut, bIn) = TwoNodes();
        g.RemoveSocket(bIn);
        Assert.Throws<KeyNotFoundException>(() => g.Connect(aOut, bIn));
        Assert.Throws<KeyNotFoundException>(() => g.Connect(bIn, aOut));
    }

    [Fact]
    public void Handles_are_recycled_after_removal()
    {
        var g = new Graph();
        var a = g.AddNode(new Box(0, 0, 1, 1));
        g.RemoveNode(a);
        var b = g.AddNode(new Box(5, 5, 1, 1));
        Assert.Equal(a.Value, b.Value);
        Assert.Equal(new Box(5, 5, 1, 1), g.GetNodeBounds(b));
        Assert.Equal(1, g.NodeCount);
    }

    [Fact]
    public void Hit_test_prefers_socket_then_topmost_node_then_connection()
    {
        var (g, a, b, aOut, bIn) = TwoNodes();
        var c = g.Connect(aOut, bIn);
        Assert.Equal(EHitKind.Socket, g.HitTest(new Vec(102, 31), 2).Kind);
        Assert.Equal(aOut, g.HitTest(new Vec(102, 31), 2).Socket);
        Assert.Equal(a, g.HitTest(new Vec(50, 30), 2).Node);
        var mid = g.GetCurve(c).PointAt(0.5);
        var hit = g.HitTest(mid, 3);
        Assert.Equal(EHitKind.Connection, hit.Kind);
        Assert.Equal(c, hit.Connection);
        Assert.Equal(EHitKind.None, g.HitTest(new Vec(-500, -500), 3).Kind);

        var top = g.AddNode(new Box(20, 20, 50, 50));
        Assert.Equal(top, g.HitTest(new Vec(30, 30), 1).Node);
        g.BringToFront(a);
        Assert.Equal(a, g.HitTest(new Vec(30, 30), 1).Node);
        Assert.True(g.GetZ(a) > g.GetZ(top));
        Assert.Throws<InvalidOperationException>(() => g.HitTest(new Vec(30, 30), 1).Socket);
    }

    [Fact]
    public void Socket_at_finds_nearest_socket_within_reach()
    {
        var (g, _, _, aOut, bIn) = TwoNodes();
        Assert.Equal(bIn, g.SocketAt(new Vec(298, 128), 4));
        Assert.Equal(aOut, g.SocketAt(new Vec(108, 30), 4));
        Assert.Null(g.SocketAt(new Vec(200, 200), 4));
    }

    [Fact]
    public void Queries_return_visible_nodes_and_connections()
    {
        var (g, a, b, aOut, bIn) = TwoNodes();
        var c = g.Connect(aOut, bIn);
        var nodes = new List<NodeId>();
        g.QueryNodes(new Box(-10, -10, 50, 50), nodes);
        Assert.Equal(new[] { a }, nodes);
        var conns = new List<ConnectionId>();
        g.QueryConnections(new Box(190, 70, 20, 20), conns);
        Assert.Equal(new[] { c }, conns);
        var touching = new HashSet<ConnectionId>();
        g.ConnectionsOfNodes(new[] { a, b }, touching);
        Assert.Equal(new[] { c }, touching);
    }

    [Fact]
    public void Content_bounds_is_union_of_nodes()
    {
        var g = new Graph();
        Assert.Null(g.ContentBounds());
        g.AddNode(new Box(0, 0, 10, 10));
        g.AddNode(new Box(90, 40, 10, 10));
        Assert.Equal(new Box(0, 0, 100, 50), g.ContentBounds());
    }

    [Fact]
    public void Curvature_change_reroutes_all_connections()
    {
        var (g, _, _, aOut, bIn) = TwoNodes();
        var c = g.Connect(aOut, bIn);
        var before = g.GetCurve(c).P1;
        g.Curvature = 1;
        Assert.Equal(1, g.Curvature);
        Assert.True(g.GetCurve(c).P1.X > before.X);
    }

    [Fact]
    public void Clear_empties_everything()
    {
        var (g, _, _, aOut, bIn) = TwoNodes();
        g.Connect(aOut, bIn);
        g.Clear();
        Assert.Equal(0, g.NodeCount);
        Assert.Equal(0, g.SocketCount);
        Assert.Equal(0, g.ConnectionCount);
        Assert.Equal(EHitKind.None, g.HitTest(new Vec(50, 30), 2).Kind);
    }

    [Fact]
    public void Linear_index_graph_behaves_like_grid_graph()
    {
        var g = new Graph(new LinearIndex(), new LinearIndex());
        var a = g.AddNode(new Box(0, 0, 100, 60));
        Assert.Equal(a, g.HitTest(new Vec(10, 10), 1).Node);
    }
}
