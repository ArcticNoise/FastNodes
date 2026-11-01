using FastNodes.Core;
using Xunit;

namespace FastNodes.Core.Tests;

public class StrokeGroupsTests
{
    [Fact]
    public void Batching_groups_items_by_key_in_first_seen_order()
    {
        string red = "red", blue = "blue";
        var g = new StrokeGroups<string>();
        Assert.Equal(0, g.Add(red, out bool c1));
        Assert.Equal(1, g.Add(blue, out bool c2));
        Assert.Equal(0, g.Add(red, out bool c3));
        Assert.True(c1 && c2 && !c3);
        Assert.Equal(2, g.Count);
        Assert.Same(blue, g.KeyAt(1));
    }

    [Fact]
    public void Without_batching_every_item_is_its_own_group()
    {
        var g = new StrokeGroups<string> { Batch = false };
        for (int i = 0; i < 5; i++)
        {
            Assert.Equal(i, g.Add("red", out _));
        }
        Assert.Equal(5, g.Count);
        g.Clear();
        Assert.Equal(0, g.Count);
    }
}
