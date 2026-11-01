using System;
using System.Collections.Generic;

namespace FastNodes.Core
{
    /// <summary>The rubber-band curve shown while the user drags from a socket.</summary>
    public readonly struct PendingConnection
    {
        public readonly SocketId Origin;
        public readonly SocketId? Target;
        public readonly EConnectVerdict Verdict;
        public readonly CubicBezier Curve;

        public PendingConnection(SocketId origin, SocketId? target, EConnectVerdict verdict, CubicBezier curve)
        {
            Origin = origin;
            Target = target;
            Verdict = verdict;
            Curve = curve;
        }

        public bool CanDrop => Target.HasValue && Verdict == EConnectVerdict.Allowed;
    }
}
