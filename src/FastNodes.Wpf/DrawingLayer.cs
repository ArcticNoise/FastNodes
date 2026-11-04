using System;
using System.Windows;
using System.Windows.Media;

namespace FastNodes
{
    /// <summary>
    /// Lightweight element that hosts a few <see cref="DrawingVisual"/>s. The editor draws all connections into
    /// these visuals, so thousands of connections cost a handful of visuals instead of thousands of elements.
    /// It never takes part in hit testing; the editor hit-tests connections itself against its spatial index.
    /// Each visual sits in its own <see cref="ContainerVisual"/>, which takes any transform: a transform on the
    /// DrawingVisual itself makes WPF walk its whole drawing for bounds again on every change (every PathGeometry).
    /// </summary>
    public sealed class DrawingLayer : FrameworkElement
    {
        private readonly DrawingVisual[] _visuals;
        private readonly ContainerVisual[] _hosts;

        /// <summary>Slot for group backgrounds. Drawn second: above slot 0 (grid), below slots 1 to 3 (wires).</summary>
        internal const int GroupSlot = 4;

        public DrawingLayer() : this(5) { }

        internal DrawingLayer(int count)
        {
            _visuals = new DrawingVisual[count];
            _hosts = new ContainerVisual[count];
            for (int i = 0; i < count; i++)
            {
                _visuals[i] = new DrawingVisual();
                _hosts[i] = new ContainerVisual();
                _hosts[i].Children.Add(_visuals[i]);
                AddVisualChild(_hosts[i]);
            }
            IsHitTestVisible = false;
            SnapsToDevicePixels = false;
        }

        internal DrawingVisual this[int index] => _visuals[index];

        /// <summary>The parent of visual <paramref name="index"/>; move or transform this, never the DrawingVisual.</summary>
        internal ContainerVisual Host(int index) => _hosts[index];

        protected override int VisualChildrenCount => _visuals.Length;

        /// <summary>Z order: slot 0 (grid), then the group slot, then the rest in slot order.</summary>
        protected override Visual GetVisualChild(int index)
        {
            if (index < 0 || index >= _visuals.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(index));
            }
            if (_visuals.Length <= GroupSlot || index == 0)
            {
                return _hosts[index];
            }
            return _hosts[index == 1 ? GroupSlot : index - 1];
        }
    }
}
