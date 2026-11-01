using System;

namespace FastNodes.Core
{
    /// <summary>Which way data flows through a socket. Connections always run Output → Input.</summary>
    public enum ESocketDirection
    {
        Input,
        Output,
        /// <summary>Acts as whichever side the other end needs.</summary>
        Both,
    }
}
