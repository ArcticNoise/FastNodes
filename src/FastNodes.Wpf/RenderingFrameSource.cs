using System;
using System.Windows.Media;

namespace FastNodes
{
    /// <summary>Frames from <see cref="CompositionTarget.Rendering"/>, hooked only while someone listens.</summary>
    internal sealed class RenderingFrameSource : IFrameSource
    {
        private readonly EventHandler _onRendering;
        private Action<TimeSpan>? _frame;

        public RenderingFrameSource()
        {
            _onRendering = OnRendering;
        }

        public event Action<TimeSpan>? Frame
        {
            add
            {
                bool first = _frame == null;
                _frame += value;
                if (first && _frame != null)
                {
                    CompositionTarget.Rendering += _onRendering;
                }
            }
            remove
            {
                if (_frame == null)
                {
                    return;
                }
                _frame -= value;
                if (_frame == null)
                {
                    CompositionTarget.Rendering -= _onRendering;
                }
            }
        }

        private void OnRendering(object? sender, EventArgs e)
        {
            // Without a RenderingTime the callback is not counted as a frame: TimeSpan.MinValue never advances the frame count.
            _frame?.Invoke(e is RenderingEventArgs r ? r.RenderingTime : TimeSpan.MinValue);
        }
    }
}
