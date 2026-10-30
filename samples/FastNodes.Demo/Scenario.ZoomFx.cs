using System;
using System.Threading.Tasks;
using FastNodes;

namespace FastNodes.Demo
{
    public partial class Scenario
    {
        /// <summary>
        /// Wheel zoom-in notch by notch, then a fast zoom-out, grabbing the screen every frame. The GRAB lines' colored share
        /// shows a wire flash as a spike within a notch and a gap as a dip.
        /// </summary>
        private async Task ZoomFx()
        {
            var c = EditorCenterDevice();
            Native.SetCursorPos((int)c.X, (int)c.Y);
            await Frames(3);
            Grab("fx-start");
            for (int n = 0; n < 4; n++)
            {
                Native.mouse_event(Native.Wheel, 0, 0, 120, UIntPtr.Zero);
                for (int f = 0; f < 30; f++) { await Frames(1); Grab(ScenarioReport.Line($"fx-in{n}-f{f}")); }
            }
            await SettleZoom();
            Grab("fx-in-settled");
            for (int n = 0; n < 6; n++) { Native.mouse_event(Native.Wheel, 0, 0, -120, UIntPtr.Zero); await Frames(1); Grab(ScenarioReport.Line($"fx-out-n{n}")); }
            for (int f = 0; f < 40; f++) { await Frames(1); Grab(ScenarioReport.Line($"fx-out-f{f}")); }
            await SettleZoom();
            Grab("fx-out-settled");
            Log($"ZOOMFX done");
        }
    }
}
