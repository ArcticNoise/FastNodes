using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace FastNodes.Core
{
    /// <summary>
    /// Works out how creating, dissolving and merging subgraphs rewires connections, without touching any graph: the view
    /// model applies the returned plan. Socket and node items are compared by reference. Every plan keeps the flattened
    /// topology: expanding a subgraph gives back the links that collapsing (and merging) replaced.
    /// </summary>
    public static class SubgraphPlanner
    {
        /// <summary>
        /// Plans a subgraph made of <paramref name="nodes"/>. <paramref name="links"/> are the parent graph's links and
        /// <paramref name="nodeOf"/> maps a socket item to its node item. Each outside output that feeds the selection
        /// becomes one input (its boundary node fans out to every inside target); each inside output that feeds the rest
        /// of the graph becomes one output.
        /// </summary>
        public static CollapsePlan PlanCollapse(IReadOnlyList<object> nodes, IReadOnlyList<GraphLink> links, Func<object, object?> nodeOf)
        {
            var set = Set(nodes);
            var inside = new List<GraphLink>();
            var removed = new List<GraphLink>();
            var inputs = new Grouping();
            var outputs = new Grouping();
            foreach (var l in links)
            {
                bool s = In(set, nodeOf(l.Source));
                bool t = In(set, nodeOf(l.Target));
                if (s && t)
                {
                    inside.Add(l);
                }
                else if (t)
                {
                    removed.Add(l);
                    inputs.Add(l.Source, l.Target);
                }
                else if (s)
                {
                    removed.Add(l);
                    outputs.Add(l.Source, l.Target);
                }
            }
            var ports = new List<SubgraphPort>();
            inputs.AddInputs(ports);
            outputs.AddOutputs(ports);
            return new CollapsePlan(nodes, inside, removed, ports);
        }

        /// <summary>
        /// Plans dissolving a subgraph. <paramref name="parentLinks"/> are the parent graph's links, <paramref name="ports"/>
        /// the subgraph's boundary sockets and <paramref name="innerLinks"/> the links inside it. Every outside source of
        /// an input is connected to every inside target of its boundary node, and every inside source of an output to
        /// every outside target; an input wired straight to an output inside connects their outside ends.
        /// </summary>
        public static ExpandPlan PlanExpand(IReadOnlyList<GraphLink> parentLinks, IReadOnlyList<PortBinding> ports, IReadOnlyList<GraphLink> innerLinks)
        {
            var outerIn = new Dictionary<object, int>(Ref.Instance);
            var outerOut = new Dictionary<object, int>(Ref.Instance);
            var innerIn = new Dictionary<object, int>(Ref.Instance);
            var innerOut = new Dictionary<object, int>(Ref.Instance);
            for (int i = 0; i < ports.Count; i++)
            {
                var p = ports[i];
                (p.Direction == ESocketDirection.Input ? outerIn : outerOut)[p.Outer] = i;
                (p.Direction == ESocketDirection.Input ? innerIn : innerOut)[p.Inner] = i;
            }
            var feeds = Lists(ports.Count);    // per port: outside sources of an input, inside sources of an output
            var fed = Lists(ports.Count);      // per port: inside targets of an input, outside targets of an output
            var removed = new List<GraphLink>();
            foreach (var l in parentLinks)
            {
                if (outerIn.TryGetValue(l.Target, out int p))
                {
                    removed.Add(l);
                    feeds[p].Add(l.Source);
                }
                else if (outerOut.TryGetValue(l.Source, out p))
                {
                    removed.Add(l);
                    fed[p].Add(l.Target);
                }
            }
            var outside = new List<GraphLink>();
            var through = new List<(int From, int To)>();
            foreach (var l in innerLinks)
            {
                bool fromPort = innerIn.TryGetValue(l.Source, out int pi);
                bool toPort = innerOut.TryGetValue(l.Target, out int po);
                if (fromPort && toPort)
                {
                    through.Add((pi, po));
                }
                else if (fromPort)
                {
                    fed[pi].Add(l.Target);
                }
                else if (toPort)
                {
                    feeds[po].Add(l.Source);
                }
                else
                {
                    outside.Add(l);
                }
            }
            var added = new LinkSet();
            for (int i = 0; i < ports.Count; i++)
            {
                foreach (var s in feeds[i])
                {
                    foreach (var t in fed[i])
                    {
                        added.Add(s, t);
                    }
                }
            }
            foreach (var (from, to) in through)
            {
                foreach (var s in feeds[from])
                {
                    foreach (var t in fed[to])
                    {
                        added.Add(s, t);
                    }
                }
            }
            return new ExpandPlan(removed, outside, added.Links);
        }

        /// <summary>
        /// Plans moving <paramref name="nodes"/> into the existing subgraph whose boundary sockets are
        /// <paramref name="ports"/> and inner links <paramref name="innerLinks"/>. <paramref name="parentLinks"/> and
        /// <paramref name="nodeOf"/> describe the parent graph, which holds both the nodes and the meganode. Links between
        /// the nodes and the meganode are bridged inside; a boundary socket whose outside links were all such links is
        /// dropped. Links between the nodes and the rest of the graph become new boundary sockets, except that an outside
        /// output already feeding an input of the subgraph reuses that input.
        /// </summary>
        public static MergePlan PlanMerge(
            IReadOnlyList<object> nodes,
            IReadOnlyList<GraphLink> parentLinks,
            Func<object, object?> nodeOf,
            IReadOnlyList<PortBinding> ports,
            IReadOnlyList<GraphLink> innerLinks)
        {
            var set = Set(nodes);
            var outer = new Dictionary<object, int>(Ref.Instance);
            var inner = new Dictionary<object, int>(Ref.Instance);
            for (int i = 0; i < ports.Count; i++)
            {
                outer[ports[i].Outer] = i;
                inner[ports[i].Inner] = i;
            }
            int[] links = new int[ports.Count];
            int[] absorbed = new int[ports.Count];
            var feeding = new Dictionary<object, int>(Ref.Instance);   // outside source -> input port it feeds
            foreach (var l in parentLinks)
            {
                if (outer.TryGetValue(l.Target, out int p) || outer.TryGetValue(l.Source, out p))
                {
                    links[p]++;
                    if (ports[p].Direction == ESocketDirection.Input && !In(set, nodeOf(l.Source)) && !feeding.ContainsKey(l.Source))
                    {
                        feeding[l.Source] = p;
                    }
                }
            }
            var fanOut = Lists(ports.Count);   // per input port: inside targets of its boundary node
            var fanIn = Lists(ports.Count);    // per output port: inside sources of its boundary node
            foreach (var l in innerLinks)
            {
                if (inner.TryGetValue(l.Source, out int p) && ports[p].Direction == ESocketDirection.Input)
                {
                    fanOut[p].Add(l.Target);
                }
                if (inner.TryGetValue(l.Target, out p) && ports[p].Direction == ESocketDirection.Output)
                {
                    fanIn[p].Add(l.Source);
                }
            }
            var inside = new List<GraphLink>();
            var removed = new List<GraphLink>();
            var bridges = new List<GraphLink>();
            var reuse = new List<GraphLink>();
            var newIn = new Grouping();
            var newOut = new Grouping();
            var fromNodes = Lists(ports.Count);   // per input port: merged sources that fed it
            var toNodes = Lists(ports.Count);     // per output port: merged targets it fed
            foreach (var l in parentLinks)
            {
                bool s = In(set, nodeOf(l.Source));
                bool t = In(set, nodeOf(l.Target));
                if (s && t)
                {
                    inside.Add(l);
                }
                else if (s && outer.TryGetValue(l.Target, out int p))
                {
                    removed.Add(l);
                    absorbed[p]++;
                    fromNodes[p].Add(l.Source);
                    foreach (var u in fanOut[p])
                    {
                        bridges.Add(new GraphLink(l.Source, u));
                    }
                }
                else if (t && outer.TryGetValue(l.Source, out p))
                {
                    removed.Add(l);
                    absorbed[p]++;
                    toNodes[p].Add(l.Target);
                    foreach (var w in fanIn[p])
                    {
                        bridges.Add(new GraphLink(w, l.Target));
                    }
                }
                else if (s)
                {
                    removed.Add(l);
                    newOut.Add(l.Source, l.Target);
                }
                else if (t)
                {
                    removed.Add(l);
                    if (feeding.TryGetValue(l.Source, out p))
                    {
                        reuse.Add(new GraphLink(ports[p].Inner, l.Target));
                    }
                    else
                    {
                        newIn.Add(l.Source, l.Target);
                    }
                }
            }
            var dropped = new List<PortBinding>();
            var gone = new bool[ports.Count];
            for (int i = 0; i < ports.Count; i++)
            {
                if (absorbed[i] > 0 && absorbed[i] == links[i])
                {
                    gone[i] = true;
                    dropped.Add(ports[i]);
                }
            }
            // A bridge can end on a boundary node that is dropped (an input wired straight to an output inside); it then
            // connects the merged nodes on both sides directly.
            var added = new LinkSet();
            foreach (var b in bridges)
            {
                bool fromGone = inner.TryGetValue(b.Source, out int ps) && gone[ps];
                bool toGone = inner.TryGetValue(b.Target, out int pt) && gone[pt];
                var sources = fromGone ? fromNodes[ps] : new List<object> { b.Source };
                var targets = toGone ? toNodes[pt] : new List<object> { b.Target };
                foreach (var x in sources)
                {
                    foreach (var y in targets)
                    {
                        added.Add(x, y);
                    }
                }
            }
            foreach (var r in reuse)
            {
                added.Add(r.Source, r.Target);
            }
            var newPorts = new List<SubgraphPort>();
            newIn.AddInputs(newPorts);
            newOut.AddOutputs(newPorts);
            return new MergePlan(nodes, inside, removed, added.Links, dropped, newPorts);
        }

        private static HashSet<object> Set(IReadOnlyList<object> nodes)
        {
            var set = new HashSet<object>(Ref.Instance);
            foreach (var n in nodes)
            {
                set.Add(n);
            }
            return set;
        }

        private static bool In(HashSet<object> set, object? node) => node != null && set.Contains(node);

        private static List<object>[] Lists(int count)
        {
            var lists = new List<object>[count];
            for (int i = 0; i < count; i++)
            {
                lists[i] = new List<object>();
            }
            return lists;
        }

        /// <summary>Links keyed by one socket, in first-seen order, with the other ends in first-seen order.</summary>
        private sealed class Grouping
        {
            private readonly Dictionary<object, List<object>> _byKey = new Dictionary<object, List<object>>(Ref.Instance);
            private readonly List<object> _keys = new List<object>();

            public void Add(object source, object target)
            {
                if (!_byKey.TryGetValue(source, out var list))
                {
                    list = new List<object>();
                    _byKey[source] = list;
                    _keys.Add(source);
                }
                list.Add(target);
            }

            public void AddInputs(List<SubgraphPort> ports)
            {
                foreach (var k in _keys)
                {
                    ports.Add(new SubgraphPort(ESocketDirection.Input, k, new[] { k }, _byKey[k]));
                }
            }

            public void AddOutputs(List<SubgraphPort> ports)
            {
                foreach (var k in _keys)
                {
                    ports.Add(new SubgraphPort(ESocketDirection.Output, k, _byKey[k], new[] { k }));
                }
            }
        }

        /// <summary>New links without repeats, in first-added order.</summary>
        private sealed class LinkSet
        {
            private readonly HashSet<(object, object)> _seen = new HashSet<(object, object)>(PairRef.Instance);

            public List<GraphLink> Links { get; } = new List<GraphLink>();

            public void Add(object source, object target)
            {
                if (_seen.Add((source, target)))
                {
                    Links.Add(new GraphLink(source, target));
                }
            }
        }

        private sealed class Ref : IEqualityComparer<object>
        {
            public static readonly Ref Instance = new Ref();

            public new bool Equals(object? x, object? y) => ReferenceEquals(x, y);

            public int GetHashCode(object obj) => RuntimeHelpers.GetHashCode(obj);
        }

        private sealed class PairRef : IEqualityComparer<(object, object)>
        {
            public static readonly PairRef Instance = new PairRef();

            public bool Equals((object, object) x, (object, object) y) => ReferenceEquals(x.Item1, y.Item1) && ReferenceEquals(x.Item2, y.Item2);

            public int GetHashCode((object, object) obj) => (RuntimeHelpers.GetHashCode(obj.Item1) * 397) ^ RuntimeHelpers.GetHashCode(obj.Item2);
        }
    }
}
