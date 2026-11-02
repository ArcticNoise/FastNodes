using System;
using System.Collections.Generic;
using FastNodes.Core;

namespace FastNodes
{
    public partial class NodeGraphView
    {
        private readonly HashSet<object> _live = new HashSet<object>(RefComparer.Instance);

        /// <summary>
        /// The most nodes <see cref="SetNodeLive"/> keeps as live controls at once. Each live node costs a full control
        /// in every frame, so keep this small. Past it <see cref="SetNodeLive"/> returns false.
        /// </summary>
        public int RealizeLiveLimit { get; set; } = 16;

        /// <summary>The number of nodes kept live by <see cref="SetNodeLive"/>.</summary>
        public int LiveNodeCount => _live.Count;

        /// <summary>Whether <see cref="SetNodeLive"/> keeps <paramref name="item"/> a live control.</summary>
        public bool IsNodeLive(object item) => _live.Contains(item ?? throw new ArgumentNullException(nameof(item)));

        /// <summary>
        /// Keeps a node a live control (for example while its inline editor animates or edits) instead of its cached
        /// drawing, or releases it. A node with an editor needs no call to be edited: hover realizes it and focus keeps it,
        /// and losing focus re-takes its snapshot. Returns false when <see cref="RealizeLiveLimit"/> live nodes are kept.
        /// </summary>
        public bool SetNodeLive(object item, bool live)
        {
            if (item == null)
            {
                throw new ArgumentNullException(nameof(item));
            }
            if (live)
            {
                if (_live.Contains(item))
                {
                    return true;
                }
                if (_live.Count >= RealizeLiveLimit)
                {
                    Diagnostics.LiveLimitRejections++;
                    return false;
                }
                _live.Add(item);
            }
            else if (!_live.Remove(item))
            {
                return true;
            }
            if (_recByItem.TryGetValue(item, out var r))
            {
                _tracker.Set(r.Id, ERealizeReason.Live, live, NowMs());
                MarkRealize();
            }
            return true;
        }
    }
}
