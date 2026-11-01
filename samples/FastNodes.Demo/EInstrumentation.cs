using System;

namespace FastNodes.Demo
{
    /// <summary>What runs alongside a measured phase. Each piece can cost frames, so idle is measured under each alone.</summary>
    [Flags]
    public enum EInstrumentation
    {
        None = 0,
        /// <summary>The HUD text timer.</summary>
        Hud = 1,
        /// <summary>Dispatcher operation hooks and layout counters: the COST line and the budgets.</summary>
        Dispatcher = 2,
        /// <summary>UI thread and process cycle counters read every frame.</summary>
        Cycles = 4,
        /// <summary>DwmGetCompositionTimingInfo read every frame.</summary>
        Dwm = 8,
        /// <summary>The setup for budgeted phases.</summary>
        Measured = Dispatcher | Cycles,
    }
}
