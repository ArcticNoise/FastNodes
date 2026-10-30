using System;
using System.Windows;

namespace FastNodes.Demo
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            string? scenarioDir = null;
            for (int i = 0; i < e.Args.Length; i++)
                if (e.Args[i] == "--scenario" && i + 1 < e.Args.Length) scenarioDir = e.Args[i + 1];

            var vm = new MainViewModel();
            var window = new MainWindow { DataContext = vm };
            if (scenarioDir != null)
            {
                window.WindowState = WindowState.Maximized;
                window.Topmost = true;
                var scenario = new Scenario(window, vm, scenarioDir);
                window.ContentRendered += async (_, __) =>
                {
                    int code;
                    try { code = await scenario.RunAsync(); }
                    catch (Exception ex)
                    {
                        scenario.Log($"FATAL {ex}");
                        code = 2;
                    }
                    scenario.Flush();
                    Shutdown(code);
                };
            }
            else vm.LoadShowcase();
            window.Show();
        }
    }
}
