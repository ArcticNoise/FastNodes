namespace FastNodes
{
    /// <summary>
    /// Marks a node item as a reroute pin: a dot with one input and one output that only bends a wire. The item is an ordinary
    /// view-model node (so it saves, copies and pastes with your other nodes); the editor only treats it specially when it
    /// is deleted, reconnecting what fed it to what it fed, in the same undo batch.
    /// </summary>
    public interface IRerouteNode
    {
    }
}
