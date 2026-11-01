using System.Linq;
using FastNodes.Core;
using Xunit;

namespace FastNodes.Core.Tests;

public class ImageSharpnessTests
{
    private static byte[] Image(int w, int h, System.Func<int, int, byte> lum)
    {
        var px = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int i = (y * w + x) * 4;
                px[i] = px[i + 1] = px[i + 2] = lum(x, y);
                px[i + 3] = 255;
            }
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
