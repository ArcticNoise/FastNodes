using FastNodes.Core;
using Xunit;

namespace FastNodes.Wpf.Tests
{
    public class ValidatorTests
    {
        private static void DragLink(TEditor f, Vec from, Vec to, bool release)
        {
            f.Ctl.PointerDown(from, EPointerButton.Left, EInputModifiers.None);
            f.Ctl.PointerMove(from + (to - from) * 0.5);
            f.Ctl.PointerMove(to);
            if (release)
            {
                f.Ctl.PointerUp(to, EPointerButton.Left);
            }
            f.Settle();
        }

        [Fact]
        public void A_validator_rejects_with_a_reason_and_enforces_max_links() => TEditor.Run(f =>
        {
            var e = f.Editor;
            e.ConnectCommand = new TCommand(p =>
            {
                var r = (ConnectionRequest)p!;
                f.Links.Add(new TLink((TSocket)r.Source, (TSocket)r.Target));
            });
            e.ConnectionValidator = new TMaxLinks(e);
            var out0 = f.Screen(40 + TNodeDrawer.OutCenter.X, 40 + TNodeDrawer.OutCenter.Y);
            var out2 = f.Screen(440 + TNodeDrawer.OutCenter.X, 40 + TNodeDrawer.OutCenter.Y);
            var in1 = f.Screen(240 + TNodeDrawer.InCenter.X, 40 + TNodeDrawer.InCenter.Y);

            DragLink(f, out0, in1, release: true);
            Assert.Single(f.Links);
            Assert.Equal(1, e.GetConnectionCount(f.Nodes[1].Inputs[0]));
            Assert.Null(e.PendingRejectReason);

            DragLink(f, out2, in1, release: false);
            Assert.Equal("input already connected", e.PendingRejectReason);
            f.Ctl.PointerUp(in1, EPointerButton.Left);
            f.Settle();
            Assert.Single(f.Links);
            Assert.Null(e.PendingRejectReason);
        });
    }
}
