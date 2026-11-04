using System;
using System.Collections;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Threading;
using FastNodes.Core;

namespace FastNodes
{
    public partial class NodeGraphView
    {
        private readonly Stack<Viewport> _levelViews = new Stack<Viewport>();

        public static readonly DependencyProperty SubgraphHostProperty = DependencyProperty.Register(
            nameof(SubgraphHost), typeof(ISubgraphHost), typeof(NodeGraphView), new PropertyMetadata(null));

        /// <summary>The view model side of subgraphs; null (the default) turns the subgraph commands off.</summary>
        public ISubgraphHost? SubgraphHost
        {
            get => (ISubgraphHost?)GetValue(SubgraphHostProperty);
            set => SetValue(SubgraphHostProperty, value);
        }

        /// <summary>
        /// Makes a subgraph of the selected nodes in one <see cref="UndoBatch.CreateSubgraph"/> batch. Connections that cross
        /// the selection's edge become its sockets (see <see cref="SubgraphPlanner.PlanCollapse"/>). Returns false when
        /// nothing is selected or no <see cref="SubgraphHost"/> is set.
        /// </summary>
        public bool CreateSubgraph()
        {
            var host = SubgraphHost;
            var nodes = SortedSelection();
            if (host == null || nodes.Count == 0)
            {
                return false;
            }
            var plan = SubgraphPlanner.PlanCollapse(nodes, CurrentLinks(), host.GetSocketNode);
            Rect area = Rect.Empty;
            foreach (var n in nodes)
            {
                var b = GetNodeBounds(n);
                if (b.HasValue)
                {
                    area.Union(b.Value);
                }
            }
            object? made = null;
            InSubgraphBatch(UndoBatch.CreateSubgraph, () => made = host.CreateSubgraph(plan, area));
            return made != null;
        }

        /// <summary>
        /// Dissolves <paramref name="subgraph"/>, or every selected subgraph when it is null, into the shown level, each in
        /// one <see cref="UndoBatch.ExpandSubgraph"/> batch. Returns false when there was none.
        /// </summary>
        public bool ExpandSubgraph(object? subgraph = null)
        {
            var host = SubgraphHost;
            if (host == null)
            {
                return false;
            }
            var targets = subgraph != null ? new List<object> { subgraph } : SelectedSubgraphs(host);
            targets.RemoveAll(t => !host.IsSubgraph(t));
            foreach (var t in targets)
            {
                var plan = SubgraphPlanner.PlanExpand(CurrentLinks(), host.GetPorts(t), host.GetInnerLinks(t));
                InSubgraphBatch(UndoBatch.ExpandSubgraph, () => host.ExpandSubgraph(t, plan));
            }
            return targets.Count > 0;
        }

        /// <summary>
        /// Moves the selected nodes into <paramref name="subgraph"/>, or into the one selected subgraph when it is null, in
        /// one <see cref="UndoBatch.MergeSubgraph"/> batch (see <see cref="SubgraphPlanner.PlanMerge"/>). Returns false
        /// unless exactly one target subgraph and at least one other node are selected.
        /// </summary>
        public bool MergeIntoSubgraph(object? subgraph = null)
        {
            var host = SubgraphHost;
            if (host == null)
            {
                return false;
            }
            var nodes = SortedSelection();
            if (subgraph == null)
            {
                var found = SelectedSubgraphs(host);
                if (found.Count != 1)
                {
                    return false;
                }
                subgraph = found[0];
            }
            nodes.RemoveAll(n => ReferenceEquals(n, subgraph));
            if (nodes.Count == 0 || !host.IsSubgraph(subgraph))
            {
                return false;
            }
            var target = subgraph;
            var plan = SubgraphPlanner.PlanMerge(nodes, CurrentLinks(), host.GetSocketNode, host.GetPorts(target), host.GetInnerLinks(target));
            InSubgraphBatch(UndoBatch.MergeSubgraph, () => host.MergeIntoSubgraph(target, plan));
            return true;
        }

        /// <summary>Adds an unconnected input or output to the subgraph being shown, in one <see cref="UndoBatch.AddPort"/> batch.</summary>
        public bool AddSubgraphPort(ESocketDirection direction)
        {
            var host = SubgraphHost;
            if (host == null || direction == ESocketDirection.Both)
            {
                return false;
            }
            bool added = false;
            InSubgraphBatch(UndoBatch.AddPort, () => added = host.AddPort(direction));
            return added;
        }

        /// <summary>
        /// Shows the inside of <paramref name="subgraph"/>, or of the one selected subgraph when it is null, and fits it in
        /// view. The current viewport is kept for <see cref="ExitSubgraph"/>. Navigation is not an undo step.
        /// </summary>
        public bool EnterSubgraph(object? subgraph = null)
        {
            var host = SubgraphHost;
            if (host == null)
            {
                return false;
            }
            if (subgraph == null)
            {
                var found = SelectedSubgraphs(host);
                if (found.Count != 1 || _ctl.SelectedNodes.Count != 1)
                {
                    return false;
                }
                subgraph = found[0];
            }
            if (!host.IsSubgraph(subgraph))
            {
                return false;
            }
            var view = _ctl.Viewport;
            if (!host.EnterSubgraph(subgraph))
            {
                return false;
            }
            _levelViews.Push(view);
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => FitToContent()));
            return true;
        }

        /// <summary>Shows the parent level again with the viewport it had when it was left.</summary>
        public bool ExitSubgraph()
        {
            var host = SubgraphHost;
            if (host == null || !host.ExitSubgraph())
            {
                return false;
            }
            if (_levelViews.Count > 0)
            {
                _ctl.SetViewport(_levelViews.Pop());
            }
            return true;
        }

        private bool CanEditSubgraphs() => SubgraphHost != null && _ctl.Mode == EInteractionMode.Idle;

        private bool CanEnterSubgraph()
        {
            var host = SubgraphHost;
            return host != null && _ctl.Mode == EInteractionMode.Idle && _ctl.SelectedNodes.Count == 1 && SelectedSubgraphs(host).Count == 1;
        }

        private void InSubgraphBatch(string name, Action change)
        {
            var sink = ActiveUndoSink;
            bool batch = sink != null && !_batchOpen && !_moveBatchOpen;
            if (batch)
            {
                sink!.BeginBatch(name);
            }
            try
            {
                change();
            }
            finally
            {
                if (batch)
                {
                    sink!.EndBatch();
                }
            }
        }

        // Selected node items in node id order, so a plan does not depend on the order they were clicked in.
        private List<object> SortedSelection()
        {
            var ids = new List<NodeId>(_ctl.SelectedNodes);
            ids.Sort((a, b) => a.Value.CompareTo(b.Value));
            return ItemsOf(ids);
        }

        private List<object> SelectedSubgraphs(ISubgraphHost host)
        {
            var list = SortedSelection();
            list.RemoveAll(n => !host.IsSubgraph(n));
            return list;
        }

        // The shown level's links as the view model holds them (ConnectionsSource), realized or not.
        private List<GraphLink> CurrentLinks()
        {
            var links = new List<GraphLink>();
            if (ConnectionsSource is IEnumerable items)
            {
                foreach (var item in items)
                {
                    if (item != null && _sourcePath.GetValue(item) is object s && _targetPath.GetValue(item) is object t)
                    {
                        links.Add(new GraphLink(s, t, item));
                    }
                }
            }
            return links;
        }
    }
}
