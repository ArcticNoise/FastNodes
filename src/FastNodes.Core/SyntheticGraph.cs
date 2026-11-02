using System;
using System.Collections.Generic;

namespace FastNodes.Core
{
    /// <summary>
    /// Deterministic acyclic test graph laid out in columns, shared by benchmarks, tests, and the demo's
    /// stress presets so every measurement runs on the same shape.
    /// </summary>
    public sealed class SyntheticGraph
    {
        public const double NodeWidth = 180;
        public const double ColumnSpacing = 280;
        public const double RowSpacing = 190;
        public const int SocketsPerSide = 4;
        public const double HeaderHeight = 28;
        public const double SocketPitch = 24;

        public List<NodeSpec> Nodes { get; } = new List<NodeSpec>();
        public List<LinkSpec> Links { get; } = new List<LinkSpec>();
        public int Columns { get; private set; }

        public static double NodeHeight => HeaderHeight + SocketsPerSide * SocketPitch + 8;
        public static Vec InputOffset(int i) => new Vec(0, HeaderHeight + SocketPitch * (i + 0.5));
        public static Vec OutputOffset(int i) => new Vec(NodeWidth, HeaderHeight + SocketPitch * (i + 0.5));

        /// <param name="longLinkFraction">Share of links whose target may sit in any later column and any row, so they span the graph.</param>
        public static SyntheticGraph Generate(int nodeCount, int linkCount, int seed = 42, int kinds = 4, double longLinkFraction = 0)
        {
            if (nodeCount < 2 && linkCount > 0)
            {
                throw new ArgumentException("Links need at least two nodes.", nameof(linkCount));
            }
            var g = new SyntheticGraph();
            var rng = new Random(seed);
            int cols = Math.Max(2, (int)Math.Ceiling(Math.Sqrt(nodeCount * 1.6)));
            g.Columns = cols;
            for (int i = 0; i < nodeCount; i++)
            {
                int col = i % cols, row = i / cols;
                g.Nodes.Add(new NodeSpec(new Box(col * ColumnSpacing, row * RowSpacing, NodeWidth, NodeHeight), i % kinds));
            }
            int maxLinks = nodeCount * SocketsPerSide * SocketsPerSide * 3;
            if (linkCount > maxLinks)
            {
                throw new ArgumentOutOfRangeException(nameof(linkCount), FormattableString.Invariant($"At most {maxLinks} links fit {nodeCount} nodes."));
            }
            var seen = new HashSet<long>();
            int guard = 0;
            while (g.Links.Count < linkCount && guard++ < linkCount * 50)
            {
                int src = rng.Next(nodeCount);
                int srcCol = src % cols;
                if (srcCol == cols - 1)
                {
                    continue;
                }
                int rows = (nodeCount + cols - 1) / cols;
                int dstCol, dstRow;
                // The fraction check draws from rng only when long links are on, so default graphs keep their shape.
                if (longLinkFraction > 0 && rng.NextDouble() < longLinkFraction)
                {
                    dstCol = srcCol + 1 + rng.Next(cols - 1 - srcCol);
                    dstRow = rng.Next(rows);
                }
                else
                {
                    dstCol = Math.Min(cols - 1, srcCol + 1 + rng.Next(Math.Min(3, cols - 1 - srcCol)));
                    int srcRow = src / cols;
                    dstRow = Math.Max(0, Math.Min(rows - 1, srcRow + rng.Next(-3, 4)));
                }
                int dst = dstRow * cols + dstCol;
                if (dst >= nodeCount)
                {
                    continue;
                }
                int so = rng.Next(SocketsPerSide), ti = rng.Next(SocketsPerSide);
                long key = ((long)src * SocketsPerSide + so) * 1_000_000L + dst * SocketsPerSide + ti;
                if (!seen.Add(key))
                {
                    continue;
                }
                g.Links.Add(new LinkSpec(src, so, dst, ti));
            }
            if (g.Links.Count < linkCount)
            {
                throw new InvalidOperationException(FormattableString.Invariant($"Generated {g.Links.Count} of {linkCount} links."));
            }
            return g;
        }

        /// <summary>Loads this layout into <paramref name="graph"/>; returns the node handles in spec order.</summary>
        public NodeId[] LoadInto(Graph graph, out SocketId[] inputs, out SocketId[] outputs)
        {
            var nodes = new NodeId[Nodes.Count];
            inputs = new SocketId[Nodes.Count * SocketsPerSide];
            outputs = new SocketId[Nodes.Count * SocketsPerSide];
            for (int i = 0; i < Nodes.Count; i++)
            {
                nodes[i] = graph.AddNode(Nodes[i].Bounds);
                for (int s = 0; s < SocketsPerSide; s++)
                {
                    inputs[i * SocketsPerSide + s] = graph.AddSocket(nodes[i], ESocketDirection.Input, InputOffset(s), 6);
                    outputs[i * SocketsPerSide + s] = graph.AddSocket(nodes[i], ESocketDirection.Output, OutputOffset(s), 6);
                }
            }
            foreach (var l in Links)
            {
                graph.Connect(outputs[l.SourceNode * SocketsPerSide + l.SourceSocket], inputs[l.TargetNode * SocketsPerSide + l.TargetSocket]);
            }
            return nodes;
        }
    }
}
