using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using FastNodes.Core;

namespace FastNodes.Demo
{
    /// <summary>One measured phase as the dominant-cost summary sees it.</summary>
    public readonly struct PhaseCost
    {
        public PhaseCost(string phase, int frames, double p95Ms, PhaseCounters counters)
        { Phase = phase; Frames = frames; P95Ms = p95Ms; Counters = counters; }
        public string Phase { get; }
        public int Frames { get; }
        public double P95Ms { get; }
        public PhaseCounters Counters { get; }

        public double UiPerFrame => Frames > 0 ? Counters.UiCpuMs / Frames : 0;
        public double OtherPerFrame => Frames > 0 ? Counters.OtherCpuMs / Frames : 0;
        public double CpuPerFrame => UiPerFrame + OtherPerFrame;
    }
}
