using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using FastNodes.Core;

namespace FastNodes
{
    /// <summary>Caches one pen per brush. Pens are frozen when their brush is frozen, so animated brushes keep animating.</summary>
    internal sealed class PenCache
    {
        private readonly Dictionary<Brush, Pen> _pens = new Dictionary<Brush, Pen>();
        private double _thickness = 2;

        public double Thickness
        {
            get => _thickness;
            set { if (value != _thickness)
            {
                _thickness = value;
                _pens.Clear();
            } }
        }

        public Pen? Get(Brush? brush)
        {
            if (brush == null)
            {
                return null;
            }
            if (_pens.TryGetValue(brush, out var pen))
            {
                return pen;
            }
            pen = new Pen(brush, _thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            if (brush.IsFrozen)
            {
                pen.Freeze();
            }
            if (_pens.Count > 256)
            {
                _pens.Clear();
            }
            _pens[brush] = pen;
            return pen;
        }

        public void Clear() => _pens.Clear();
    }
}
