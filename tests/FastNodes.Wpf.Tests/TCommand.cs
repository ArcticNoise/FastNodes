using System.Windows.Input;

namespace FastNodes.Wpf.Tests
{
    public sealed class TCommand : ICommand
    {
        private readonly Action<object?> _run;
        public TCommand(Action<object?> run)
        {
            _run = run;
        }
        public event EventHandler? CanExecuteChanged
        {
            add { }
            remove { }
        }
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => _run(parameter);
    }
}
