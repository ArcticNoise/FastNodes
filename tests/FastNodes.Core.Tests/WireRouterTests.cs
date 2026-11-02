using Xunit;

namespace FastNodes.Core.Tests;

public class WireRouterTests
{
    private sealed class Elbow : IWireRouter
    {
        public int Calls;

        public Vec[]? Route(Vec source, Vec target)
        {
            Calls++;
            double mid = (source.X + target.X) / 2;
            return new[] { source, new Vec(mid, source.Y), new Vec(mid, target.Y), target };
        }
    }

    private static (Graph g, ConnectionId c) Linked()
    {
        var g = new Graph();
        var a = g.AddNode(new Box(0, 0, 100, 60));
        var b = g.AddNode(new Box(300, 100, 100, 60));
        var aOut = g.AddSocket(a, ESocketDirection.Output, new Vec(100, 30), 6);
        var bIn = g.AddSocket(b, ESocketDirection.Input, new Vec(0, 30), 6);
        return (g, g.Connect(aOut, bIn));
    }

    [Fact]
    public void Hit_testing_follows_the_routed_polyline()
    {
        var (g, c) = Linked();
        var onElbow = new Vec(200, 40);
        Assert.Equal(EHitKind.None, g.HitTest(onElbow, 4).Kind);

        g.Router = new Elbow();

        Assert.Equal(EHitKind.Connection, g.HitTest(onElbow, 4).Kind);
        Assert.Equal(4, g.GetPath(c)!.Length);
        Assert.Equal(new Box(100, 30, 200, 100), g.GetConnectionBounds(c));
    }

    [Fact]
    public void Clearing_the_router_restores_the_curve()
    {
        var (g, c) = Linked();
        g.Router = new Elbow();
        g.Router = null;

        Assert.Null(g.GetPath(c));
        Assert.Equal(g.GetCurve(c).Bounds, g.GetConnectionBounds(c));
    }

    [Fact]
    public void Moving_a_node_reroutes_its_links()
    {
        var (g, c) = Linked();
        var r = new Elbow();
        g.Router = r;
        int before = r.Calls;

        g.MoveNode(new NodeId(0), new Vec(0, 50));

        Assert.True(r.Calls > before);
        Assert.Equal(80, g.GetPath(c)![0].Y);
    }
}
