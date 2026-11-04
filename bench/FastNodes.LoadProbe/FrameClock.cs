using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows.Media;

namespace FastNodes.LoadProbe
{
    /// <summary>
    /// Counts frames as distinct <see cref="CompositionTarget.Rendering"/> times (WPF can raise Rendering more than once a
    /// frame) and times them with <see cref="Stopwatch"/>.
    /// </summary>
    internal sealed class FrameClock : IDisposable
    {
        private readonly List<long> _ticks = new List<long>();
        private TimeSpan _last = TimeSpan.MinValue;
        private TaskCompletionSource<bool> _next = new TaskCompletionSource<bool>();

        public FrameClock()
        {
            CompositionTarget.Rendering += OnRendering;
        }

        /// <summary>Frames seen so far: pass it to <see cref="Since"/> to time what follows.</summary>
        public int Count => _ticks.Count;

        public Task Next() => _next.Task;

        public async Task Wait(int frames)
        {
            for (int i = 0; i < frames; i++)
            {
                await Next();
            }
        }

        /// <summary>Intervals in ms between the frames from <paramref name="first"/> on.</summary>
        public List<double> Since(int first)
        {
            var r = new List<double>();
            for (int i = Math.Max(1, first); i < _ticks.Count; i++)
            {
                r.Add((_ticks[i] - _ticks[i - 1]) * 1000.0 / Stopwatch.Frequency);
            }
            return r;
        }

        public void Dispose()
        {
            CompositionTarget.Rendering -= OnRendering;
        }

        private void OnRendering(object? sender, EventArgs e)
        {
            var time = ((RenderingEventArgs)e).RenderingTime;
            if (time == _last)
            {
                return;
            }
            _last = time;
            _ticks.Add(Stopwatch.GetTimestamp());
            var done = _next;
            _next = new TaskCompletionSource<bool>();
            done.SetResult(true);
        }
    }
}
