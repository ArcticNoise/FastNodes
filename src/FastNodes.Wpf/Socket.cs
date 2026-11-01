using System.Windows;
using System.Windows.Controls;
using FastNodes.Core;

namespace FastNodes
{
    /// <summary>
    /// A connection endpoint placed anywhere inside a node template. Its identity is <see cref="Item"/>, or its
    /// <see cref="FrameworkElement.DataContext"/> when <see cref="Item"/> is not set; connection items refer to that object.
    /// The anchor point is the center of the element.
    /// </summary>
    public class Socket : Control
    {
        static Socket()
        {
            DefaultStyleKeyProperty.OverrideMetadata(typeof(Socket), new FrameworkPropertyMetadata(typeof(Socket)));
        }

        // Shared handlers: thousands of sockets would otherwise allocate three delegates each. Loaded and Unloaded stay
        // instance handlers because WPF's Loaded broadcast skips elements whose only Loaded handler is a class handler.
        private static readonly RoutedEventHandler s_loaded = (s, _) => ((Socket)s).Attach();
        private static readonly RoutedEventHandler s_unloaded = (s, _) => ((Socket)s).Detach();
        private static readonly DependencyPropertyChangedEventHandler s_dataContextChanged = (s, _) =>
        {
            var socket = (Socket)s;
            if (socket.Item == null)
            {
                socket.Reattach();
            }
        };

        public Socket()
        {
            Loaded += s_loaded;
            Unloaded += s_unloaded;
            DataContextChanged += s_dataContextChanged;
        }

        public static readonly DependencyProperty DirectionProperty = DependencyProperty.Register(
            nameof(Direction), typeof(ESocketDirection), typeof(Socket),
            new PropertyMetadata(ESocketDirection.Input, (d, e) => ((Socket)d).Container?.Editor?.OnSocketDirectionChanged((Socket)d)));

        public ESocketDirection Direction
        {
            get => (ESocketDirection)GetValue(DirectionProperty);
            set => SetValue(DirectionProperty, value);
        }

        public static readonly DependencyProperty ItemProperty = DependencyProperty.Register(
            nameof(Item), typeof(object), typeof(Socket),
            new PropertyMetadata(null, (d, e) => ((Socket)d).Reattach()));

        /// <summary>Identity object that connection items point to. Defaults to the DataContext.</summary>
        public object? Item
        {
            get => GetValue(ItemProperty);
            set => SetValue(ItemProperty, value);
        }

        private static readonly DependencyPropertyKey IsConnectedKey = DependencyProperty.RegisterReadOnly(
            nameof(IsConnected), typeof(bool), typeof(Socket), new PropertyMetadata(false));

        public static readonly DependencyProperty IsConnectedProperty = IsConnectedKey.DependencyProperty;

        public bool IsConnected
        {
            get => (bool)GetValue(IsConnectedProperty);
            internal set => SetValue(IsConnectedKey, value);
        }

        private static readonly DependencyPropertyKey DropStateKey = DependencyProperty.RegisterReadOnly(
            nameof(DropState), typeof(ESocketDropState), typeof(Socket), new PropertyMetadata(ESocketDropState.None));

        public static readonly DependencyProperty DropStateProperty = DropStateKey.DependencyProperty;

        /// <summary>While a connection is dragged over this socket: whether dropping here is allowed.</summary>
        public ESocketDropState DropState
        {
            get => (ESocketDropState)GetValue(DropStateProperty);
            internal set => SetValue(DropStateKey, value);
        }

        internal NodeContainer? Container;
        internal SocketId? Id;
        internal object? RegisteredItem;

        internal object? Identity => Item ?? DataContext;

        protected override Size ArrangeOverride(Size arrangeBounds)
        {
            Size size = base.ArrangeOverride(arrangeBounds);
            Container?.OnSocketArranged(this);
            return size;
        }

        private void Attach()
        {
            if (Container != null)
            {
                return;
            }
            var container = Conv.FindAncestor<NodeContainer>(System.Windows.Media.VisualTreeHelper.GetParent(this));
            if (container == null)
            {
                return;
            }
            Container = container;
            container.AddSocket(this);
        }

        private void Detach()
        {
            var c = Container;
            if (c == null)
            {
                return;
            }
            Container = null;
            c.RemoveSocket(this);
        }

        private void Reattach()
        {
            if (Container == null)
            {
                return;
            }
            var c = Container;
            Detach();
            Container = c;
            c.AddSocket(this);
        }
    }
}
