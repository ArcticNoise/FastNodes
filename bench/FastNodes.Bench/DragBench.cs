using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Running;
using FastNodes.Core;

/// <summary>One drag frame: move the selected nodes, which re-routes and re-indexes their connections.</summary>
[MemoryDiagnoser]
public class DragBench
{
    [Params(100, 500)] public int Nodes;
    [Params("grid", "linear")] public string Index = "grid";
    private Graph _graph = null!;
    private NodeId[] _selected = null!;
    private Box[] _start = null!;
    private int _frame;

    [GlobalSetup]
    public void Setup()
    {
        var spec = SyntheticGraph.Generate(Nodes, Nodes * 10);
        _graph = Index == "grid" ? new Graph() : new Graph(new LinearIndex(), new LinearIndex());
        var ids = spec.LoadInto(_graph, out _, out _);
        _selected = ids.Take(10).ToArray();
        _start = _selected.Select(_graph.GetNodeBounds).ToArray();
    }

    [Benchmark(Description = "drag frame: move 10 nodes")]
    public int DragFrame()
    {
        double d = (++_frame % 50) * 3;
        for (int i = 0; i < _selected.Length; i++)
        {
            _graph.MoveNode(_selected[i], _start[i].Location + new Vec(d, d));
        }
        return _graph.ConnectionVersion;
    }
}
