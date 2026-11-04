using System.Collections.ObjectModel;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using FastNodes.Core;

namespace FastNodes.Wpf.Tests
{
    /// <summary>A shown editor with drawn nodes (no templates) on its own STA thread, for API behaviour tests.</summary>
    public sealed class TEditor
    {
        public readonly Window Window;
        public readonly NodeGraphView Editor;
        public readonly ObservableCollection<TNode> Nodes = new ObservableCollection<TNode>();
        public readonly ObservableCollection<TLink> Links = new ObservableCollection<TLink>();

        private TEditor(int count)
        {
            for (int i = 0; i < count; i++)
            {
                Nodes.Add(new TNode { Position = new Point(40 + i * 200, 40) });
            }
            Editor = new NodeGraphView
            {
                ItemsSource = Nodes,
                ConnectionsSource = Links,
                ConnectionSourcePath = "From",
                ConnectionTargetPath = "To",
                NodeLocationPath = "Position",
                NodeSelectedPath = "IsSelected",
                NodeDrawer = new TNodeDrawer(),
                RealizeLingerMs = 30,
            };
            Window = new Window
            {
                Width = 800,
                Height = 400,
                Left = -20000,
                Top = -20000,
                ShowInTaskbar = false,
                ShowActivated = false,
                WindowStyle = WindowStyle.None,
                Content = Editor,
            };
            Window.Show();
            Settle();
        }

        public static void Run(Action<TEditor> body, int nodes = 3)
        {
            Exception? error = null;
            var t = new Thread(() =>
            {
                TEditor? f = null;
                try
                {
                    f = new TEditor(nodes);
                    body(f);
                }
                catch (Exception e)
                {
                    error = e;
                }
                finally
                {
                    f?.Window.Close();
                    Dispatcher.CurrentDispatcher.InvokeShutdown();
                }
            });
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
            t.Join();
            if (error != null)
            {
                ExceptionDispatchInfo.Capture(error).Throw();
            }
        }

        public InteractionController Ctl
            => (InteractionController)typeof(NodeGraphView).GetField("_ctl", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(Editor)!;

        /// <summary>Screen point of a world point.</summary>
        public Vec Screen(double x, double y) => Ctl.Viewport.WorldToScreen(new Vec(x, y));

        /// <summary>Raises a key press on the editor the way the keyboard does.</summary>
        public bool Key(Key key)
        {
            // Key bindings match against the live keyboard: a modifier held on the real keyboard (someone using the machine
            // while the tests run) turns Delete into Shift+Delete and the binding does not fire. Wait for it to be released.
            var until = DateTime.UtcNow + TimeSpan.FromSeconds(30);
            while (Keyboard.Modifiers != ModifierKeys.None && DateTime.UtcNow < until)
            {
                Settle(1);
            }
            Xunit.Assert.True(Keyboard.Modifiers == ModifierKeys.None, "a modifier key is held on the keyboard: " + Keyboard.Modifiers);
            var e = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(Editor)!, 0, key) { RoutedEvent = Keyboard.KeyDownEvent };
            Editor.RaiseEvent(e);
            Settle();
            return e.Handled;
        }

        public void Settle(int frames = 4)
        {
            for (int i = 0; i < frames; i++)
            {
                Frame();
            }
            Pump();
        }

        public static void Pump() => Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ApplicationIdle, new Action(() => { }));

        private static void Frame()
        {
            var frame = new DispatcherFrame();
            EventHandler? h = null;
            h = (_, __) =>
            {
                CompositionTarget.Rendering -= h;
                Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => frame.Continue = false));
            };
            CompositionTarget.Rendering += h;
            var guard = new DispatcherTimer(TimeSpan.FromSeconds(2), DispatcherPriority.Send, (_, __) => frame.Continue = false, Dispatcher.CurrentDispatcher);
            Dispatcher.PushFrame(frame);
            guard.Stop();
        }
    }
}
