namespace FastNodes
{
    /// <summary>
    /// Marks a node item as a reroute pin: a mini node with one input and one output that only bends a wire. Template it like a node: a body that drags it, a real input Socket on one edge and a real output Socket on the other (no decorative socket-like shapes in between). The item is an ordinary
    /// view-model node (so it saves, copies and pastes with your other nodes); the editor only treats it specially when it
    /// is deleted, reconnecting what fed it to what it fed, in the same undo batch.
    /// </summary>
    public interface IRerouteNode
    {
    }
}
