using Xunit;

namespace FastNodes.Core.Tests
{
    public class MinimapMapTests
    {
        private const double W = 200, H = 150, Inset = 1;

        private static bool Fits(MinimapMap map, Box world)
        {
            var a = map.ToMinimap(world.Location);
            var b = map.ToMinimap(new Vec(world.Right, world.Bottom));
            const double eps = 1e-9;
            return a.X >= Inset - eps && a.Y >= Inset - eps && b.X <= W - Inset + eps && b.Y <= H - Inset + eps;
        }

        [Fact]
        public void Viewport_far_larger_than_the_graph_still_fits()
        {
            // V's zoom 0.1: the graph is ~1500 wide, the view ~10 000 wide and off to one side.
            var nodes = new Box(0, 0, 1500, 600);
            var view = new Box(-8000, -4000, 10240, 5480);
            var map = MinimapMap.Fit(nodes, view, W, H, Inset)!.Value;
            Assert.True(Fits(map, view));
            Assert.True(Fits(map, nodes));
        }

        [Fact]
        public void Viewport_inside_the_graph_keeps_the_graph_extent()
        {
            var nodes = new Box(0, 0, 4000, 3000);
            var map = MinimapMap.Fit(nodes, new Box(100, 100, 800, 600), W, H, Inset)!.Value;
            Assert.Equal(nodes, map.Extent);
        }

        [Fact]
        public void ToWorld_inverts_ToMinimap()
        {
            var map = MinimapMap.Fit(new Box(10, 20, 300, 100), new Box(-50, 0, 100, 400), W, H, Inset)!.Value;
            var p = map.ToWorld(map.ToMinimap(new Vec(123, 45)));
            Assert.Equal(123, p.X, 9);
            Assert.Equal(45, p.Y, 9);
        }

        [Fact]
        public void Nothing_to_show_gives_no_map()
        {
            Assert.Null(MinimapMap.Fit(null, null, W, H, Inset));
            Assert.Null(MinimapMap.Fit(new Box(0, 0, 1, 1), null, 0, 0, Inset));
        }
    }
}
