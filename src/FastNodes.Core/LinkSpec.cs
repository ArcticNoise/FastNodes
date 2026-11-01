using System;
using System.Collections.Generic;

namespace FastNodes.Core
{
    public readonly struct LinkSpec
    {
        public readonly int SourceNode, SourceSocket, TargetNode, TargetSocket;
        public LinkSpec(int sn, int ss, int tn, int ts) { SourceNode = sn; SourceSocket = ss; TargetNode = tn; TargetSocket = ts; }
    }
}
