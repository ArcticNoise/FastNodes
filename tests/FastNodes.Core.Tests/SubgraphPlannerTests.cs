using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace FastNodes.Core.Tests;

public class SubgraphPlannerTests
{
    private sealed class Sock
    {
        public Sock(Node node, string name, bool isInput)
        {
            Node = node;
            Name = name;
            IsInput = isInput;
        }

        public Node Node { get; }
        public string Name { get; }
        public bool IsInput { get; }
        public override string ToString() => Node.Name + "." + Name;
    }

    private sealed class Node
    {
        public Node(string name) => Name = name;

        public string Name { get; }
        public Level? Inner { get; set; }
        public List<PortBinding> Ports { get; } = new List<PortBinding>();
        public bool IsBoundary { get; set; }
    }

    private sealed class Level
    {
        public List<Node> Nodes { get; } = new List<Node>();
        public List<GraphLink> Links { get; } = new List<GraphLink>();

        public void Link(object s, object t) => Links.Add(new GraphLink(s, t, new object()));

        public void Remove(IEnumerable<GraphLink> links)
        {
            var items = new HashSet<object>(links.Select(l => l.Item!));
            Links.RemoveAll(l => items.Contains(l.Item!));
        }
    }

    private static object? NodeOf(object socket) => ((Sock)socket).Node;

    private static Level Random(int nodes, int links, int seed, out List<Node> all)
    {
        var rng = new Random(seed);
        var level = new Level();
        var outs = new List<Sock>();
        var ins = new List<Sock>();
        for (int i = 0; i < nodes; i++)
        {
            var n = new Node(FormattableString.Invariant($"n{i}"));
            level.Nodes.Add(n);
            for (int k = 0; k < 2; k++)
            {
                ins.Add(new Sock(n, FormattableString.Invariant($"i{k}"), true));
                outs.Add(new Sock(n, FormattableString.Invariant($"o{k}"), false));
            }
        }
        var seen = new HashSet<(Sock, Sock)>();
        while (level.Links.Count < links)
        {
            var s = outs[rng.Next(outs.Count)];
            var t = ins[rng.Next(ins.Count)];
            if (seen.Add((s, t)))
            {
                level.Link(s, t);
            }
        }
        all = level.Nodes.ToList();
        return level;
    }

    private static List<string> Topology(Level level)
        => level.Links.Select(l => l.Source + ">" + l.Target).OrderBy(x => x, StringComparer.Ordinal).ToList();

    private static void AssertConsistent(Level level)
    {
        var nodes = new HashSet<Node>(level.Nodes);
        foreach (var l in level.Links)
        {
            var s = (Sock)l.Source;
            var t = (Sock)l.Target;
            Assert.False(s.IsInput, "source is an output");
            Assert.True(t.IsInput, "target is an input");
            Assert.Contains(s.Node, nodes);
            Assert.Contains(t.Node, nodes);
        }
        foreach (var n in level.Nodes.Where(n => n.Inner != null))
        {
            AssertConsistent(n.Inner!);
        }
    }

    private static void AddPorts(Node meg, Level parent, IReadOnlyList<SubgraphPort> ports)
    {
        foreach (var p in ports)
        {
            bool input = p.Direction == ESocketDirection.Input;
            var outer = new Sock(meg, "p" + p.Key, input);
            var b = new Node("b" + p.Key) { IsBoundary = true };
            var inner = new Sock(b, "s", !input);
            meg.Inner!.Nodes.Add(b);
            meg.Ports.Add(new PortBinding(outer, inner, p.Direction));
            foreach (var o in p.Outer)
            {
                if (input)
                {
                    parent.Link(o, outer);
                }
                else
                {
                    parent.Link(outer, o);
                }
            }
            foreach (var i in p.Inner)
            {
                if (input)
                {
                    meg.Inner.Link(inner, i);
                }
                else
                {
                    meg.Inner.Link(i, inner);
                }
            }
        }
    }

    private static Node Collapse(Level level, IReadOnlyList<Node> nodes, string name = "G")
    {
        var plan = SubgraphPlanner.PlanCollapse(nodes.Cast<object>().ToList(), level.Links.ToList(), NodeOf);
        var meg = new Node(name) { Inner = new Level() };
        foreach (var n in nodes)
        {
            level.Nodes.Remove(n);
            meg.Inner.Nodes.Add(n);
        }
        level.Remove(plan.Inside);
        meg.Inner.Links.AddRange(plan.Inside);
        level.Remove(plan.Removed);
        level.Nodes.Add(meg);
        AddPorts(meg, level, plan.Ports);
        return meg;
    }

