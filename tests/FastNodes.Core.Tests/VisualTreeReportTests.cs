using System.Linq;
using FastNodes.Core;
using Xunit;

namespace FastNodes.Core.Tests;

public class VisualTreeReportTests
{
    private static VisualRecord[] Tree() => new[]
    {
        new VisualRecord(0, "NodeGraphView") { Children = 2, Width = 2560, Height = 1337 },
        new VisualRecord(1, "NodeCanvas") { Name = "Canvas", Children = 2, Transform = VisualTreeReport.Matrix(0.25, 0, 0, 0.25, 10, -20) },
        new VisualRecord(2, "NodeContainer") { Children = 1, X = 100.5, Y = 3, Width = 200, Height = 100, Cache = "BitmapCache", CacheScale = 0.5 },
        new VisualRecord(3, "Border") { Width = 200, Height = 100, Clip = true },
        new VisualRecord(2, "NodeContainer") { Width = 200, Height = 100, Visibility = "Hidden", Cache = "BitmapCache", CacheScale = 0.5 },
        new VisualRecord(1, "DrawingVisual") { HasDrawing = true, DrawingBounds = new Box(0, 0, 4000, 2000), GeometryDrawings = 3, Geometries = 900, Cache = "BitmapCache", CacheScale = 1, Opacity = 0.5 },
    };

    [Fact]
    public void Summary_counts_types_depth_cache_and_geometry()
    {
        var s = VisualTreeReport.Summarize(Tree());
        Assert.Equal(6, s.Total);
        Assert.Equal(new[] { "NodeContainer=2", "Border=1", "DrawingVisual=1", "NodeCanvas=1", "NodeGraphView=1" }, s.ByType.Select(kv => kv.Key + "=" + kv.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        Assert.Equal(3, s.MaxDepth);
        Assert.Equal(new[] { "NodeGraphView", "NodeCanvas#Canvas", "NodeContainer", "Border" }, s.DeepestPath);
        Assert.Equal(1, s.NotVisible);
        Assert.Equal(3, s.Cached);
        Assert.Equal(1, s.Clipped);
        Assert.Equal(1, s.Drawings);
        Assert.Equal(900, s.Geometries);
        // Visible caches only: 200x100 at 0.5 is 5000 px, the drawing 4000x2000 at 1 is 8e6 px.
        Assert.Equal(8_005_000, s.CachedPixels, 6);
    }

    [Fact]
    public void Format_prints_a_header_and_only_non_default_fields()
    {
        string text = VisualTreeReport.Format("mid zoom", Tree());
        var lines = text.Split('\n');
        Assert.Equal("# visual tree: mid zoom", lines[0]);
        Assert.Equal("# total=6 max_depth=3 not_visible=1 cached=3 cached_mpx=8.01 clipped=1 drawings=1 geometries=900", lines[1]);
        Assert.Equal("# by type: NodeContainer=2 Border=1 DrawingVisual=1 NodeCanvas=1 NodeGraphView=1", lines[2]);
        Assert.Equal("# deepest: NodeGraphView > NodeCanvas#Canvas > NodeContainer > Border", lines[3]);
        Assert.Equal("NodeGraphView c=2 size=2560x1337", lines[5]);
        Assert.Equal(" NodeCanvas#Canvas c=2 tf=S(0.25) T(10,-20)", lines[6]);
        Assert.Equal("  NodeContainer c=1 at=100.5,3 size=200x100 cache=BitmapCache@0.5", lines[7]);
        Assert.Equal("   Border size=200x100 clip", lines[8]);
        Assert.Equal("  NodeContainer size=200x100 vis=Hidden cache=BitmapCache@0.5", lines[9]);
        Assert.Equal(" DrawingVisual op=0.5 cache=BitmapCache@1 drawing=[0, 0, 4000 x 2000] geo=3/900", lines[10]);
    }

    [Fact]
    public void Matrix_text_is_short_for_identity_translate_and_uniform_scale()
    {
        Assert.Null(VisualTreeReport.Matrix(1, 0, 0, 1, 0, 0));
        Assert.Equal("T(1.5,-2)", VisualTreeReport.Matrix(1, 0, 0, 1, 1.5, -2));
        Assert.Equal("M(1,0.5,0,1,0,0)", VisualTreeReport.Matrix(1, 0.5, 0, 1, 0, 0));
    }

    [Fact]
    public void A_depth_jump_is_rejected()
    {
        var bad = new[] { new VisualRecord(0, "A"), new VisualRecord(2, "B") };
        Assert.Throws<System.ArgumentException>(() => VisualTreeReport.Summarize(bad));
    }
}

public class ImageSharpnessTests
{
    private static byte[] Image(int w, int h, System.Func<int, int, byte> lum)
    {
        var px = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = (y * w + x) * 4;
                px[i] = px[i + 1] = px[i + 2] = lum(x, y);
                px[i + 3] = 255;
            }
        return px;
    }

    [Fact]
    public void Flat_image_scores_zero_and_a_hard_edge_scores_higher_than_a_soft_one()
    {
        Assert.Equal(0, ImageSharpness.LaplacianVariance(Image(16, 16, (_, __) => 128), 16, 16, 64), 9);
        double hard = ImageSharpness.LaplacianVariance(Image(32, 8, (x, _) => x < 16 ? (byte)0 : (byte)255), 32, 8, 128);
        double soft = ImageSharpness.LaplacianVariance(Image(32, 8, (x, _) => (byte)System.Math.Clamp((x - 12) * 32, 0, 255)), 32, 8, 128);
        Assert.True(hard > 4 * soft, System.FormattableString.Invariant($"hard {hard} soft {soft}"));
    }
}
