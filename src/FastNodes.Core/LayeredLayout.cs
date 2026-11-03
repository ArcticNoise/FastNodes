using System;
using System.Collections.Generic;

namespace FastNodes.Core
{
    /// <summary>
    /// Layered (Sugiyama-style) layout: data flows left to right. Breaks cycles by reversing back edges, assigns layers by
    /// longest path, reduces crossings with barycenter sweeps and places nodes so that no two overlap. Edges that span
    /// several layers get no dummy nodes; their ends still pull on each other's order and height.
    /// The result is deterministic for the same input.
    /// </summary>
    public static class LayeredLayout
    {
        /// <summary>
        /// Returns a top-left position per node, with the layout's top-left corner at (0, 0).
        /// Self loops and edges with an index out of range are ignored.
        /// </summary>
        public static Vec[] Arrange(IReadOnlyList<Vec> sizes, IReadOnlyList<LayoutEdge> edges, LayoutOptions? options = null)
        {
            if (sizes == null)
            {
                throw new ArgumentNullException(nameof(sizes));
            }
            if (edges == null)
            {
                throw new ArgumentNullException(nameof(edges));
            }
            options ??= new LayoutOptions();
            int n = sizes.Count;
            var result = new Vec[n];
            if (n == 0)
            {
                return result;
            }
            var dag = BreakCycles(n, edges);
            var preds = Adjacency(n, dag, false);
            var succs = Adjacency(n, dag, true);
            var layer = AssignLayers(n, preds, succs);
            var layers = Order(n, layer, preds, succs, Math.Max(0, options.Sweeps));
            Place(sizes, layers, preds, succs, options, result);
            return result;
        }

        #region Cycles

        // Depth-first in index order; an edge into a node still on the stack closes a cycle and is reversed.
        private static List<LayoutEdge> BreakCycles(int n, IReadOnlyList<LayoutEdge> edges)
        {
            var outs = new List<int>[n];
            for (int i = 0; i < edges.Count; i++)
            {
                var e = edges[i];
                if (e.Source == e.Target || (uint)e.Source >= (uint)n || (uint)e.Target >= (uint)n)
                {
                    continue;
                }
                (outs[e.Source] ??= new List<int>()).Add(i);
            }
            var state = new byte[n]; // 0 new, 1 on stack, 2 done
            var reversed = new bool[edges.Count];
            var stack = new Stack<(int Node, int Next)>();
            for (int root = 0; root < n; root++)
            {
                if (state[root] != 0)
                {
                    continue;
                }
                state[root] = 1;
                stack.Push((root, 0));
                while (stack.Count > 0)
                {
                    var (v, next) = stack.Pop();
                    var list = outs[v];
                    if (list == null || next >= list.Count)
                    {
                        state[v] = 2;
                        continue;
                    }
                    stack.Push((v, next + 1));
                    int ei = list[next];
                    int w = edges[ei].Target;
                    if (state[w] == 1)
                    {
                        reversed[ei] = true;
                    }
                    else if (state[w] == 0)
                    {
                        state[w] = 1;
                        stack.Push((w, 0));
                    }
                }
            }
            var dag = new List<LayoutEdge>(edges.Count);
            for (int i = 0; i < edges.Count; i++)
            {
                var e = edges[i];
                if (e.Source == e.Target || (uint)e.Source >= (uint)n || (uint)e.Target >= (uint)n)
                {
                    continue;
                }
                dag.Add(reversed[i] ? new LayoutEdge(e.Target, e.Source) : e);
            }
            return dag;
        }

        private static int[][] Adjacency(int n, List<LayoutEdge> dag, bool outgoing)
        {
            var count = new int[n];
            foreach (var e in dag)
            {
                count[outgoing ? e.Source : e.Target]++;
            }
            var adj = new int[n][];
            for (int i = 0; i < n; i++)
            {
                adj[i] = count[i] == 0 ? Array.Empty<int>() : new int[count[i]];
                count[i] = 0;
            }
            foreach (var e in dag)
            {
                int from = outgoing ? e.Source : e.Target;
                adj[from][count[from]++] = outgoing ? e.Target : e.Source;
            }
            return adj;
        }

        #endregion

        #region Layers