    private static ExpandPlan Expand(Level level, Node meg)
    {
        var plan = SubgraphPlanner.PlanExpand(level.Links.ToList(), meg.Ports, meg.Inner!.Links);
        level.Remove(plan.Removed);
        level.Nodes.Remove(meg);
        level.Nodes.AddRange(meg.Inner.Nodes.Where(n => !n.IsBoundary));
        level.Links.AddRange(plan.Outside);
        foreach (var l in plan.Added)
        {
            level.Link(l.Source, l.Target);
        }
        return plan;
    }

    private static MergePlan Merge(Level level, Node meg, IReadOnlyList<Node> nodes)
    {
        var plan = SubgraphPlanner.PlanMerge(nodes.Cast<object>().ToList(), level.Links.ToList(), NodeOf, meg.Ports.ToList(), meg.Inner!.Links.ToList());
        var inner = meg.Inner;
        foreach (var n in nodes)
        {
            level.Nodes.Remove(n);
            inner.Nodes.Add(n);
        }
        level.Remove(plan.Inside);
        inner.Links.AddRange(plan.Inside);
        level.Remove(plan.Removed);
        foreach (var l in plan.Added)
        {
            inner.Link(l.Source, l.Target);
        }
        foreach (var d in plan.Dropped)
        {
            Assert.DoesNotContain(level.Links, l => l.Source == d.Outer || l.Target == d.Outer);
            meg.Ports.Remove(d);
            inner.Nodes.Remove(((Sock)d.Inner).Node);
            inner.Links.RemoveAll(l => l.Source == d.Inner || l.Target == d.Inner);
        }
        AddPorts(meg, level, plan.Ports);
        return plan;
    }

