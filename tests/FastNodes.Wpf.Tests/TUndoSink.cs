
namespace FastNodes.Wpf.Tests
{
    public sealed class TUndoSink : IEditorUndoSink
    {
        public readonly List<string> Log = new List<string>();
        public void BeginBatch(string name) => Log.Add("begin " + name);
        public void EndBatch() => Log.Add("end");
    }
}
