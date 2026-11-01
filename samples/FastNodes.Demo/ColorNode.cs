using System.Globalization;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using FastNodes.Core;

namespace FastNodes.Demo
{
    public sealed class ColorNode : NodeViewModel
    {
        public ColorNode(Point p) : base("Color", p) { R = In("R", EPortType.Number); G = In("G", EPortType.Number); B = In("B", EPortType.Number); Output = Out("Color", EPortType.Color); }
        public SocketViewModel R { get; }
        public SocketViewModel G { get; }
        public SocketViewModel B { get; }
        public SocketViewModel Output { get; }
        public Brush Swatch { get; } = new SolidColorBrush(Color.FromRgb(0xFF, 0x7A, 0xC6));
    }
}
