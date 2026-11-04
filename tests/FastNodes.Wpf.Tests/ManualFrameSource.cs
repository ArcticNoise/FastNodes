using System.Windows.Threading;

namespace FastNodes.Wpf.Tests
{
    /// <summary>
    /// Frames a test drives by hand, so how many frames the editor sees does not depend on the machine's load.
    /// One per STA test thread: <see cref="Attach"/> makes it the thread's <see cref="Current"/>.
    /// </summary>
    internal sealed class ManualFrameSource : IFrameSource
    {
        [ThreadStatic]
        private static ManualFrameSource? _current;

        private TimeSpan _time = TimeSpan.Zero;
        private NodeGraphView? _view;

        public event Action<TimeSpan>? Frame;

        /// <summary>The source attached on this thread.</summary>
        public static ManualFrameSource Current => _current ?? throw new InvalidOperationException("no frame source is attached on this thread");

        /// <summary>Drives <paramref name="view"/>'s frames from a new source and makes it this thread's current one.</summary>
        public static ManualFrameSource Attach(NodeGraphView view)
        {
            var source = new ManualFrameSource { _view = view };
            view.FrameSource = source;
            _current = source;
            return source;
        }

        /// <summary>Runs queued dispatcher work (layout included), one frame, then the work that frame queued.</summary>
        public void Tick()
        {
            Pump();
            _time += TimeSpan.FromTicks(166667);
            Frame?.Invoke(_time);
            Pump();
        }

        /// <summary>Ticks frames until the editor has nothing scheduled, no timer armed and no zoom settling. The timeout only guards a hang.</summary>
        public void RunUntilIdle()
        {
            var view = _view ?? throw new InvalidOperationException("no editor attached");
            var until = DateTime.UtcNow + TimeSpan.FromSeconds(30);
            Tick();
            while (!view.IsIdle)
            {
                Xunit.Assert.True(DateTime.UtcNow < until, "the editor did not go idle within 30 s");
                Tick();
                // Timers run on the dispatcher's clock: let them come due without spinning frames the editor did not ask for.
                if (!view.IsIdle && !FrameWanted)
                {
                    Thread.Sleep(5);
                }
            }
            Pump();
        }

        private bool FrameWanted => Frame != null;

        public static void Pump() => Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ApplicationIdle, new Action(() => { }));
    }
}
