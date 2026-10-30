```

BenchmarkDotNet v0.14.0, Debian GNU/Linux 13 (trixie)
Intel Xeon Processor, 1 CPU, 8 logical and 8 physical cores
.NET SDK 8.0.427
  [Host]     : .NET 8.0.33 (8.0.3326.52219), X64 RyuJIT AVX-512F+CD+BW+DQ+VL+VBMI
  Job-YIAVHA : .NET 8.0.33 (8.0.3326.52219), X64 RyuJIT AVX-512F+CD+BW+DQ+VL+VBMI

IterationCount=10  LaunchCount=2  WarmupCount=3  

```
| Method                                    | Connections | Index  | Mean       | Error     | StdDev    | Allocated |
|------------------------------------------ |------------ |------- |-----------:|----------:|----------:|----------:|
| **&#39;cull: connections in 1920x1080 viewport&#39;** | **1000**        | **grid**   |   **4.816 μs** | **0.0779 μs** | **0.0834 μs** |         **-** |
| &#39;hit test at a point&#39;                     | 1000        | grid   |   2.780 μs | 0.0137 μs | 0.0141 μs |         - |
| **&#39;cull: connections in 1920x1080 viewport&#39;** | **1000**        | **linear** |   **2.338 μs** | **0.0109 μs** | **0.0121 μs** |         **-** |
| &#39;hit test at a point&#39;                     | 1000        | linear |   3.797 μs | 0.0363 μs | 0.0403 μs |         - |
| **&#39;cull: connections in 1920x1080 viewport&#39;** | **5000**        | **grid**   |   **7.180 μs** | **0.0745 μs** | **0.0797 μs** |         **-** |
| &#39;hit test at a point&#39;                     | 5000        | grid   |   4.031 μs | 0.0387 μs | 0.0446 μs |         - |
| **&#39;cull: connections in 1920x1080 viewport&#39;** | **5000**        | **linear** |   **7.787 μs** | **0.1357 μs** | **0.1508 μs** |         **-** |
| &#39;hit test at a point&#39;                     | 5000        | linear |   9.939 μs | 0.0676 μs | 0.0724 μs |         - |
| **&#39;cull: connections in 1920x1080 viewport&#39;** | **50000**       | **grid**   |  **11.321 μs** | **0.2580 μs** | **0.2867 μs** |         **-** |
| &#39;hit test at a point&#39;                     | 50000       | grid   |   5.248 μs | 0.0114 μs | 0.0122 μs |         - |
| **&#39;cull: connections in 1920x1080 viewport&#39;** | **50000**       | **linear** | **407.017 μs** | **3.2060 μs** | **3.5635 μs** |         **-** |
| &#39;hit test at a point&#39;                     | 50000       | linear | 350.564 μs | 3.5863 μs | 3.8373 μs |         - |
