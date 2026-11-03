using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using FastNodes.Demo;

namespace FastNodes.Playground
{
    /// <summary>
    /// A 50-node scene of the showcase node types for trying subgraphs, auto layout and groups: five rows, each two
    /// chained maths over numbers, a color mixed from three numbers, an output and a note.
    /// </summary>
    public static class ExperimentScene
    {
        public const int Rows = 5;
        public const int NodesPerRow = 10;
        private const double RowHeight = 1000;

        private static readonly string[] Operations = { "Add", "Multiply", "Subtract", "Divide", "Add" };

        public static void Build(ICollection<NodeViewModel> nodes, ICollection<ConnectionViewModel> connections)
        {
            for (int row = 0; row < Rows; row++)
            {
                double y = row * RowHeight;
                string tag = (row + 1).ToString(CultureInfo.InvariantCulture);
                var a = new NumberNode("A" + tag, new Point(0, y), row + 1);
                var b = new NumberNode("B" + tag, new Point(0, y + 180), 2);
                var c = new NumberNode("C" + tag, new Point(0, y + 360), 10);
                var r = new NumberNode("R" + tag, new Point(0, y + 540), 255);
                var g = new NumberNode("G" + tag, new Point(0, y + 720), row * 60);
                var first = new MathNode(new Point(360, y + 40)) { Operation = Operations[row] };
                var second = new MathNode(new Point(720, y + 200)) { Operation = "Multiply" };
                var color = new ColorNode(new Point(360, y + 560));
                var output = new OutputNode(new Point(1080, y + 300));
                var note = new NoteNode(new Point(1080, y + 600), "Row " + tag + ": (A op B) x C, colored by R and G.");
                foreach (var n in new NodeViewModel[] { a, b, c, r, g, first, second, color, output, note })
                {
                    nodes.Add(n);
                }
                connections.Add(new ConnectionViewModel(a.Output, first.A));
                connections.Add(new ConnectionViewModel(b.Output, first.B));
                connections.Add(new ConnectionViewModel(first.Result, second.A));
                connections.Add(new ConnectionViewModel(c.Output, second.B));
                connections.Add(new ConnectionViewModel(r.Output, color.R));
                connections.Add(new ConnectionViewModel(g.Output, color.G));
                connections.Add(new ConnectionViewModel(b.Output, color.B));
                connections.Add(new ConnectionViewModel(second.Result, output.Value));
                connections.Add(new ConnectionViewModel(color.Output, output.Color));
                connections.Add(new ConnectionViewModel(note.Output, output.Label));
            }
        }
    }
}
