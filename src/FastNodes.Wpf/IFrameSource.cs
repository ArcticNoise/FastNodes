using System;

namespace FastNodes
{
    /// <summary>Where the editor gets its frames. The app uses <see cref="RenderingFrameSource"/>; tests drive frames by hand.</summary>
    internal interface IFrameSource
    {
        /// <summary>Raised once per frame callback with the frame's time; callbacks with an unchanged time are not new frames.</summary>
        event Action<TimeSpan>? Frame;
    }
}
