using System;
using System.Windows;
using System.Windows.Threading;
using FastNodes.Demo;

namespace FastNodes.Playground
{
    public partial class MainWindow : Window
    {
        public MainWindow()
        {
            InitializeComponent();
            var vm = new MainViewModel();
            vm.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(MainViewModel.Nodes))
                    Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => Editor.FitToContent()));
            };
            DataContext = vm;
            vm.LoadStress(500, 5000);
        }

        private void OnFit(object sender, RoutedEventArgs e) => Editor.FitToContent();
    }
}
