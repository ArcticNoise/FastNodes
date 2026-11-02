namespace FastNodes.Core
{
    /// <summary>
    /// Replaces the default Bezier with a polyline. Drawing, culling and hit-testing all use the returned points.
    /// </summary>
    public interface IWireRouter
    {
        /// <summary>World-space polyline from <paramref name="source"/> to <paramref name="target"/>, or null for the default curve.</summary>
        Vec[]? Route(Vec source, Vec target);
    }
}
