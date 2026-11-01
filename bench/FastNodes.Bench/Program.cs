using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Running;
using FastNodes.Core;

BenchmarkSwitcher.FromAssembly(typeof(IndexBench).Assembly).Run(args);
