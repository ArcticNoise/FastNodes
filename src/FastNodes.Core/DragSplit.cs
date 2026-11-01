using System.Collections.Generic;

namespace FastNodes.Core
{
    /// <summary>
    /// Splits the connections of a node drag. Rigid connections have both ends on moving nodes: while every moving node keeps
    /// the same offset from where the split was taken, they only translate, so one drawing can be moved instead of redrawn.
    /// Boundary connections have one moving end and change shape every step. Everything else stays in the static layer.
    /// </summary>
    public sealed class DragSplit
    {
        private readonly HashSet<NodeId> _moving = new HashSet<NodeId>();
        private readonly List<NodeId> _movingList = new List<NodeId>();
        private readonly List<Vec> _origins = new List<Vec>();
        private readonly HashSet<ConnectionId> _scratch = new HashSet<ConnectionId>();

        /// <summary>Every connection with at least one moving end. The static layer skips these.</summary>
        public HashSet<ConnectionId> All { get; } = new HashSet<ConnectionId>();

        public List<ConnectionId> Rigid { get; } = new List<ConnectionId>();

        public List<ConnectionId> Boundary { get; } = new List<ConnectionId>();

        public bool Active { get; private set; }

        /// <summary>Starts a drag of <paramref name="moving"/>. With <paramref name="rigid"/> false every attached connection is boundary.</summary>
        public void Begin(Graph graph, IReadOnlyList<NodeId> moving, bool rigid)
        {
            Clear();
            Active = true;
            for (int i = 0; i < moving.Count; i++)
            {
                if (_moving.Add(moving[i]))
                {
                    _movingList.Add(moving[i]);
                }
            }
            graph.ConnectionsOfNodes(_movingList, _scratch);
            foreach (var c in _scratch)
            {
                All.Add(c);
                bool both = _moving.Contains(graph.GetSocketNode(graph.GetSource(c))) && _moving.Contains(graph.GetSocketNode(graph.GetTarget(c)));
                (rigid && both ? Rigid : Boundary).Add(c);
            }
            _scratch.Clear();
            Rebase(graph);
        }

        /// <summary>Records where the moving nodes are now; <see cref="TryCommonOffset"/> measures from here. Call after drawing the rigid set.</summary>
        public void Rebase(Graph graph)
        {
            _origins.Clear();
            for (int i = 0; i < _movingList.Count; i++)
            {
                _origins.Add(graph.GetNodeBounds(_movingList[i]).Location);
            }
        }

        /// <summary>Measures from these positions, one per moving node in drag order. False, and no change, on a count mismatch.</summary>
        public bool Rebase(IReadOnlyList<Vec> origins)
        {
            if (origins.Count != _movingList.Count)
            {
                return false;
            }
            _origins.Clear();
            for (int i = 0; i < origins.Count; i++)
            {
                _origins.Add(origins[i]);
            }
            return true;
        }

        /// <summary>
        /// The one offset every moving node has from its rebase position, or false if they moved differently
        /// (for example snapping each node on its own), in which case the rigid drawing would be wrong.
        /// </summary>
        public bool TryCommonOffset(Graph graph, out Vec offset, double tolerance = 1e-6)
        {
            offset = Vec.Zero;
            for (int i = 0; i < _movingList.Count; i++)
            {
                Vec d = graph.GetNodeBounds(_movingList[i]).Location - _origins[i];
                if (i == 0)
                {
                    offset = d;
                }
                else if (System.Math.Abs(d.X - offset.X) > tolerance || System.Math.Abs(d.Y - offset.Y) > tolerance)
                {
                    return false;
                }
            }
            return true;
        }

        /// <summary>Gives up on translation for the rest of the drag: rigid connections become boundary.</summary>
        public void Demote()
        {
            Boundary.AddRange(Rigid);
            Rigid.Clear();
        }

        /// <summary>Forgets one connection, for example when it is removed mid-drag.</summary>
        public void Remove(ConnectionId c)
        {
            if (!All.Remove(c))
            {
                return;
            }
            Rigid.Remove(c);
            Boundary.Remove(c);
        }

        public void Clear()
        {
            Active = false;
            _moving.Clear();
            _movingList.Clear();
            _origins.Clear();
            All.Clear();
            Rigid.Clear();
            Boundary.Clear();
        }
    }
}
