using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using FastNodes.Core;

namespace FastNodes
{
    internal static class Conv
    {
        public static Vec ToVec(this Point p) => new Vec(p.X, p.Y);
        public static Point ToPoint(this Vec v) => new Point(v.X, v.Y);
        public static Rect ToRect(this Box b) => new Rect(b.X, b.Y, b.Width, b.Height);

        public static EInputModifiers Modifiers()
        {
            var m = Keyboard.Modifiers;
            var r = EInputModifiers.None;
            if ((m & ModifierKeys.Shift) != 0)
            {
                r |= EInputModifiers.Shift;
            }
            if ((m & ModifierKeys.Control) != 0)
            {
                r |= EInputModifiers.Control;
            }
            if ((m & ModifierKeys.Alt) != 0)
            {
                r |= EInputModifiers.Alt;
            }
            return r;
        }

        public static EPointerButton? Button(MouseButton b)
        {
            switch (b)
            {
                case MouseButton.Left: return EPointerButton.Left;
                case MouseButton.Middle: return EPointerButton.Middle;
                case MouseButton.Right: return EPointerButton.Right;
                default: return null;
            }
        }

        public static T? FindAncestor<T>(DependencyObject? d) where T : DependencyObject
        {
            while (d != null)
            {
                if (d is T t)
                {
                    return t;
                }
                d = d is Visual || d is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
            }
            return null;
        }
    }
}