        // Longest path from the sources, then each source moves right to just before its nearest successor.
        private static int[] AssignLayers(int n, int[][] preds, int[][] succs)
        {
            var layer = new int[n];
            var indeg = new int[n];
            var queue = new Queue<int>();
            for (int i = 0; i < n; i++)
            {
                indeg[i] = preds[i].Length;
                if (indeg[i] == 0)
                {
                    queue.Enqueue(i);
                }
            }
            var topo = new List<int>(n);
            while (queue.Count > 0)
            {
                int v = queue.Dequeue();
                topo.Add(v);
                foreach (int w in succs[v])
                {
                    if (layer[v] + 1 > layer[w])
                    {
                        layer[w] = layer[v] + 1;
                    }
                    if (--indeg[w] == 0)
                    {
                        queue.Enqueue(w);
                    }
                }
            }
            for (int k = topo.Count - 1; k >= 0; k--)
            {
                int v = topo[k];
                if (preds[v].Length != 0 || succs[v].Length == 0)
                {
                    continue;
                }
                int min = int.MaxValue;
                foreach (int w in succs[v])
                {
                    min = Math.Min(min, layer[w]);
                }
                layer[v] = min - 1;
            }
            return layer;
        }

        #endregion

        #region Order

        private static List<int>[] Order(int n, int[] layer, int[][] preds, int[][] succs, int sweeps)
        {
            int count = 0;
            for (int i = 0; i < n; i++)
            {
                count = Math.Max(count, layer[i] + 1);
            }
            var layers = new List<int>[count];
            for (int l = 0; l < count; l++)
            {
                layers[l] = new List<int>();
            }
            for (int i = 0; i < n; i++)
            {
                layers[layer[i]].Add(i);
            }
            var rank = new double[n];
            UpdateRanks(layers, rank);
            long best = Crossings(layers, layer, succs);
            var bestOrder = Copy(layers);
            var keys = new double[n];
            for (int s = 0; s < sweeps && best > 0; s++)
            {
                for (int pass = 0; pass < 2; pass++)
                {
                    bool down = pass == 0;
                    for (int k = 0; k < count; k++)
                    {
                        int l = down ? k : count - 1 - k;
                        var row = layers[l];
                        foreach (int v in row)
                        {
                            var nb = down ? preds[v] : succs[v];
                            if (nb.Length == 0)
                            {
                                keys[v] = rank[v];
                                continue;
                            }
                            double sum = 0;
                            foreach (int w in nb)
                            {
                                sum += rank[w];
                            }
                            keys[v] = sum / nb.Length;
                        }
                        row.Sort((a, b) =>
                        {
                            int c = keys[a].CompareTo(keys[b]);
                            return c != 0 ? c : rank[a].CompareTo(rank[b]);
                        });
                        UpdateRanks(row, rank);
                    }
                    long c2 = Crossings(layers, layer, succs);
                    if (c2 < best)
                    {
                        best = c2;
                        bestOrder = Copy(layers);
                    }
                }
            }
            return bestOrder;
        }

        private static void UpdateRanks(List<int>[] layers, double[] rank)
        {
            foreach (var row in layers)
            {
                UpdateRanks(row, rank);
            }
        }

        // Ranks are normalized to [0, 1] so that layers of different sizes compare.
        private static void UpdateRanks(List<int> row, double[] rank)
        {
            double scale = row.Count > 1 ? 1.0 / (row.Count - 1) : 0;
            for (int i = 0; i < row.Count; i++)
            {
                rank[row[i]] = row.Count > 1 ? i * scale : 0.5;
            }
        }

        private static List<int>[] Copy(List<int>[] layers)
        {
            var copy = new List<int>[layers.Length];
            for (int i = 0; i < layers.Length; i++)
            {
                copy[i] = new List<int>(layers[i]);
            }
            return copy;
        }

