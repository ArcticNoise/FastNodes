using System.Windows.Input;
using FastNodes.Core;
using Xunit;

namespace FastNodes.Wpf.Tests
{
    public class SubgraphCommandTests
    {
        private static (TSubgraphHost Host, TUndoSink Sink) Attach(TEditor f)
        {
            var host = new TSubgraphHost(f.Nodes);
            var sink = new TUndoSink();
            f.Editor.SubgraphHost = host;
            f.Editor.UndoSink = sink;
            return (host, sink);
        }

        [Fact]
        public void Commands_are_off_without_a_host() => TEditor.Run(f =>
        {
            f.Nodes[0].IsSelected = true;
            f.Settle();
            Assert.False(NodeGraphCommands.CreateSubgraph.CanExecute(null, f.Editor));
            Assert.False(f.Editor.CreateSubgraph());
            Assert.False(f.Editor.ExitSubgraph());
        });

        [Fact]
        public void Ctrl_G_collapses_the_selection_in_one_batch() => TEditor.Run(f =>
        {
            var inner = new TLink(f.Nodes[0].Outputs[0], f.Nodes[1].Inputs[0]);
            var crossing = new TLink(f.Nodes[1].Outputs[0], f.Nodes[2].Inputs[0]);
            f.Links.Add(inner);
            f.Links.Add(crossing);
            f.Settle();
            var (host, sink) = Attach(f);
            f.Nodes[1].IsSelected = true;
            f.Nodes[0].IsSelected = true;
            f.Settle();

            var g = Assert.IsType<KeyGesture>(Assert.Single(NodeGraphCommands.CreateSubgraph.InputGestures));
            Assert.Equal((Key.G, ModifierKeys.Control), (g.Key, g.Modifiers));
            NodeGraphCommands.CreateSubgraph.Execute(null, f.Editor);

            Assert.Equal(new[] { "begin CreateSubgraph", "end" }, sink.Log);
            var plan = host.Collapsed!;
            Assert.Equal(new object[] { f.Nodes[0], f.Nodes[1] }, plan.Nodes);
            Assert.Same(inner, plan.Inside.Single().Item);
            Assert.Same(crossing, plan.Removed.Single().Item);
            var port = plan.Ports.Single();
            Assert.Equal(ESocketDirection.Output, port.Direction);
            Assert.Same(f.Nodes[1].Outputs[0], port.Key);
            Assert.Same(f.Nodes[2].Inputs[0], port.Outer.Single());
            Assert.False(host.Bounds.IsEmpty);
        });

        [Fact]
        public void Expand_and_merge_need_a_selected_subgraph() => TEditor.Run(f =>
        {
            var (host, sink) = Attach(f);
            f.Nodes[0].IsSelected = true;
            f.Nodes[1].IsSelected = true;
            f.Settle();
            Assert.False(f.Editor.ExpandSubgraph());
            Assert.False(f.Editor.MergeIntoSubgraph());

            host.Subgraphs.Add(f.Nodes[1]);
            Assert.True(f.Editor.MergeIntoSubgraph());
            Assert.Equal(new object[] { f.Nodes[0] }, host.Merged!.Nodes);
            Assert.True(f.Editor.ExpandSubgraph());
            Assert.Equal(new[] { "merge", "expand" }, host.Log);
            Assert.Equal(new[] { "begin MergeSubgraph", "end", "begin ExpandSubgraph", "end" }, sink.Log);

            host.Subgraphs.Add(f.Nodes[0]);
            Assert.False(f.Editor.MergeIntoSubgraph()); // two subgraphs selected: which one is the target is unclear
        });

        [Fact]
        public void Enter_and_exit_are_navigation_and_restore_the_view() => TEditor.Run(f =>
        {
            var (host, sink) = Attach(f);
            host.Subgraphs.Add(f.Nodes[2]);
            f.Nodes[2].IsSelected = true;
            f.Settle();
            f.Editor.Zoom = 0.5;
            f.Settle();
            var view = f.Editor.ViewportOffset;

            Assert.True(f.Editor.EnterSubgraph());
            f.Settle();
            Assert.True(f.Editor.ExitSubgraph());
            f.Settle();

            Assert.Equal(new[] { "enter", "exit" }, host.Log);
            Assert.Empty(sink.Log);
            Assert.Equal(0.5, f.Editor.Zoom, 6);
            Assert.Equal(view, f.Editor.ViewportOffset);
        });

        [Fact]
        public void Adding_a_port_is_one_batch() => TEditor.Run(f =>
        {
            var (host, sink) = Attach(f);
            NodeGraphCommands.AddSubgraphInput.Execute(null, f.Editor);
            NodeGraphCommands.AddSubgraphOutput.Execute(null, f.Editor);
            Assert.Equal(new[] { "port Input", "port Output" }, host.Log);
            Assert.Equal(new[] { "begin AddPort", "end", "begin AddPort", "end" }, sink.Log);
        });
    }
}
