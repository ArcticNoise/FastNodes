using BenchmarkDotNet.Running;

BenchmarkSwitcher.FromAssembly(typeof(IndexBench).Assembly).Run(args);
