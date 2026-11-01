using System;

namespace FastNodes.Core
{
    /// <summary>
    /// Sharpness score for a screen capture: variance of the 4-neighbour Laplacian of luminance. A stretched bitmap cache
    /// softens edges and lowers it. Compare two captures of the same view only; the absolute value depends on content.
    /// </summary>
    public static class ImageSharpness
    {
        /// <param name="bgra">Pixels as B, G, R, A bytes, rows <paramref name="stride"/> bytes apart.</param>
        public static double LaplacianVariance(byte[] bgra, int width, int height, int stride)
        {
            if (bgra == null)
            {
                throw new ArgumentNullException(nameof(bgra));
            }
            if (width < 3 || height < 3)
            {
                throw new ArgumentOutOfRangeException(nameof(width), "Need at least 3 x 3 pixels.");
            }
            if (stride < width * 4 || (long)stride * height > bgra.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(stride));
            }
            var lum = new double[width * height];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    int i = y * stride + x * 4;
                    lum[y * width + x] = 0.0722 * bgra[i] + 0.7152 * bgra[i + 1] + 0.2126 * bgra[i + 2];
                }
            }
            double sum = 0, sumSq = 0;
            long n = 0;
            for (int y = 1; y < height - 1; y++)
            {
                for (int x = 1; x < width - 1; x++)
                {
                    int k = y * width + x;
                    double l = lum[k - 1] + lum[k + 1] + lum[k - width] + lum[k + width] - 4 * lum[k];
                    sum += l;
                    sumSq += l * l;
                    n++;
                }
            }
            double mean = sum / n;
            return Math.Max(0, sumSq / n - mean * mean);
        }
    }
}
