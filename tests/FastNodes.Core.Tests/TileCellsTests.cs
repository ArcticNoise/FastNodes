using System.Collections.Generic;
using FastNodes.Core;
using Xunit;

public class TileCellsTests
{
    [Fact]
    public void Marks_only_the_cells_a_narrow_box_crosses()
    {
        var cells = new HashSet<int>();
        // Tile (1, 0) of 512 world units: cells are 64 wide. A box 10 wide inside cell column 2, rows 0-1.
        TileCells.Mark(new Box(512 + 130, 10, 10, 100), new TileKey(1, 0), 512, cells);
        Assert.Equal(new HashSet<int> { 2, 10 }, cells);
    }

    [Fact]
    public void A_box_past_the_tile_clamps_to_its_edge_cells()
    {
        var cells = new HashSet<int>();
        TileCells.Mark(new Box(-100, 500, 50, 100), new TileKey(0, 0), 512, cells);
        Assert.Equal(new HashSet<int> { 56 }, cells);
    }

    [Fact]
    public void Cell_boxes_tile_the_tile_exactly()
    {
        var k = new TileKey(-1, 2);
        Assert.Equal(new Box(-512, 1024, 64, 64), TileCells.CellBox(k, 512, 0));
        Assert.Equal(new Box(-64, 1024 + 448, 64, 64), TileCells.CellBox(k, 512, TileCells.Divisions * TileCells.Divisions - 1));
    }
}
