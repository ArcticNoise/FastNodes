namespace FastNodes.Core
{
    /// <summary>
    /// One shape for a reroute pin, shared by its live template and its drawn image so hovering (which swaps one for the
    /// other) changes nothing on screen. World units, node space: the pin's bounds start at (0, 0).
    /// </summary>
    public static class RerouteGeometry
    {
        /// <summary>Pin bounds: the whole node, no container chrome around it.</summary>
        public const double Width = 28;

        public const double Height = 16;

        /// <summary>Inset of the capsule body from the pin bounds, left/right and top/bottom.</summary>
        public const double BodyInsetX = 4;

        public const double BodyInsetY = 1;

        public const double BodyCorner = 5;

        /// <summary>Stroke of the capsule edge, in the wire's colour.</summary>
        public const double BodyStroke = 1.5;

        /// <summary>Socket disc diameter and ring thickness.</summary>
        public const double SocketSize = 10;

        public const double SocketStroke = 2;

        public static Box Bounds => new Box(0, 0, Width, Height);

        /// <summary>The capsule body: what the template's Border and the drawer's rounded rect both fill.</summary>
        public static Box Body => new Box(BodyInsetX, BodyInsetY, Width - 2 * BodyInsetX, Height - 2 * BodyInsetY);

        /// <summary>Input socket centre: on the left edge, halfway down.</summary>
        public static Vec InputCenter => new Vec(0, Height / 2);

        /// <summary>Output socket centre: on the right edge, halfway down.</summary>
        public static Vec OutputCenter => new Vec(Width, Height / 2);
    }
}
