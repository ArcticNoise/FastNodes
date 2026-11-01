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
    public sealed class NoteNode : NodeViewModel
    {
        private string _text;
        public NoteNode(Point p, string text) : base("Note", p) { _text = text; Output = Out("Text", EPortType.Text); }
        public string Text { get => _text; set => Set(ref _text, value); }
        public SocketViewModel Output { get; }
    }
}
