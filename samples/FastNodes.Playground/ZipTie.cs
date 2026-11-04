using System.Collections;
using System.Collections.ObjectModel;
using System.Windows;
using FastNodes.Demo;

namespace FastNodes.Playground
{
    /// <summary>The Playground's zip tie: plain view-model data the editor draws and routes wires through.</summary>
    public sealed class ZipTie : Observable, IZipTie
    {
        private Point _position;
        private double _angle;

        public ZipTie(Point position, double angle, IEnumerable connections)
        {
            _position = position;
            _angle = angle;
            foreach (ConnectionViewModel c in connections)
            {
                Wires.Add(c);
            }
        }

        public Point Position { get => _position; set => Set(ref _position, value); }

        public double Angle { get => _angle; set => Set(ref _angle, value); }

        public ObservableCollection<ConnectionViewModel> Wires { get; } = new ObservableCollection<ConnectionViewModel>();

        IList IZipTie.Connections => Wires;
    }
}
