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
    /// <summary>Uniform node used by the stress presets: four inputs and four outputs.</summary>
    public sealed class StressNode : NodeViewModel
    {
        private static readonly EPortType[] Kinds = { EPortType.Number, EPortType.Color, EPortType.Text, EPortType.Any };

        public StressNode(int index, Point p, int kind) : base("Node " + index.ToString(CultureInfo.CurrentCulture), p)
        {
            Kind = kind;
            var t = Kinds[kind % Kinds.Length];
            for (int i = 0; i < SyntheticGraph.SocketsPerSide; i++)
            {
                In("in " + i.ToString(CultureInfo.CurrentCulture), t);
            }
            for (int i = 0; i < SyntheticGraph.SocketsPerSide; i++)
            {
                Out("out " + i.ToString(CultureInfo.CurrentCulture), t);
            }
        }

        public int Kind { get; }

        // Plain properties for the stress template. An indexer path such as Inputs[0] on an ObservableCollection
        // makes every binding subscribe to CollectionChanged through a weak event manager: 24 subscriptions per node.
        public SocketViewModel I0 => Inputs[0];
        public SocketViewModel I1 => Inputs[1];
        public SocketViewModel I2 => Inputs[2];
        public SocketViewModel I3 => Inputs[3];
        public SocketViewModel O0 => Outputs[0];
        public SocketViewModel O1 => Outputs[1];
        public SocketViewModel O2 => Outputs[2];
        public SocketViewModel O3 => Outputs[3];
    }
}
