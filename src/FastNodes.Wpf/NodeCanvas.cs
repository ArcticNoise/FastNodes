using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace FastNodes
{
    /// <summary>
    /// Items panel of <see cref="NodeGraphView"/>. Places each <see cref="NodeContainer"/> at its <see cref="NodeContainer.Location"/>
    /// in world coordinates. Children are measured with unbounded size, like a Canvas.
    /// Moving a node does not invalidate this panel. The moved container is arranged on its own (see <see cref="Place"/>),
    /// so a drag costs one arrange per moved node instead of one per node in the graph.
    /// It virtualizes: with a <see cref="NodeGraphView.NodeDrawer"/> the editor asks it for the containers it wants (see
    /// <see cref="Realize"/>) and the other nodes are drawn; without one every item gets a container, as in a plain Panel.
    /// </summary>
    public class NodeCanvas : VirtualizingPanel
    {
        private static readonly Size Infinite = new Size(double.PositiveInfinity, double.PositiveInfinity);
        private bool _inLayout;

        private EditorDiagnostics? Diagnostics => (ItemsControl.GetItemsOwner(this) as NodeGraphView)?.Diagnostics;

        protected override Size MeasureOverride(Size availableSize)
        {
            long t = EditorDiagnostics.Now();
            var children = InternalChildren; // connects the generator
            var editor = ItemsControl.GetItemsOwner(this) as NodeGraphView;
            if (editor != null)
            {
                editor.NodesHost = this;
                if (editor.RealizesAllNodes)
                {
                    RealizeAll(editor.Items.Count);
                }
            }
            _inLayout = true;
            foreach (UIElement child in children)
            {
                child?.Measure(Infinite);
            }
            _inLayout = false;
            var d = Diagnostics;
            if (d != null)
            {
                d.CanvasMeasures++;
                d.CanvasMeasureMs += EditorDiagnostics.Since(t);
            }
            return default;
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            long t = EditorDiagnostics.Now();
            _inLayout = true;
            foreach (UIElement child in InternalChildren)
            {
                if (child == null)
                {
                    continue;
                }
                Point at = child is NodeContainer c ? c.Location : default;
                child.Arrange(new Rect(at, child.DesiredSize));
            }
            _inLayout = false;
            var d = Diagnostics;
            if (d != null)
            {
                d.CanvasArranges++;
                d.CanvasArrangeMs += EditorDiagnostics.Since(t);
            }
            return finalSize;
        }

        private void RealizeAll(int count)
        {
            if (InternalChildren.Count >= count)
            {
                return;
            }
            var gen = ItemContainerGenerator;
            if (gen == null)
            {
                return;
            }
            // Every item before index i is realized by the time i is reached, so i is also the child index.
            using (gen.StartAt(gen.GeneratorPositionFromIndex(0), GeneratorDirection.Forward, true))
            {
                for (int i = 0; i < count; i++)
                {
                    var child = gen.GenerateNext(out bool isNew) as UIElement;
                    if (child == null)
                    {
                        break;
                    }
                    if (!isNew)
                    {
                        continue;
                    }
                    if (i >= InternalChildren.Count)
                    {
                        AddInternalChild(child);
                    }
                    else
                    {
                        InsertInternalChild(i, child);
                    }
                    gen.PrepareItemContainer(child);
                }
            }
        }

        /// <summary>Creates (or returns) the container for the item at <paramref name="index"/>.</summary>
        internal UIElement? Realize(int index)
        {
            var children = InternalChildren;
            var gen = ItemContainerGenerator;
            if (gen == null)
            {
                return null;
            }
            GeneratorPosition pos = gen.GeneratorPositionFromIndex(index);
            int childIndex = pos.Offset == 0 ? pos.Index : pos.Index + 1;
            using (gen.StartAt(pos, GeneratorDirection.Forward, true))
            {
                var child = gen.GenerateNext(out bool isNew) as UIElement;
                if (child == null || !isNew)
                {
                    return child;
                }
                if (childIndex >= children.Count)
                {
                    AddInternalChild(child);
                }
                else
                {
                    InsertInternalChild(childIndex, child);
                }
                gen.PrepareItemContainer(child);
                return child;
            }
        }

        /// <summary>Drops a container the editor no longer wants. The generator clears it.</summary>
        internal void Derealize(UIElement child)
        {
            int i = InternalChildren.IndexOf(child);
            if (i < 0)
            {
                return;
            }
            ItemContainerGenerator.Remove(new GeneratorPosition(i, 0), 1);
            RemoveInternalChildRange(i, 1);
        }

        protected override void OnItemsChanged(object sender, ItemsChangedEventArgs args)
        {
            switch (args.Action)
            {
                case System.Collections.Specialized.NotifyCollectionChangedAction.Remove:
                case System.Collections.Specialized.NotifyCollectionChangedAction.Replace:
                case System.Collections.Specialized.NotifyCollectionChangedAction.Move:
                    if (args.ItemUICount > 0)
                    {
                        RemoveInternalChildRange(args.Position.Index, args.ItemUICount);
                    }
                    break;
                case System.Collections.Specialized.NotifyCollectionChangedAction.Reset:
                    if (InternalChildren.Count > 0)
                    {
                        RemoveInternalChildRange(0, InternalChildren.Count);
                    }
                    break;
            }
            base.OnItemsChanged(sender, args);
            InvalidateMeasure();
        }

        /// <summary>
        /// Moves one child to its new location. When layout is otherwise clean, only that child is arranged.
        /// Otherwise the panel's next arrange pass picks the location up.
        /// </summary>
        internal void Place(NodeContainer child, EditorDiagnostics? diagnostics)
        {
            if (!_inLayout && IsArrangeValid && IsMeasureValid && child.IsMeasureValid && child.IsArrangeValid)
            {
                child.Arrange(new Rect(child.Location, child.DesiredSize));
                if (diagnostics != null)
                {
                    diagnostics.DirectArranges++;
                }
            }
            else
            {
                InvalidateArrange();
            }
        }
    }
}
