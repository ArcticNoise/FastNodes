using System.Collections;
using System.Windows;
using System.Windows.Input;
using Xunit;

namespace FastNodes.Wpf.Tests
{
    public class ClipboardTests
    {
        [Fact]
        public void Copy_hands_the_view_model_the_selection_and_its_inner_links() => TEditor.Run(f =>
        {
            var e = f.Editor;
            f.Links.Add(new TLink(f.Nodes[0].Outputs[0], f.Nodes[1].Inputs[0]));
            f.Links.Add(new TLink(f.Nodes[1].Outputs[0], f.Nodes[2].Inputs[0]));
            f.Settle();
            ClipboardCopyEventArgs? got = null;
            e.CopyRequested += (_, a) => { got = a; a.Data = "blob"; a.Handled = true; };
            object? commanded = null;
            e.CopyCommand = new TCommand(o => commanded = o);

            Assert.False(ApplicationCommands.Copy.CanExecute(null, e));
            ApplicationCommands.SelectAll.Execute(null, e);
            ApplicationCommands.Copy.Execute(null, e);

            Assert.NotNull(got);
            Assert.False(got!.IsCut);
            Assert.Equal(3, got.Nodes.Count);
            Assert.Equal(2, got.Connections.Count);
            Assert.Null(commanded);
        });

        [Fact]
        public void A_handled_cut_deletes_the_selection_in_one_batch() => TEditor.Run(f =>
        {
            var e = f.Editor;
            var sink = new TUndoSink();
            e.UndoSink = sink;
            e.DeleteNodesCommand = new TCommand(o =>
            {
                foreach (var n in ((IList)o!).Cast<TNode>().ToList())
                {
                    f.Nodes.Remove(n);
                }
            });
            bool cut = false;
            e.CopyRequested += (_, a) => { cut = a.IsCut; a.Handled = true; };

            ApplicationCommands.SelectAll.Execute(null, e);
            ApplicationCommands.Cut.Execute(null, e);

            Assert.True(cut);
            Assert.Empty(f.Nodes);
            Assert.Equal(new[] { "begin Cut", "end" }, sink.Log);
        });

        [Fact]
        public void Paste_raises_the_world_point_without_touching_the_clipboard_by_default() => TEditor.Run(f =>
        {
            var e = f.Editor;
            ClipboardPasteEventArgs? got = null;
            e.PasteRequested += (_, a) => { got = a; a.Handled = true; };
            object? commanded = null;
            e.PasteCommand = new TCommand(o => commanded = o);

            Assert.True(ApplicationCommands.Paste.CanExecute(null, e));
            ApplicationCommands.Paste.Execute(new Point(7, 8), e);

            Assert.Equal(new Point(7, 8), got!.WorldPoint);
            Assert.Null(got.Data);
            Assert.Null(commanded);
        });
    }
}
