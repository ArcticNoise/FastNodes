namespace FastNodes
{
    /// <summary>
    /// Groups the view-model changes one gesture makes into one undo step. The editor calls <see cref="BeginBatch"/> before
    /// the first change of a gesture and <see cref="EndBatch"/> after its last, always in pairs and never nested. Recording
    /// the changes and undoing them stays in the view model.
    /// </summary>
    public interface IEditorUndoSink
    {
        /// <summary>A gesture starts; <paramref name="name"/> is one of the <see cref="UndoBatch"/> names.</summary>
        void BeginBatch(string name);

        /// <summary>The gesture that the last <see cref="BeginBatch"/> started is over.</summary>
        void EndBatch();
    }
}
