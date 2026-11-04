namespace FastNodes
{
    /// <summary>
    /// A node item that is a reroute pin: a mini node with one input and one output that only bends a wire. Template it like a node: a body that drags it, a real input Socket on one edge and a real output Socket on the other (no decorative socket-like shapes in between). The item is an ordinary
    /// view-model node (so it saves, copies and pastes with your other nodes); the editor only treats it specially when it
    /// is deleted, reconnecting what fed it to what it fed, in the same undo batch.
    /// </summary>
    public interface IRerouteNode
    {
        /// <summary>
        /// Rotation in degrees, clockwise, 0 = input on the left and output on the right. The editor turns the whole pin container
        /// (chrome, template and sockets) about its centre by it, re-anchors the sockets and turns the wire headings with it;
        /// do not rotate the template as well. The editor
        /// writes it in <see cref="FastNodes.Core.RerouteRotation.StepDegrees"/> steps (<see cref="NodeGraphCommands.RotateClockwise"/>,
        /// <see cref="NodeGraphCommands.RotateCounterClockwise"/>, Shift+wheel over a pin). Raise PropertyChanged for it.
        /// </summary>
        double Angle { get; set; }
    }
}
