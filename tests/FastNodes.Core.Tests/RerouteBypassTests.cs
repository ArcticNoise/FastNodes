using System.Collections.Generic;
using Xunit;

namespace FastNodes.Core.Tests;

public class RerouteBypassTests
{
    private readonly Graph _g = new();
    private readonly HashSet<NodeId> _reroutes = new();

    private (NodeId Node, SocketId In, SocketId Out) Node(double x, bool reroute = false)
    {
        var n = _g.AddNode(new Box(x, 0, 20, 20));
        if (reroute)
        {
            _reroutes.Add(n);
        }
        return (n, _g.AddSocket(n, ESocketDirection.Input, new Vec(0, 10), 4), _g.AddSocket(n, ESocketDirection.Output, new Vec(20, 10), 4));
    }

    private List<(SocketId, SocketId)> Plan(params NodeId[] deleted) => RerouteBypass.Plan(_g, deleted, _reroutes.Contains);

    [Fact]
    public void Deleting_a_reroute_joins_its_source_to_every_target()
    {
        var a = Node(0);
        var r = Node(100, reroute: true);
        var b = Node(200);
        var c = Node(200);
        _g.Connect(a.Out, r.In);
        _g.Connect(r.Out, b.In);
        _g.Connect(r.Out, c.In);

        Assert.Equal(new[] { (a.Out, b.In), (a.Out, c.In) }, Plan(r.Node));
    }

    [Fact]
    public void A_chain_of_deleted_reroutes_collapses_into_one_wire()
    {
        var a = Node(0);
        var r1 = Node(100, reroute: true);
        var r2 = Node(150, reroute: true);
        var b = Node(200);
        _g.Connect(a.Out, r1.In);
        _g.Connect(r1.Out, r2.In);
        _g.Connect(r2.Out, b.In);

        Assert.Equal(new[] { (a.Out, b.In) }, Plan(r2.Node, r1.Node));
    }

    [Fact]
    public void Ordinary_nodes_and_chains_into_deleted_ordinary_nodes_are_not_bypassed()
    {
        var a = Node(0);
        var r = Node(100, reroute: true);
        var b = Node(200);
        _g.Connect(a.Out, r.In);
        _g.Connect(r.Out, b.In);

        Assert.Empty(Plan(a.Node));          // ordinary node: no bypass
        Assert.Empty(Plan(r.Node, b.Node));  // the only target goes too
        Assert.Empty(Plan(r.Node, a.Node));  // the only source goes too
    }

    [Fact]
    public void An_unconnected_reroute_plans_nothing()
    {
        var r = Node(0, reroute: true);
        Assert.Empty(Plan(r.Node));
    }
}
