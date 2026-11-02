using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace FastNodes.Core.Tests;

public class SpatialIndexTests
{
    public static TheoryData<string> Kinds => new() { "grid", "linear", "tinygrid" };

    private static ISpatialIndex Make(string kind) => kind switch
    {
        "grid" => new GridIndex(),
        "tinygrid" => new GridIndex(cellSize: 8),
        _ => new LinearIndex(),
    };

    private static List<int> Query(ISpatialIndex index, Box area)
    {
        var r = new List<int>();
        index.Query(area, r);
        r.Sort();
        return r;
    }

    [Theory, MemberData(nameof(Kinds))]
    public void Finds_intersecting_items_only(string kind)
    {
        var idx = Make(kind);
        idx.Set(0, new Box(0, 0, 10, 10));
        idx.Set(1, new Box(500, 500, 10, 10));
        idx.Set(2, new Box(-300, 20, 600, 5));
        Assert.Equal(new[] { 0, 2 }, Query(idx, new Box(-5, -5, 30, 30)));
        Assert.Equal(new[] { 1 }, Query(idx, new Box(505, 505, 1, 1)));
        Assert.Empty(Query(idx, new Box(2000, 2000, 1, 1)));
        Assert.Equal(3, idx.Count);
    }

    [Theory, MemberData(nameof(Kinds))]
    public void Moving_an_item_updates_query_results(string kind)
    {
        var idx = Make(kind);
        idx.Set(7, new Box(0, 0, 10, 10));
        idx.Set(7, new Box(1000, 1000, 10, 10));
        Assert.Empty(Query(idx, new Box(0, 0, 10, 10)));
        Assert.Equal(new[] { 7 }, Query(idx, new Box(1000, 1000, 1, 1)));
        idx.Set(7, new Box(1001, 1001, 10, 10));
        Assert.Equal(new[] { 7 }, Query(idx, new Box(1010, 1010, 1, 1)));
        Assert.Equal(1, idx.Count);
    }

    [Theory, MemberData(nameof(Kinds))]
    public void Removed_and_cleared_items_disappear(string kind)
    {
        var idx = Make(kind);
        idx.Set(0, new Box(0, 0, 10, 10));
        idx.Set(1, new Box(0, 0, 10, 10));
        idx.Remove(0);
        idx.Remove(0);
        idx.Remove(99);
        Assert.Equal(new[] { 1 }, Query(idx, new Box(0, 0, 10, 10)));
        idx.Clear();
        Assert.Empty(Query(idx, new Box(0, 0, 10, 10)));
        Assert.Equal(0, idx.Count);
        idx.Set(1, new Box(0, 0, 1, 1));
        Assert.Equal(new[] { 1 }, Query(idx, new Box(0, 0, 10, 10)));
    }

    [Theory, MemberData(nameof(Kinds))]
    public void Matches_brute_force_on_random_workload(string kind)
    {
        var rng = new Random(1234);
        var idx = Make(kind);
        var truth = new Dictionary<int, Box>();
        for (int step = 0; step < 4000; step++)
        {
            int id = rng.Next(300);
            int op = rng.Next(10);
            if (op < 7)
            {
                var b = new Box(rng.Next(-3000, 3000), rng.Next(-3000, 3000), rng.Next(0, op == 0 ? 4000 : 300), rng.Next(0, 300));
                idx.Set(id, b);
                truth[id] = b;
            }
            else if (op < 9)
            {
                idx.Remove(id);
                truth.Remove(id);
            }
            else
            {
                var area = new Box(rng.Next(-3500, 3500), rng.Next(-3500, 3500), rng.Next(0, op == 9 && step % 2 == 0 ? 6000 : 800), rng.Next(0, 800));
                var expected = truth.Where(kv => kv.Value.Intersects(area)).Select(kv => kv.Key).OrderBy(x => x).ToList();
                Assert.Equal(expected, Query(idx, area));
            }
        }
        Assert.Equal(truth.Count, idx.Count);
    }

    [Fact]
    public void Grid_reports_each_item_once_even_when_it_spans_many_cells()
    {
        var idx = new GridIndex(cellSize: 10);
        idx.Set(3, new Box(0, 0, 50, 50));
        Assert.Equal(new[] { 3 }, Query(idx, new Box(0, 0, 50, 50)));
    }

    [Fact]
    public void Rejects_bad_arguments()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new GridIndex(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new GridIndex().Set(-1, default));
        Assert.Throws<ArgumentOutOfRangeException>(() => new LinearIndex().Set(-1, default));
    }
}
