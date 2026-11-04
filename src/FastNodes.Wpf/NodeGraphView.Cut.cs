using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using FastNodes.Core;

namespace FastNodes
{
    public partial class NodeGraphView
    {
        private List<Vec>? _cutPath;

        /// <summary>Stroke of the cut line drawn while cutting (Ctrl+Alt+left drag). Default orange red; null hides the line (the cut still works).</summary>
        public Brush? CutStroke
        {
            get => (Brush?)GetValue(CutStrokeProperty);
            set => SetValue(CutStrokeProperty, value);
        }

        public static readonly DependencyProperty CutStrokeProperty = DependencyProperty.Register(
            nameof(CutStroke), typeof(Brush), typeof(NodeGraphView), new PropertyMetadata(Brushes.OrangeRed));

        /// <summary>The undo batch a pointer release falls into: a cut line, else a drop that connects.</summary>
        private string UpBatch => _ctl.Mode == EInteractionMode.Cutting ? UndoBatch.CutWires : UndoBatch.Connect;

        /// <summary>
        /// Disconnects every connection the world-space polyline <paramref name="worldPath"/> crosses through
        /// <c>DisconnectCommand</c>, as one <see cref="UndoBatch.CutWires"/> batch. Returns how many were requested.
        /// </summary>
        public int CutConnections(IEnumerable<Point> worldPath)
        {
            var path = new List<Vec>();
            foreach (var p in worldPath)
            {
                path.Add(p.ToVec());
            }
            return InGesture(UndoBatch.CutWires, () => _ctl.Cut(path));
        }

        /// <summary>
        /// Disconnects every connection of the socket bound to <paramref name="socketItem"/> through <c>DisconnectCommand</c>,
        /// as one <see cref="UndoBatch.Disconnect"/> batch (what Alt+click on a socket does). Returns how many; 0 when unknown.
        /// </summary>
        public int DisconnectSocket(object socketItem)
        {
            if (!_socketIdByItem.TryGetValue(socketItem, out var id) || !_graph.Contains(id))
            {
                return 0;
            }
            return InGesture(UndoBatch.Disconnect, () => _ctl.DisconnectSocket(id));
        }

        void IInteractionHost.OnCutPathChanged(IReadOnlyList<Vec>? path)
        {
            _cutPath = path == null ? null : new List<Vec>(path);
            _overlayDirty = true;
            Schedule();
        }

        private void RenderCutLine(DrawingContext dc)
        {
            var stroke = _tieStroke != null ? ZipTieBrush : CutStroke;
            if (_cutPath == null || _cutPath.Count < 2 || stroke == null)
            {
                return;
            }
            var pen = new Pen(stroke, 2 / _ctl.Viewport.Zoom) { DashStyle = DashStyles.Dash };
            pen.Freeze();
            var geo = new StreamGeometry();
            using (var ctx = geo.Open())
            {
                ctx.BeginFigure(_cutPath[0].ToPoint(), false, false);
                for (int i = 1; i < _cutPath.Count; i++)
                {
                    ctx.LineTo(_cutPath[i].ToPoint(), true, false);
                }
            }
            geo.Freeze();
            dc.DrawGeometry(null, pen, geo);
        }
    }
}
