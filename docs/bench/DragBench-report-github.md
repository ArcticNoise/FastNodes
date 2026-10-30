```

BenchmarkDotNet v0.14.0, Debian GNU/Linux 13 (trixie)
Intel Xeon Processor, 1 CPU, 8 logical and 8 physical cores
.NET SDK 8.0.427
  [Host]     : .NET 8.0.33 (8.0.3326.52219), X64 RyuJIT AVX-512F+CD+BW+DQ+VL+VBMI
  Job-YIAVHA : .NET 8.0.33 (8.0.3326.52219), X64 RyuJIT AVX-512F+CD+BW+DQ+VL+VBMI

IterationCount=10  LaunchCount=2  WarmupCount=3  

```
| Method                      | Nodes | Index  | Mean      | Error     | StdDev    | Median    | Allocated |
|---------------------------- |------ |------- |----------:|----------:|----------:|----------:|----------:|
| **&#39;drag frame: move 10 nodes&#39;** | **100**   | **grid**   | **10.749 μs** | **0.1697 μs** | **0.1815 μs** | **10.698 μs** |         **-** |
| **&#39;drag frame: move 10 nodes&#39;** | **100**   | **linear** |  **6.187 μs** | **0.0551 μs** | **0.0613 μs** |  **6.164 μs** |         **-** |
| **&#39;drag frame: move 10 nodes&#39;** | **500**   | **grid**   | **11.169 μs** | **0.1484 μs** | **0.1649 μs** | **11.116 μs** |         **-** |
| **&#39;drag frame: move 10 nodes&#39;** | **500**   | **linear** |  **7.165 μs** | **0.9728 μs** | **0.9989 μs** |  **6.422 μs** |         **-** |
