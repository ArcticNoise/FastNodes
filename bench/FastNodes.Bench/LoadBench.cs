using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Running;
using FastNodes.Core;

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
