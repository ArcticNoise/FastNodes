using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using FastNodes.Core;

namespace FastNodes.Demo
{
    /// <summary>
    /// Every line the scenario writes for the verification script: scenario.log lines and perf.csv rows, plus the perf budgets.
    /// The script parses these, so they are culture-invariant on every machine.
    /// No WPF types here, so the Linux test project compiles this file and checks it under comma-decimal cultures.
    /// </summary>
    public static class ScenarioReport
    {
        public const string CsvHeader =
            "preset,cull,phase,frames,mean_ms,p50_ms,p95_ms,p99_ms,max_ms,fps,conn_layer_mean_ms,conn_layer_p95_ms,drawn_connections,visible_nodes,working_set_mb,"
            + PhaseCounters.CsvColumns;

        /// <summary>Formats a log line with the invariant culture. Taking FormattableString makes that the only option.</summary>
        public static string Line(FormattableString line) => FormattableString.Invariant(line);

        public static string Preset(int nodes, int links) => Line($"{nodes}/{links}");

        public static string PerfRow(string preset, bool cull, string phase, FrameTimeStats frames, FrameTimeStats connectionLayer,
            int drawnConnections, int visibleNodes, long workingSetMb, PhaseCounters? counters = null)
            => string.Join(",", preset, OnOff(cull), phase, I(frames.Count),
                F(frames.Mean), F(frames.Percentile(50)), F(frames.Percentile(95)), F(frames.Percentile(99)), F(frames.Max), F(frames.Fps),
                F(connectionLayer.Mean), F(connectionLayer.Percentile(95)), I(drawnConnections), I(visibleNodes), I(workingSetMb),
                PhaseCounters.Csv(counters));

        /// <summary>A row with a single timing, for example the first frame after a load.</summary>
        public static string TimingRow(string preset, bool cull, string phase, int frames, double ms, long workingSetMb, PhaseCounters? counters = null)
            => string.Join(",", preset, OnOff(cull), phase, I(frames), F(ms), "", "", "", "", "", "", "", "", "", I(workingSetMb), PhaseCounters.Csv(counters));

        public static string PerfLine(string preset, bool cull, string phase, FrameTimeStats frames, FrameTimeStats connectionLayer,
            int drawnConnections, int visibleNodes)
            => Line($"PERF {preset} cull={OnOff(cull)} {phase}: {frames} connLayer mean={connectionLayer.Mean:F2}ms p95={connectionLayer.Percentile(95):F2}ms drawn={drawnConnections} visibleNodes={visibleNodes}");

        public static string OnOff(bool b) => b ? "on" : "off";

        public static string F(double v) => v.ToString("F3", CultureInfo.InvariantCulture);

        internal static string I(long v) => v.ToString(CultureInfo.InvariantCulture);
    }
}
