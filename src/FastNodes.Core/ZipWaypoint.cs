namespace FastNodes.Core
{
    /// <summary>A point a connection must pass through, heading along <see cref="Direction"/> (a unit vector).</summary>
    public readonly struct ZipWaypoint
    {
        public ZipWaypoint(Vec point, Vec direction)
        {
            Point = point;
            Direction = direction;
        }

        public Vec Point { get; }

        public Vec Direction { get; }
    }
}
