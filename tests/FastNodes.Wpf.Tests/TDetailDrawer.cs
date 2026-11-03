using System.Windows.Media;
using FastNodes.Core;

namespace FastNodes.Wpf.Tests
{
    /// <summary><see cref="TNodeDrawer"/> that supports <see cref="EDetailLevel.NoText"/>, recording the level of each draw.</summary>
    public sealed class TDetailDrawer : INodeDetailDrawer
    {
        public readonly TNodeDrawer Inner = new TNodeDrawer();
        public readonly List<EDetailLevel> Levels = new List<EDetailLevel>();

        public NodeLayout? Describe(object item) => Inner.Describe(item);

        public void Draw(DrawingContext dc, object item, NodeDrawContext context)
        {
            Levels.Add(context.DetailLevel);
            Inner.Draw(dc, item, context);
        }

        public bool SupportsDetail(EDetailLevel level) => level == EDetailLevel.NoText;
    }
}
