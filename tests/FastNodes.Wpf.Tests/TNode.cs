using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;

namespace FastNodes.Wpf.Tests
{
    public sealed class TNode : INotifyPropertyChanged
    {
        private Point _position;
        private bool _isSelected;
        public event PropertyChangedEventHandler? PropertyChanged;
        public Point Position { get => _position; set { _position = value; Raise(); } }
        public bool IsSelected { get => _isSelected; set { _isSelected = value; Raise(); } }
        public ObservableCollection<TSocket> Inputs { get; } = new ObservableCollection<TSocket> { new TSocket("in") };
        public ObservableCollection<TSocket> Outputs { get; } = new ObservableCollection<TSocket> { new TSocket("out") };
        public void RaiseInputsChanged() => Raise(nameof(Inputs));
        private void Raise([CallerMemberName] string? n = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
    }
}
