using System;
using System.Collections.Generic;
using Xunit;

namespace FastNodes.Core.Tests;

/// <summary>
/// V's repro: three wires into Output (Value, Color, Label), tied with one Z-stroke that runs down past the sockets and
/// then off to the right. Screen coordinates from his capture at zoom 1.627.
/// </summary>
public class ZipTieStrokeTests
{
    private const double Zoom = 1.627;

    private static Vec W(double x, double y) => new Vec(x / Zoom, y / Zoom);

    private static readonly (Vec Source, Vec Target)[] Ends =
    {
        (W(256, 166), W(371, 231)), // Math.Result -> Output.Value
        (W(20, 401), W(371, 247)),  // Color -> Output.Color
        (W(546, 427), W(371, 263)), // Note.Text -> Output.Label, right to left
    };

    private static readonly Vec[] Stroke = { W(352, 190), W(356, 285), W(427, 307) };

    private static Vec[] Wire(Vec s, Vec t)
    {
        var c = CubicBezier.Connection(s, t, 0.5);
        var pts = new Vec[25];
        for (int i = 0; i < pts.Length; i++)
        {
            pts[i] = c.PointAt(i / 24.0);
        }
        return pts;
    }

    private static List<IReadOnlyList<Vec>> Wires()
    {
        var list = new List<IReadOnlyList<Vec>>();
        foreach (var (s, t) in Ends)
        {
            list.Add(Wire(s, t));
        }
        return list;
    }

    [Fact]
    public void The_stroke_crosses_all_three_wires()
    {
        foreach (var w in Wires())
        {
            Assert.NotNull(ZipTieLayout.FirstCrossing(Stroke, w));
        }
    }

    [Fact]
    public void Tie_sits_where_the_stroke_crossed_not_at_the_stroke_midpoint()
    {
        Vec center = ZipTieLayout.CenterFor(Stroke, Wires())!.Value;
        Vec midpoint = (Stroke[0] + Stroke[Stroke.Length - 1]) * 0.5;
        double socketX = 371 / Zoom;

        // The stroke's end-to-end midpoint lies inside Output, past its sockets: where the tie used to go.
        Assert.True(midpoint.X > socketX);
        Assert.True(center.X < socketX);
        var sum = Vec.Zero;
        foreach (var w in Wires())
        {
            sum += ZipTieLayout.FirstCrossing(Stroke, w)!.Value;
        }
        Assert.True(((sum / 3) - center).Length < 1e-9);
    }

    [Fact]
    public void Tie_angle_follows_the_wire_axis_when_one_wire_runs_right_to_left()
    {
        // Signed mean of the three headings is about -29 degrees: a steep tie and bent wires.
        double angle = ZipTieLayout.AngleFor(Ends, 15);
        Assert.Equal(15, angle);
    }

    [Fact]
    public void Each_wire_passes_the_tie_in_its_own_direction()
    {
        Vec center = ZipTieLayout.CenterFor(Stroke, Wires())!.Value;
        double angle = ZipTieLayout.AngleFor(Ends, 15);
        var via = ZipTieLayout.Plan(center, angle, Ends, 10);
        for (int i = 0; i < Ends.Length; i++)
        {
            Vec d = Ends[i].Target - Ends[i].Source;
            Assert.True(d.X * via[i].Direction.X + d.Y * via[i].Direction.Y > 0, FormattableString.Invariant($"wire {i} is forced backwards"));
            Assert.True(via[i].Point.X < Ends[i].Target.X, FormattableString.Invariant($"wire {i} waypoint is past its socket"));
        }
    }
}
