namespace FastNodes.Core
{
    public enum EInteractionMode
    {
        Idle,
        /// <summary>Button is down on a node but has not moved past the drag threshold.</summary>
        PressingNode,
        DraggingNodes,
        Panning,
        Connecting,
        Selecting,

        /// <summary>An <see cref="IInteractionTool"/> owns the gesture.</summary>
        Tool,
    }
}
