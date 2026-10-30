```

BenchmarkDotNet v0.14.0, Debian GNU/Linux 13 (trixie)
Intel Xeon Processor, 1 CPU, 8 logical and 8 physical cores
.NET SDK 8.0.427
  [Host]     : .NET 8.0.33 (8.0.3326.52219), X64 RyuJIT AVX-512F+CD+BW+DQ+VL+VBMI
  Job-YIAVHA : .NET 8.0.33 (8.0.3326.52219), X64 RyuJIT AVX-512F+CD+BW+DQ+VL+VBMI

IterationCount=10  LaunchCount=2  WarmupCount=3  

```
| Method                         | Nodes | Mean       | Error    | StdDev   | Gen0     | Gen1     | Gen2     | Allocated  |
|------------------------------- |------ |-----------:|---------:|---------:|---------:|---------:|---------:|-----------:|
| **&#39;load nodes + 10x connections&#39;** | **100**   |   **247.1 μs** | **13.19 μs** | **14.67 μs** |   **7.3242** |   **3.4180** |        **-** |  **527.34 KB** |
| **&#39;load nodes + 10x connections&#39;** | **500**   | **2,352.1 μs** | **16.77 μs** | **17.22 μs** | **523.4375** | **523.4375** | **500.0000** | **3371.47 KB** |
