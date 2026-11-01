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
    public abstract class NodeViewModel : Observable
    {
        private Point _position;
        private bool _isSelected;
        private string _title;

        protected NodeViewModel(string title, Point position)
        {
            _title = title;
            _position = position;
        }

        public string Title { get => _title; set => Set(ref _title, value); }
        public Point Position { get => _position; set => Set(ref _position, value); }
        public bool IsSelected { get => _isSelected; set => Set(ref _isSelected, value); }
        public ObservableCollection<SocketViewModel> Inputs { get; } = new ObservableCollection<SocketViewModel>();
        public ObservableCollection<SocketViewModel> Outputs { get; } = new ObservableCollection<SocketViewModel>();

        protected SocketViewModel In(string name, EPortType type) { var s = new SocketViewModel(this, name, type, true); Inputs.Add(s); return s; }
        protected SocketViewModel Out(string name, EPortType type) { var s = new SocketViewModel(this, name, type, false); Outputs.Add(s); return s; }
    }
}
