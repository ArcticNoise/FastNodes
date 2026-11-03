using System.Windows;
using FastNodes.Core;

namespace FastNodes.Wpf.Tests
{
    /// <summary>Records what the editor asks of the view model; subgraphs are the nodes in <see cref="Subgraphs"/>.</summary>
    public sealed class TSubgraphHost : ISubgraphHost
    {
        private readonly IEnumerable<TNode> _nodes;

        public TSubgraphHost(IEnumerable<TNode> nodes) => _nodes = nodes;

        public readonly List<string> Log = new List<string>();
        public readonly HashSet<TNode> Subgraphs = new HashSet<TNode>();
        public CollapsePlan? Collapsed;
        public Rect Bounds;
        public ExpandPlan? Expanded;
        public MergePlan? Merged;

        public object? GetSocketNode(object socket) => _nodes.FirstOrDefault(n => n.Inputs.Contains(socket) || n.Outputs.Contains(socket));

        public bool IsSubgraph(object node) => node is TNode n && Subgraphs.Contains(n);

        public IReadOnlyList<PortBinding> GetPorts(object subgraph) => new List<PortBinding>();

        public IReadOnlyList<GraphLink> GetInnerLinks(object subgraph) => new List<GraphLink>();

        public object? CreateSubgraph(CollapsePlan plan, Rect bounds)
        {
            Log.Add("create");
            Collapsed = plan;
            Bounds = bounds;
            return new object();
        }

        public void ExpandSubgraph(object subgraph, ExpandPlan plan)
        {
            Log.Add("expand");
            Expanded = plan;
        }

        public void MergeIntoSubgraph(object subgraph, MergePlan plan)
        {
            Log.Add("merge");
            Merged = plan;
        }

        public bool AddPort(ESocketDirection direction)
        {
            Log.Add("port " + direction);
            return true;
        }

        public bool EnterSubgraph(object subgraph)
        {
            Log.Add("enter");
            return true;
        }

        public bool ExitSubgraph()
        {
            Log.Add("exit");
            return true;
        }
    }
}
