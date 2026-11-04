using System;
using System.Collections.Generic;
using Xunit;

namespace FastNodes.Core.Tests;

public class ZipTieTests
{
    private static double Dist(Vec a, Vec b) => (a - b).Length;

    [Fact]
    public void Waypoint_path_passes_through_each_waypoint_heading_its_direction()
    {
        var via = new[] { new ZipWaypoint(new Vec(100, 50), new Vec(0, 1)) };
        var path = WaypointPath.Build(new Vec(0, 0), new Vec(200, 0), via, 0.5);

        Assert.Equal(new Vec(0, 0), path[0]);
        Assert.Equal(new Vec(200, 0), path[path.Length - 1]);
        Assert.Equal(2 * WaypointPath.Steps + 1, path.Length);
        Vec mid = path[WaypointPath.Steps];
        Assert.True(Dist(mid, new Vec(100, 50)) < 1e-9);
        // heading straight down through the waypoint
        Vec before = path[WaypointPath.Steps - 1], after = path[WaypointPath.Steps + 1];
        Assert.True(Math.Abs(after.X - before.X) < 0.2 * Math.Abs(after.Y - before.Y));
        Assert.True(after.Y > before.Y);
    }

    [Fact]
    public void Plan_spaces_wires_across_the_tie_and_keeps_their_side_order()
    {
        // two horizontal wires; the upper one listed second
        var ends = new List<(Vec, Vec)> { (new Vec(0, 100), new Vec(200, 100)), (new Vec(0, 0), new Vec(200, 0)) };
        var w = ZipTieLayout.Plan(new Vec(100, 50), 0, ends, 10);

        Assert.True(Dist(w[1].Point, new Vec(100, 45)) < 1e-9);
        Assert.True(Dist(w[0].Point, new Vec(100, 55)) < 1e-9);
        Assert.True(Dist(w[0].Direction, new Vec(1, 0)) < 1e-12);
    }

    [Fact]
    public void A_rotated_tie_turns_the_wire_direction()
    {
        var w = ZipTieLayout.Plan(new Vec(0, 0), 90, new List<(Vec, Vec)> { (new Vec(-50, 0), new Vec(50, 0)) }, 10);
        Assert.True(Dist(w[0].Direction, new Vec(0, 1)) < 1e-12);
        Assert.True(Dist(w[0].Point, Vec.Zero) < 1e-12);
    }

    [Fact]
    public void AngleFor_averages_wire_headings_and_snaps_to_15_degrees()
    {
        var ends = new List<(Vec, Vec)> { (new Vec(0, 0), new Vec(100, 20)), (new Vec(0, 0), new Vec(100, 30)) };
        Assert.Equal(15, ZipTieLayout.AngleFor(ends, 15));
        Assert.Equal(0, ZipTieLayout.AngleFor(new List<(Vec, Vec)>(), 15));
    }

    [Fact]
    public void Segment_is_across_the_wires_and_grows_with_the_count()
    {
        var (a, b) = ZipTieLayout.Segment(Vec.Zero, 0, 3, 10);
        Assert.Equal(0, a.X, 9);
        Assert.Equal(0, b.X, 9);
        Assert.Equal(40, Dist(a, b), 9);
    }

    [Fact]
    public void Graph_waypoints_override_the_route_follow_moves_and_clear()
    {
        var g = new Graph();
        var n1 = g.AddNode(new Box(0, 0, 20, 20));
        var n2 = g.AddNode(new Box(300, 0, 20, 20));
        var o = g.AddSocket(n1, ESocketDirection.Output, new Vec(20, 10), 4);
        var i = g.AddSocket(n2, ESocketDirection.Input, new Vec(0, 10), 4);
        var c = g.Connect(o, i);
        Assert.Null(g.GetPath(c));
        int v = g.ConnectionVersion;

        g.SetConnectionWaypoints(c, new[] { new ZipWaypoint(new Vec(150, 200), new Vec(1, 0)) });
        Assert.True(g.ConnectionVersion > v);
        Assert.Contains(new Vec(150, 200), g.GetPath(c)!);
        Assert.Equal(EHitKind.Connection, g.HitTest(new Vec(150, 200), 2).Kind);

        g.MoveNode(n2, new Vec(400, 0));
        Assert.Equal(new Vec(400, 10), g.GetPath(c)![g.GetPath(c)!.Length - 1]);
        Assert.Contains(new Vec(150, 200), g.GetPath(c)!);

        g.SetConnectionWaypoints(c, null);
        Assert.Null(g.GetPath(c));
        Assert.Null(g.GetConnectionWaypoints(c));
    }
}
