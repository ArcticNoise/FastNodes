using FastNodes.Core;
using Xunit;

namespace FastNodes.Wpf.Tests
{
    public class PendingRouteTests
    {
        private sealed class RecordingRouter : IWireRouter
        {
            public readonly List<(Vec From, Vec To)> Calls = new List<(Vec, Vec)>();

            public Vec[]? Route(Vec source, Vec target)
            {
                Calls.Add((source, target));
                var mid = new Vec(target.X, source.Y);
                return new[] { source, mid, target };
            }
        }

        [Fact]
        public void The_link_being_dragged_is_routed_when_a_router_is_set() => TEditor.Run(f =>
        {
            var router = new RecordingRouter();
            f.Editor.WireRouter = router;
            f.Settle();
            var socket = f.Screen(440 + TNodeDrawer.OutCenter.X, 40 + TNodeDrawer.OutCenter.Y);
            Assert.True(f.Ctl.PointerDown(socket, EPointerButton.Left, EInputModifiers.None));
            router.Calls.Clear();
            var cursor = f.Screen(600, 300);
            f.Ctl.PointerMove(cursor);
            f.Settle();
            Assert.Contains(router.Calls, c => System.Math.Abs(c.To.X - 600) < 1e-6 && System.Math.Abs(c.To.Y - 300) < 1e-6);
            f.Ctl.Cancel();
        });
    }
}
