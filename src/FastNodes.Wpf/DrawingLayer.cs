using System;
using System.Windows;
using System.Windows.Media;

namespace FastNodes
{
    /// <summary>
    /// Lightweight element that hosts a few <see cref="DrawingVisual"/>s. The editor draws all connections into
    /// these visuals, so thousands of connections cost a handful of visuals instead of thousands of elements.
    /// It never takes part in hit testing; the editor hit-tests connections itself against its spatial index.
    /// </summary>
    public sealed class DrawingLayer : FrameworkElement
    {
        private readonly DrawingVisual[] _visuals;

        public DrawingLayer() : this(2) { }

        internal DrawingLayer(int count)
        {
            _visuals = new DrawingVisual[count];
            for (int i = 0; i < count; i++)
            {
                _visuals[i] = new DrawingVisual();
                AddVisualChild(_visuals[i]);
            }
            IsHitTestVisible = false;
            SnapsToDevicePixels = false;
        }

        internal DrawingVisual this[int index] => _visuals[index];

        protected override int VisualChildrenCount => _visuals.Length;

        protected override Visual GetVisualChild(int index)
        {
            if (index < 0 || index >= _visuals.Length) throw new ArgumentOutOfRangeException(nameof(index));
            return _visuals[index];
        }
    }
}
