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
    public sealed class ConnectionViewModel
    {
        public ConnectionViewModel(SocketViewModel source, SocketViewModel target)
        {
            Source = source;
            Target = target;
        }

        public SocketViewModel Source { get; }
        public SocketViewModel Target { get; }
        public Brush Stroke => Source.Brush;
    }
}
