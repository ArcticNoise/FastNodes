namespace FastNodes
{
    /// <summary>
    /// Styles each connection. Called whenever connection geometry is rebuilt (tiles, drags), so it must be cheap,
    /// must not allocate, and must answer the same for the same inputs. After a change call
    /// <see cref="NodeGraphView.InvalidateConnectionStyles"/>.
    /// </summary>
    public interface IConnectionStyler
    {
        ConnectionStyle GetStyle(object connection, bool isSelected);
    }
}
