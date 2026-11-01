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
    public sealed class NumberNode : NodeViewModel
    {
        private double _value;
        public NumberNode(string title, Point p, double value) : base(title, p) { _value = value; Output = Out("Value", EPortType.Number); }
        public double Value { get => _value; set => Set(ref _value, value); }
        public SocketViewModel Output { get; }
    }
}
