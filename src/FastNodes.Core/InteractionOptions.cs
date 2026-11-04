namespace FastNodes.Core
{
    /// <summary>Tunables. Distances are in screen pixels so they feel the same at every zoom.</summary>
    public sealed class InteractionOptions
    {
        public double MinZoom { get; set; } = 0.1;
        public double MaxZoom { get; set; } = 4;
        public double DragThreshold { get; set; } = 3;
        public double HitTolerance { get; set; } = 4;
        /// <summary>World-unit grid that dragged nodes snap to. 0 disables snapping.</summary>
        public double GridSnap { get; set; }
        public bool AllowCycles { get; set; } = true;

        /// <summary>Button of the cut gesture (draw a line; crossed connections are disconnected). Default right.</summary>
        public EPointerButton CutButton { get; set; } = EPointerButton.Right;

        /// <summary>Modifiers held to start a cut with <see cref="CutButton"/>. Default Ctrl+Alt. <see cref="EInputModifiers.None"/> turns the gesture off.</summary>
        public EInputModifiers CutModifiers { get; set; } = EInputModifiers.Control | EInputModifiers.Alt;
    }
}
