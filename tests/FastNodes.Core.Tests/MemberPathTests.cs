using FastNodes.Core;
using Xunit;

namespace FastNodes.Core.Tests;

public class MemberPathTests
{
    private sealed record Socket(string Name);
    private sealed record Link(Socket Source, Socket? Target);
    private sealed record Wrapper(Link Inner);
    private sealed class OtherLink { public string Source => "other"; }

    [Fact]
    public void Reads_simple_and_nested_paths()
    {
        var link = new Link(new Socket("a"), new Socket("b"));
        Assert.Same(link.Source, new MemberPath("Source").GetValue(link));
        Assert.Equal("b", new MemberPath("Inner.Target.Name").GetValue(new Wrapper(link)));
    }

    [Fact]
    public void Null_anywhere_on_the_path_yields_null()
    {
        Assert.Null(new MemberPath("Target.Name").GetValue(new Link(new Socket("a"), null)));
        Assert.Null(new MemberPath("Source").GetValue(null));
    }

    [Fact]
    public void Same_path_works_across_unrelated_types()
    {
        var path = new MemberPath("Source");
        var s = new Socket("x");
        Assert.Same(s, path.GetValue(new Link(s, null)));
        Assert.Equal("other", path.GetValue(new OtherLink()));
        Assert.Same(s, path.GetValue(new Link(s, null)));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("A..B")]
    public void Rejects_malformed_paths(string path)
        => Assert.Throws<ArgumentException>(() => new MemberPath(path));

    [Fact]
    public void Missing_property_names_the_type_and_member()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => new MemberPath("Nope").GetValue(new Socket("a")));
        Assert.Contains("Nope", ex.Message, StringComparison.Ordinal);
        Assert.Contains("Socket", ex.Message, StringComparison.Ordinal);
    }
}
