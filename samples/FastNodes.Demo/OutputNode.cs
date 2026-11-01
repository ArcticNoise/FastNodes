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
    public sealed class OutputNode : NodeViewModel
    {
        public OutputNode(Point p) : base("Output", p) { Value = In("Value", EPortType.Number); Color = In("Color", EPortType.Color); Label = In("Label", EPortType.Text); }
        public SocketViewModel Value { get; }
        public SocketViewModel Color { get; }
        public SocketViewModel Label { get; }
    }
}
