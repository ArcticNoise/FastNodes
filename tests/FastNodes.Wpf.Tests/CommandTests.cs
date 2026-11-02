using System.Collections;
using System.Windows;
using System.Windows.Input;
using Xunit;

namespace FastNodes.Wpf.Tests
{
    public class CommandTests
    {
        [Fact]
        public void Standard_commands_select_and_backspace_deletes() => TEditor.Run(f =>
        {
            var e = f.Editor;
            e.DeleteNodesCommand = new TCommand(o =>
            {
                foreach (var n in ((IList)o!).Cast<TNode>().ToList())
                {
                    f.Nodes.Remove(n);
                }
            });
            Assert.False(ApplicationCommands.Delete.CanExecute(null, e));
            Assert.True(ApplicationCommands.SelectAll.CanExecute(null, e));
            ApplicationCommands.SelectAll.Execute(null, e);
            Assert.Equal(3, e.GetSelectedItems().Count);
            Assert.True(NodeGraphCommands.FitToSelection.CanExecute(null, e));
            NodeGraphCommands.ClearSelection.Execute(null, e);
            Assert.Empty(e.GetSelectedItems());
            Assert.False(NodeGraphCommands.FitToSelection.CanExecute(null, e));

            ApplicationCommands.SelectAll.Execute(null, e);
            Assert.True(f.Key(Key.Back));
            Assert.Empty(f.Nodes);
        });

        [Fact]
        public void Clipboard_duplicate_and_undo_commands_forward_to_the_view_model() => TEditor.Run(f =>
        {
            var e = f.Editor;
            var sink = new TUndoSink();
            e.UndoSink = sink;
            object? copied = null, duplicated = null, pasted = null, undone = null;
            e.CopyCommand = new TCommand(o => copied = o);
            e.DuplicateCommand = new TCommand(o => duplicated = o);
            e.PasteCommand = new TCommand(o => pasted = o);
            e.UndoCommand = new TCommand(o => undone = o ?? "undo");

            Assert.False(ApplicationCommands.Copy.CanExecute(null, e)); // nothing selected
            ApplicationCommands.SelectAll.Execute(null, e);
            ApplicationCommands.Copy.Execute(null, e);
            Assert.Equal(3, ((IList)copied!).Count);
            Assert.Empty(sink.Log);

            NodeGraphCommands.Duplicate.Execute(null, e);
            Assert.Equal(3, ((IList)duplicated!).Count);
            Assert.Equal(new[] { "begin Duplicate", "end" }, sink.Log);

            ApplicationCommands.Paste.Execute(new Point(5, 6), e);
            Assert.Equal(new Point(5, 6), pasted);
            ApplicationCommands.Paste.Execute(null, e);
            Assert.IsType<Point>(pasted);

            ApplicationCommands.Undo.Execute(null, e);
            Assert.Equal("undo", undone);
            Assert.False(ApplicationCommands.Redo.CanExecute(null, e));
        });
    }
}
