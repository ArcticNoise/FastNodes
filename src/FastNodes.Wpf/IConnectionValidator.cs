namespace FastNodes
{
    /// <summary>
    /// A connection rule with a reason, checked before <see cref="NodeGraphView.ConnectCommand"/>. Socket kinds and link
    /// limits live in the view model: compare the socket items, and use <see cref="NodeGraphView.GetConnectionCount"/>
    /// for a max-links rule. Runs while a link is dragged over sockets, so keep it cheap.
    /// </summary>
    public interface IConnectionValidator
    {
        ConnectVerdict Validate(ConnectionRequest request);
    }
}
