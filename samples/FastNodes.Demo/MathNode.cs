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
    public sealed class MathNode : NodeViewModel
    {
        private string _operation = "Add";
        public MathNode(Point p) : base("Math", p) { A = In("A", EPortType.Number); B = In("B", EPortType.Number); Result = Out("Result", EPortType.Number); }
        public static IReadOnlyList<string> Operations { get; } = new[] { "Add", "Subtract", "Multiply", "Divide" };
        public string Operation { get => _operation; set => Set(ref _operation, value); }
        public SocketViewModel A { get; }
        public SocketViewModel B { get; }
        public SocketViewModel Result { get; }
    }
}
