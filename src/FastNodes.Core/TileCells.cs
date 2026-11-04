using System;
using System.Collections.Generic;

namespace FastNodes.Core
{
    /// <summary>
    /// A tile split into a grid of cells, so a local change redraws only the cells it touches instead of the whole tile.
    /// Cells are numbered row by row: <c>y * Divisions + x</c>.
    /// </summary>
    public static class TileCells
    {
        /// <summary>Cells per tile edge: 8 cells of 64 device pixels in a 512 px tile, on whole pixels like the tile edges.</summary>
        public const int Divisions = 8;

        /// <summary>
        /// Most dirty cells a tile patches; more redraw the whole tile. Past half the tile the patch draws about as many wires
        /// as the tile does.
        /// </summary>
        public const int MaxPatchCells = Divisions * Divisions / 2;

        /// <summary>Adds the cells of tile <paramref name="k"/> that <paramref name="area"/> (grid space) intersects.</summary>
        public static void Mark(Box area, TileKey k, double worldSize, HashSet<int> into)
        {
            if (!(worldSize > 0))
            {
                throw new ArgumentOutOfRangeException(nameof(worldSize), worldSize, "Tile size must be positive.");
            }
            double cell = worldSize / Divisions;
            double ox = k.X * worldSize, oy = k.Y * worldSize;
            int x0 = Clamp((int)Math.Floor((area.X - ox) / cell)), x1 = Clamp((int)Math.Ceiling((area.Right - ox) / cell) - 1);
            int y0 = Clamp((int)Math.Floor((area.Y - oy) / cell)), y1 = Clamp((int)Math.Ceiling((area.Bottom - oy) / cell) - 1);
            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    into.Add(y * Divisions + x);
                }
            }
        }

        /// <summary>Cell <paramref name="cell"/> of tile <paramref name="k"/> in grid space.</summary>
        public static Box CellBox(TileKey k, double worldSize, int cell)
        {
            double size = worldSize / Divisions;
            return new Box(k.X * worldSize + (cell % Divisions) * size, k.Y * worldSize + (cell / Divisions) * size, size, size);
        }

        private static int Clamp(int i) => Math.Max(0, Math.Min(Divisions - 1, i));
    }
}
