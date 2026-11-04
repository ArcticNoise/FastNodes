using System.Collections;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;

namespace FastNodes.Wpf.Tests
{
    public sealed class TZipTie : IZipTie, INotifyPropertyChanged
    {
        private Point _position;
        private double _angle;
        public event PropertyChangedEventHandler? PropertyChanged;
        public Point Position { get => _position; set { _position = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Position))); } }
        public double Angle { get => _angle; set { _angle = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Angle))); } }
        public ObservableCollection<object> Wires { get; } = new ObservableCollection<object>();
        IList IZipTie.Connections => Wires;
    }
}
