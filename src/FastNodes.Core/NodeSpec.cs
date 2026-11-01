using System;
using System.Collections.Generic;

namespace FastNodes.Core
{
    public readonly struct NodeSpec
    {
        public readonly Box Bounds;
        public readonly int Kind;
        public NodeSpec(Box bounds, int kind) { Bounds = bounds; Kind = kind; }
    }
}