    [Fact]
    public void One_input_per_outside_source_and_one_output_per_inside_source()
    {
        var level = Random(0, 0, 0, out _);
        var a = new Node("a");
        var b = new Node("b");
        var c = new Node("c");
        var d = new Node("d");
        level.Nodes.AddRange(new[] { a, b, c, d });
        var ao = new Sock(a, "o", false);
        var bi = new Sock(b, "i", true);
        var ci = new Sock(c, "i", true);
        var co = new Sock(c, "o", false);
        var di = new Sock(d, "i", true);
        var di2 = new Sock(d, "j", true);
        level.Link(ao, bi);
        level.Link(ao, ci);
        level.Link(co, di);
        level.Link(co, di2);
        var plan = SubgraphPlanner.PlanCollapse(new object[] { b, c }, level.Links, NodeOf);
        Assert.Equal(2, plan.Ports.Count);
        Assert.Equal(ESocketDirection.Input, plan.Ports[0].Direction);
        Assert.Same(ao, plan.Ports[0].Key);
        Assert.Equal(new object[] { bi, ci }, plan.Ports[0].Inner);
        Assert.Equal(ESocketDirection.Output, plan.Ports[1].Direction);
        Assert.Equal(new object[] { di, di2 }, plan.Ports[1].Outer);
        Assert.Empty(plan.Inside);
        Assert.Equal(4, plan.Removed.Count);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void Collapse_then_expand_restores_the_topology(int seed)
    {
        var level = Random(30, 80, seed, out var all);
        var before = Topology(level);
        var pick = all.Where((_, i) => (i * 7 + seed) % 3 == 0).ToList();
        var meg = Collapse(level, pick);
        AssertConsistent(level);
        Assert.Equal(all.Count - pick.Count + 1, level.Nodes.Count);
        Expand(level, meg);
        AssertConsistent(level);
        Assert.Equal(before, Topology(level));
        Assert.Equal(all.Count, level.Nodes.Count);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void Collapse_merge_expand_restores_the_topology(int seed)
    {
        var level = Random(30, 90, seed, out var all);
        var before = Topology(level);
        var meg = Collapse(level, all.Where((_, i) => i % 3 == 0).ToList());
        var merged = all.Where((_, i) => i % 3 == 1 && i % 2 == 0).ToList();
        Merge(level, meg, merged);
        AssertConsistent(level);
        Merge(level, meg, all.Where((_, i) => i % 3 == 2 && i % 4 == 1).ToList());
        AssertConsistent(level);
        Expand(level, meg);
        AssertConsistent(level);
        Assert.Equal(before, Topology(level));
        Assert.Equal(all.Count, level.Nodes.Count);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Nested_subgraphs_round_trip(int seed)
    {
        var level = Random(40, 120, seed, out var all);
        var before = Topology(level);
        var inner = Collapse(level, all.Take(10).ToList(), "G1");
        var outerNodes = all.Skip(10).Take(10).Cast<Node>().Append(inner).ToList();
        var outer = Collapse(level, outerNodes, "G2");
        AssertConsistent(level);
        Expand(level, outer);
        Expand(level, inner);
        AssertConsistent(level);
        Assert.Equal(before, Topology(level));
    }

    [Fact]
    public void Merge_absorbs_links_to_the_meganode_and_drops_unused_ports()
    {
        // a -> b -> c: collapse b, then merge a. The input b had (fed only by a) goes away; the output stays (it feeds c).
        var level = Random(0, 0, 0, out _);
        var a = new Node("a");
        var b = new Node("b");
        var c = new Node("c");
        level.Nodes.AddRange(new[] { a, b, c });
        level.Link(new Sock(a, "o", false), new Sock(b, "i", true));
        var bo = new Sock(b, "o", false);
        level.Link(bo, new Sock(c, "i", true));
        var before = Topology(level);
        var meg = Collapse(level, new[] { b });
        Assert.Equal(2, meg.Ports.Count);
        var plan = Merge(level, meg, new[] { a });
        Assert.Single(plan.Dropped);
        Assert.Equal(ESocketDirection.Input, plan.Dropped[0].Direction);
        Assert.Empty(plan.Ports);
        Assert.Single(meg.Ports);
        Assert.Equal(new[] { "a.o>b.i", "b.o>bb.o.s" }, Topology(meg.Inner!));
        Expand(level, meg);
        Assert.Equal(before, Topology(level));
    }

    [Fact]
    public void Merge_reuses_an_input_fed_by_the_same_outside_source()
    {
        var level = Random(0, 0, 0, out _);
        var a = new Node("a");
        var b = new Node("b");
        var c = new Node("c");
        level.Nodes.AddRange(new[] { a, b, c });
        var ao = new Sock(a, "o", false);
        level.Link(ao, new Sock(b, "i", true));
        level.Link(ao, new Sock(c, "i", true));
        var before = Topology(level);
        var meg = Collapse(level, new[] { b });
        var plan = Merge(level, meg, new[] { c });
        Assert.Empty(plan.Ports);
        Assert.Empty(plan.Dropped);
        Assert.Single(meg.Ports);
        Assert.Single(level.Links);
        Expand(level, meg);
        Assert.Equal(before, Topology(level));
    }

    [Fact]
    public void Pass_through_ports_round_trip()
    {
        // a -> [in -> out] -> c, with a user-made pass-through inside an otherwise empty subgraph. Merging a and c
        // drops both ports and wires a to c inside.
        var level = Random(0, 0, 0, out _);
        var a = new Node("a");
        var c = new Node("c");
        var x = new Node("x");
        level.Nodes.AddRange(new[] { a, c, x });
        var ao = new Sock(a, "o", false);
        var ci = new Sock(c, "i", true);
        level.Link(ao, ci);
        var meg = Collapse(level, new[] { x });
        Assert.Empty(meg.Ports);
        // Reroute a -> c through two user-added ports.
        level.Links.Clear();
        AddPorts(meg, level, new[]
        {
            new SubgraphPort(ESocketDirection.Input, ao, new object[] { ao }, Array.Empty<object>()),
            new SubgraphPort(ESocketDirection.Output, ci, new object[] { ci }, Array.Empty<object>()),
        });
        meg.Inner!.Link(meg.Ports[0].Inner, meg.Ports[1].Inner);
        var flat = SubgraphPlanner.PlanExpand(level.Links, meg.Ports, meg.Inner.Links);
        Assert.Equal(new[] { "a.o>c.i" }, flat.Added.Select(l => l.Source + ">" + l.Target));
        var plan = Merge(level, meg, new[] { a, c });
        Assert.Equal(2, plan.Dropped.Count);
        Assert.Empty(meg.Ports);
        Assert.Equal(new[] { "a.o>c.i" }, Topology(meg.Inner));
        Assert.Empty(level.Links);
    }

    [Fact]
    public void Unconnected_user_ports_survive_a_merge()
    {
        var level = Random(6, 12, 9, out var all);
        var meg = Collapse(level, all.Take(2).ToList());
        int before = meg.Ports.Count;
        AddPorts(meg, level, new[] { new SubgraphPort(ESocketDirection.Input, "extra", Array.Empty<object>(), Array.Empty<object>()) });
        var plan = Merge(level, meg, all.Skip(2).Take(2).ToList());
        Assert.DoesNotContain(plan.Dropped, d => ((Sock)d.Outer).Name == "pextra");
        Assert.Contains(meg.Ports, p => ((Sock)p.Outer).Name == "pextra");
        Assert.Equal(before + 1 - plan.Dropped.Count + plan.Ports.Count, meg.Ports.Count);
    }
}
