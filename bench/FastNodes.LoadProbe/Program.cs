using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using FastNodes.Demo;

namespace FastNodes.LoadProbe
{
    /// <summary>
    /// Runs one <see cref="Scenario"/> on the Playground window and writes interact.log. Arguments as the other bench
    /// probes take them: <c>"dir" 0 pace - nodes 4 op</c>.
    /// </summary>
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            string dir = args[0];
            int nodes = args.Length > 4 ? int.Parse(args[4]) : 10000;
            string op = args.Length > 6 ? args[6] : "layout";
            Directory.CreateDirectory(dir);
            var log = new StringBuilder();
            void Log(string line)
            {
                log.AppendLine(line);
            }
            int exit = 0;
            var app = new FastNodes.Playground.App();
            var w = new FastNodes.Playground.MainWindow { Topmost = true, Left = 40, Top = 40, Width = 1400, Height = 900, WindowStartupLocation = WindowStartupLocation.Manual };
            var ed = (NodeGraphView)w.FindName("Editor");
            var vm = (MainViewModel)w.DataContext;
            int count = Scenario.NodeCount(op, nodes);
            vm.LoadStress(count, count * 10);
            var clock = new FrameClock();
            bool started = false;
            w.ContentRendered += async (_, __) =>
            {
                if (started)
                {
                    return;
                }
                started = true;
                try
                {
                    await Loaded(ed, clock);
                    Log($"SCENE nodes={vm.Nodes.Count} wires={ed.ConnectionCount}");
                    await new Scenario(ed, vm, clock, Log).Run(op);
                }
                catch (Exception ex)
                {
                    var inner = ex is System.Reflection.TargetInvocationException t && t.InnerException != null ? t.InnerException : ex;
                    Log((inner is UnsupportedException ? "UNSUPPORTED " : "ERROR ") + inner.Message);
                    exit = inner is UnsupportedException ? 3 : 1;
                }
                File.WriteAllText(Path.Combine(dir, "interact.log"), log.ToString());
                clock.Dispose();
                w.Close();
            };
            app.Run(w);
            return exit;
        }

        /// <summary>Waits until every node is placed and drawn, then 30 more frames.</summary>
        private static async Task Loaded(NodeGraphView ed, FrameClock clock)
        {
            for (int i = 0; i < 3000 && ed.PendingNodeCount > 0; i++)
            {
                await clock.Next();
            }
            await clock.Wait(30);
        }
    }
}
