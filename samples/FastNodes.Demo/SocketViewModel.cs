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
    public sealed class SocketViewModel
    {
        private static readonly Dictionary<EPortType, Brush> Brushes = new Dictionary<EPortType, Brush>
        {
            [EPortType.Number] = Frozen(0x5C, 0xC8, 0xFF),
            [EPortType.Color] = Frozen(0xFF, 0x7A, 0xC6),
            [EPortType.Text] = Frozen(0x8B, 0xE0, 0x7B),
            [EPortType.Any] = Frozen(0xC8, 0xC8, 0xC8),
        };

        public SocketViewModel(NodeViewModel node, string name, EPortType type, bool isInput)
        {
            Node = node;
            Name = name;
            Type = type;
            IsInput = isInput;
        }

        public NodeViewModel Node { get; }
        public string Name { get; }
        public EPortType Type { get; }
        public bool IsInput { get; }
        public Brush Brush => Brushes[Type];

        public bool Accepts(SocketViewModel output) => Type == EPortType.Any || output.Type == EPortType.Any || Type == output.Type;

        private static Brush Frozen(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }
    }
}
