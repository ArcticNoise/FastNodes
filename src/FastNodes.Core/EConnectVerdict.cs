using System;

namespace FastNodes.Core
{
    /// <summary>Why a connection between two sockets is or is not allowed.</summary>
    public enum EConnectVerdict
    {
        Allowed,
        SameSocket,
        SameNode,
        DirectionMismatch,
        Duplicate,
        WouldCreateCycle,
        RejectedByHost,
    }
}
