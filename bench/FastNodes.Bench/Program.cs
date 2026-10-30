using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Running;
using FastNodes.Core;

BenchmarkSwitcher.FromAssembly(typeof(IndexBench).Assembly).Run(args);

/// <summary>Grid vs linear scan on the queries the editor issues: viewport culling and pointer hit tests.</summary>
[MemoryDiagnoser]
public class IndexBench
{
    [Params(1000, 5000, 50000)] public int Connections;
    [Params("grid", "linear")] public string Index = "grid";

    private Graph _graph = null!;
    private Box _viewport;
    private Vec _probe;
    private readonly List<ConnectionId> _hits = new();

    [GlobalSetup]
    public void Setup()
    {
        int nodes = Math.Max(100, Connections / 10);
        var spec = SyntheticGraph.Generate(nodes, Connections);
        _graph = Index == "grid" ? new Graph() : new Graph(new LinearIndex(), new LinearIndex());
        spec.LoadInto(_graph, out _, out _);
        var content = _graph.ContentBounds()!.Value;
        _viewport = new Box(content.Center.X - 960, content.Center.Y - 540, 1920, 1080);
        _probe = content.Center;
    }

    [Benchmark(Description = "cull: connections in 1920x1080 viewport")]
    public int QueryViewport()
    {
        _hits.Clear();
        _graph.QueryConnections(_viewport, _hits);
        if (_hits.Count == 0) throw new InvalidOperationException("viewport query found nothing");
        return _hits.Count;
    }

    [Benchmark(Description = "hit test at a point")]
    public HitKind HitTest() => _graph.HitTest(_probe, 4).Kind;
}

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
        for (int i = 0; i < _selected.Length; i++) _graph.MoveNode(_selected[i], _start[i].Location + new Vec(d, d));
        return _graph.ConnectionVersion;
    }
}

/// <summary>Building the whole mirror graph, as on first load of a stress preset.</summary>
[MemoryDiagnoser]
public class LoadBench
{
    [Params(100, 500)] public int Nodes;

    private SyntheticGraph _spec = null!;

    [GlobalSetup]
    public void Setup() => _spec = SyntheticGraph.Generate(Nodes, Nodes * 10);

    [Benchmark(Description = "load nodes + 10x connections")]
    public int Load()
    {
        var g = new Graph();
        _spec.LoadInto(g, out _, out _);
        return g.ConnectionCount;
    }
}
