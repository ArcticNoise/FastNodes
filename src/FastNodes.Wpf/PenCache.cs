using System.Collections.Generic;
using System.Windows.Media;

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
            set
            {
                if (value != _thickness)
                {
                    _thickness = value;
                    Clear();
                }
            }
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

        private readonly Dictionary<ConnectionStyle, Pen> _styled = new Dictionary<ConnectionStyle, Pen>();

        /// <summary>A pen for a styler's style; <paramref name="style"/>.Stroke is not null.</summary>
        public Pen Get(ConnectionStyle style)
        {
            if (_styled.TryGetValue(style, out var pen))
            {
                return pen;
            }
            var brush = style.Stroke!;
            pen = new Pen(brush, style.Thickness > 0 ? style.Thickness : _thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            if (style.Dash != null)
            {
                pen.DashStyle = style.Dash;
                pen.DashCap = PenLineCap.Flat;
            }
            if (brush.IsFrozen && (style.Dash == null || style.Dash.IsFrozen))
            {
                pen.Freeze();
            }
            if (_styled.Count > 256)
            {
                _styled.Clear();
            }
            _styled[style] = pen;
            return pen;
        }

        public void Clear()
        {
            _pens.Clear();
            _styled.Clear();
        }
    }
}
