using System.Collections;
using System.Windows.Input;
using Xunit;

namespace FastNodes.Wpf.Tests
{
    public class UndoToggleTests
    {
        [Fact]
        public void IsUndoEnabled_false_opens_no_batches_and_leaves_undo_redo_unhandled() => TEditor.Run(f =>
        {
            var e = f.Editor;
            Assert.True(e.IsUndoEnabled);
            var sink = new TUndoSink();
            e.UndoSink = sink;
            object? duplicated = null, undone = null, redone = null;
            e.DuplicateCommand = new TCommand(o => duplicated = o);
            e.UndoCommand = new TCommand(o => undone = "undo");
            e.RedoCommand = new TCommand(o => redone = "redo");
            e.IsUndoEnabled = false;

            ApplicationCommands.SelectAll.Execute(null, e);
            NodeGraphCommands.Duplicate.Execute(null, e);
            Assert.Equal(3, ((IList)duplicated!).Count); // the command still runs
            Assert.Empty(sink.Log);                       // but no batch was opened

            Assert.False(ApplicationCommands.Undo.CanExecute(null, e));
            ApplicationCommands.Undo.Execute(null, e);
            ApplicationCommands.Redo.Execute(null, e);
            Assert.Null(undone);
            Assert.Null(redone);

            e.IsUndoEnabled = true;
            ApplicationCommands.Undo.Execute(null, e);
            NodeGraphCommands.Duplicate.Execute(null, e);
            Assert.Equal("undo", undone);
            Assert.Equal(new[] { "begin Duplicate", "end" }, sink.Log);
        });
    }
}
