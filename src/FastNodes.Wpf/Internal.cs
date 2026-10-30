using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using FastNodes.Core;

namespace FastNodes
{
    internal sealed class RefComparer : IEqualityComparer<object>
    {
        public static readonly RefComparer Instance = new RefComparer();
        public new bool Equals(object? x, object? y) => ReferenceEquals(x, y);
        public int GetHashCode(object obj) => RuntimeHelpers.GetHashCode(obj);
    }

    internal static class Conv
    {
        public static Vec ToVec(this Point p) => new Vec(p.X, p.Y);
        public static Point ToPoint(this Vec v) => new Point(v.X, v.Y);
        public static Rect ToRect(this Box b) => new Rect(b.X, b.Y, b.Width, b.Height);

        public static InputModifiers Modifiers()
        {
            var m = Keyboard.Modifiers;
            var r = InputModifiers.None;
            if ((m & ModifierKeys.Shift) != 0) r |= InputModifiers.Shift;
            if ((m & ModifierKeys.Control) != 0) r |= InputModifiers.Control;
            if ((m & ModifierKeys.Alt) != 0) r |= InputModifiers.Alt;
            return r;
        }

        public static PointerButton? Button(MouseButton b)
        {
            switch (b)
            {
                case MouseButton.Left: return PointerButton.Left;
                case MouseButton.Middle: return PointerButton.Middle;
                case MouseButton.Right: return PointerButton.Right;
                default: return null;
            }
        }

        public static T? FindAncestor<T>(DependencyObject? d) where T : DependencyObject
        {
            while (d != null)
            {
                if (d is T t) return t;
                d = d is Visual || d is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
            }
            return null;
        }
    }

    /// <summary>Caches one pen per brush. Pens are frozen when their brush is frozen, so animated brushes keep animating.</summary>
    internal sealed class PenCache
    {
        private readonly Dictionary<Brush, Pen> _pens = new Dictionary<Brush, Pen>();
        private double _thickness = 2;

        public double Thickness
        {
            get => _thickness;
            set { if (value != _thickness) { _thickness = value; _pens.Clear(); } }
        }

        public Pen? Get(Brush? brush)
        {
            if (brush == null) return null;
            if (_pens.TryGetValue(brush, out var pen)) return pen;
            pen = new Pen(brush, _thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            if (brush.IsFrozen) pen.Freeze();
            if (_pens.Count > 256) _pens.Clear();
            _pens[brush] = pen;
            return pen;
        }

        public void Clear() => _pens.Clear();
    }
}
