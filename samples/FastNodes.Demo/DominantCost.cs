using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using FastNodes.Core;

namespace FastNodes.Demo
{
    /// <summary>
    /// One line per preset that names where the time goes: the slowest budgeted phase, which thread carries it, the biggest
    /// UI-side part, and the ablation whose removal saved the most CPU per frame against the phase it ablates.
    /// </summary>
    public static class DominantCost
    {
        public const string AblationPrefix = "ablate_";

        /// <summary>"ablate_nocache_overview_pan" is (nocache, overview_pan). Null when the name is not an ablation.</summary>
        public static (string Removed, string Base)? ParseAblation(string phase)
        {
            if (!phase.StartsWith(AblationPrefix, StringComparison.Ordinal))
            {
                return null;
            }
            string rest = phase.Substring(AblationPrefix.Length);
            int cut = rest.IndexOf("_", StringComparison.Ordinal);
            if (cut <= 0 || cut == rest.Length - 1)
            {
                return null;
            }
            return (rest.Substring(0, cut), rest.Substring(cut + 1));
        }

        public static string Line(string preset, IReadOnlyList<PhaseCost> phases)
        {
            var main = phases.Where(p => Array.IndexOf(PerfBudget.FramePhases, p.Phase) >= 0 && p.Frames > 0).ToList();
            if (main.Count == 0)
            {
                return ScenarioReport.Line($"DOMINANT {preset}: no measured phases");
            }
            var worst = main.OrderByDescending(p => p.P95Ms).First();
            var c = worst.Counters;
            string thread = worst.OtherPerFrame >= worst.UiPerFrame ? "render thread" : "UI thread";
            double perFrame(double v) => v / worst.Frames;
            var uiParts = new (string Name, double Ms)[]
            {
                ("node layout", c.CanvasLayoutMs),
                ("connection geometry", c.StaticRenderMs + c.LiveRenderMs + c.RigidRenderMs),
                ("editor frame other", Math.Max(0, c.EditorFrameMs - c.StaticRenderMs - c.LiveRenderMs - c.RigidRenderMs)),
                ("gc pause", c.GcPauseMs),
            };
            var uiTop = uiParts.OrderByDescending(x => x.Ms).First();

            string ablation = "no ablations";
            double bestSaving = double.NegativeInfinity;
            foreach (var p in phases)
            {
                var parsed = ParseAblation(p.Phase);
                if (parsed == null || p.Frames == 0)
                {
                    continue;
                }
                var baseName = parsed.Value.Base;
                int i = IndexOf(phases, baseName);
                if (i < 0 || phases[i].Frames == 0)
                {
                    continue;
                }
                var b = phases[i];
                double saving = b.CpuPerFrame - p.CpuPerFrame;
                if (saving > bestSaving)
                {
                    bestSaving = saving;
                    ablation = ScenarioReport.Line(
                        $"removing {parsed.Value.Removed} from {baseName} saves {saving:F2}ms cpu/frame ({b.CpuPerFrame:F2} to {p.CpuPerFrame:F2}), p95 {b.P95Ms:F1} to {p.P95Ms:F1}ms");
                }
            }

            return ScenarioReport.Line(
                $"DOMINANT {preset}: slowest {worst.Phase} p95={worst.P95Ms:F1}ms, mostly {thread} (other {worst.OtherPerFrame:F2}ms/frame, ui {worst.UiPerFrame:F2}ms/frame); biggest UI part {uiTop.Name} {perFrame(uiTop.Ms):F2}ms/frame; {ablation}");
        }

        private static int IndexOf(IReadOnlyList<PhaseCost> phases, string name)
        {
            for (int i = 0; i < phases.Count; i++)
            {
                if (phases[i].Phase == name)
            {
                return i;
            }
            }
            return -1;
        }
    }
}
