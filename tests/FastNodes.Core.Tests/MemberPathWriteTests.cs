using System;
using FastNodes.Core;
using Xunit;

namespace FastNodes.Core.Tests;

public class MemberPathWriteTests
{
    private struct P { public double X; }
    private sealed class Inner { public P Pos { get; set; } public bool On { get; set; } public int ReadOnly => 1; }
    private sealed class Outer { public Inner? In { get; set; } = new Inner(); }

    [Fact]
    public void Writes_a_nested_property()
    {
        var o = new Outer();
        Assert.True(new MemberPath("In.Pos").SetValue(o, new P { X = 3 }));
        Assert.Equal(3, o.In!.Pos.X);
        Assert.True(new MemberPath("In.On").SetValue(o, true));
        Assert.True(o.In.On);
    }

    [Fact]
    public void Null_step_returns_false()
    {
        Assert.False(new MemberPath("In.On").SetValue(new Outer { In = null }, true));
    }

    [Fact]
    public void Read_only_property_throws()
    {
        Assert.Throws<InvalidOperationException>(() => new MemberPath("In.ReadOnly").SetValue(new Outer(), 2));
    }

    [Fact]
    public void FirstName_is_the_notifying_property()
    {
        Assert.Equal("In", new MemberPath("In.Pos").FirstName);
    }
}
