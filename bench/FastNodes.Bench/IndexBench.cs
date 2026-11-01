using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Running;
using FastNodes.Core;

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
        if (_hits.Count == 0)
        {
            throw new InvalidOperationException("viewport query found nothing");
        }
        return _hits.Count;
    }

    [Benchmark(Description = "hit test at a point")]
    public EHitKind HitTest() => _graph.HitTest(_probe, 4).Kind;
}