        /// <summary>Crossings between edges of adjacent layers, counted as inversions with a Fenwick tree.</summary>
        internal static long Crossings(List<int>[] layers, int[] layer, int[][] succs)
        {
            long total = 0;
            var pos = new int[layer.Length];
            foreach (var row in layers)
            {
                for (int i = 0; i < row.Count; i++)
                {
                    pos[row[i]] = i;
                }
            }
            var targets = new List<int>();
            for (int l = 0; l + 1 < layers.Length; l++)
            {
                targets.Clear();
                foreach (int v in layers[l])
                {
                    int start = targets.Count;
                    foreach (int w in succs[v])
                    {
                        if (layer[w] == l + 1)
                        {
                            targets.Add(pos[w]);
                        }
                    }
                    targets.Sort(start, targets.Count - start, null);
                }
                int size = layers[l + 1].Count;
                if (targets.Count < 2 || size < 2)
                {
                    continue;
                }
                var tree = new int[size + 1];
                for (int i = 0; i < targets.Count; i++)
                {
                    int t = targets[i];
                    // edges seen so far with a target strictly after t cross this one
                    int le = 0;
                    for (int j = t + 1; j > 0; j -= j & -j)
                    {
                        le += tree[j];
                    }
                    total += i - le;
                    for (int j = t + 1; j <= size; j += j & -j)
                    {
                        tree[j]++;
                    }
                }
            }
            return total;
        }

        #endregion

        #region Coordinates

        private static void Place(IReadOnlyList<Vec> sizes, List<int>[] layers, int[][] preds, int[][] succs, LayoutOptions o, Vec[] result)
        {
            int n = sizes.Count;
            var x = new double[n];
            var y = new double[n];
            double left = 0;
            foreach (var row in layers)
            {
                double width = 0;
                double top = 0;
                foreach (int v in row)
                {
                    x[v] = left;
                    width = Math.Max(width, sizes[v].X);
                    y[v] = top;
                    top += sizes[v].Y + o.NodeSpacing;
                }
                double shift = (top - o.NodeSpacing) / 2; // center each layer on y = 0
                foreach (int v in row)
                {
                    y[v] -= shift;
                }
                left += width + o.LayerSpacing;
            }
            var block = new Pool(n);
            for (int pass = 0; pass < 3; pass++)
            {
                bool down = pass != 1;
                for (int k = 0; k < layers.Length; k++)
                {
                    var row = layers[down ? k : layers.Length - 1 - k];
                    Align(row, down ? preds : succs, sizes, o.NodeSpacing, y, block);
                }
            }
            double minY = double.MaxValue;
            for (int i = 0; i < n; i++)
            {
                minY = Math.Min(minY, y[i]);
            }
            for (int i = 0; i < n; i++)
            {
                result[i] = new Vec(x[i], y[i] - minY);
            }
        }

        // Moves each node's center toward the mean center of its neighbors, keeping the order and the spacing:
        // an isotonic regression (pool adjacent violators) of the wanted tops less their packed offsets.
        private static void Align(List<int> row, int[][] neighbors, IReadOnlyList<Vec> sizes, double spacing, double[] y, Pool pool)
        {
            pool.Clear();
            double offset = 0;
            foreach (int v in row)
            {
                double want = y[v];
                var nb = neighbors[v];
                if (nb.Length > 0)
                {
                    double sum = 0;
                    foreach (int w in nb)
                    {
                        sum += y[w] + sizes[w].Y / 2;
                    }
                    want = sum / nb.Length - sizes[v].Y / 2;
                }
                pool.Push(want - offset);
                offset += sizes[v].Y + spacing;
            }
            offset = 0;
            int i = 0;
            for (int b = 0; b < pool.Count; b++)
            {
                double z = pool.Mean(b);
                for (int k = 0; k < pool.Size(b); k++, i++)
                {
                    int v = row[i];
                    y[v] = z + offset;
                    offset += sizes[v].Y + spacing;
                }
            }
        }

        /// <summary>Blocks of the pool adjacent violators algorithm: each block's mean is no less than the previous one's.</summary>
        private sealed class Pool
        {
            private readonly double[] _sum;
            private readonly int[] _size;

            public Pool(int capacity)
            {
                _sum = new double[capacity];
                _size = new int[capacity];
            }

            public int Count { get; private set; }

            public void Clear() => Count = 0;

            public double Mean(int block) => _sum[block] / _size[block];

            public int Size(int block) => _size[block];

            public void Push(double value)
            {
                _sum[Count] = value;
                _size[Count] = 1;
                Count++;
                while (Count > 1 && Mean(Count - 2) > Mean(Count - 1))
                {
                    _sum[Count - 2] += _sum[Count - 1];
                    _size[Count - 2] += _size[Count - 1];
                    Count--;
                }
            }
        }

        #endregion
    }
}
