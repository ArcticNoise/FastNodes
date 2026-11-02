using System;
using System.Collections.Generic;
using System.Windows;
using FastNodes.Core;

namespace FastNodes
{
    public partial class NodeGraphView
    {
        /// <summary>Copy or Cut ran with nodes selected; serialize them into <see cref="ClipboardCopyEventArgs.Data"/>.</summary>
        public event EventHandler<ClipboardCopyEventArgs>? CopyRequested;

        /// <summary>Paste ran; deserialize <see cref="ClipboardPasteEventArgs.Data"/> at its world point.</summary>
        public event EventHandler<ClipboardPasteEventArgs>? PasteRequested;

        public static readonly DependencyProperty ClipboardFormatProperty = DependencyProperty.Register(
            nameof(ClipboardFormat), typeof(string), typeof(NodeGraphView), new PropertyMetadata(null));

        /// <summary>System clipboard format for copied data. Null (default) keeps the editor off the clipboard.</summary>
        public string? ClipboardFormat
        {
            get => (string?)GetValue(ClipboardFormatProperty);
            set => SetValue(ClipboardFormatProperty, value);
        }

        /// <summary>Connection items whose source and target nodes are both selected.</summary>
        public IReadOnlyList<object> GetInnerConnections()
        {
            var list = new List<object>();
            if (_ctl.SelectedNodes.Count < 2)
            {
                return list;
            }
            for (int i = 0; i < _connItems.Count; i++)
            {
                var item = _connItems[i];
                if (item == null)
                {
                    continue;
                }
                var id = new ConnectionId(i);
                if (_ctl.IsSelected(_graph.GetSocketNode(_graph.GetSource(id))) && _ctl.IsSelected(_graph.GetSocketNode(_graph.GetTarget(id))))
                {
                    list.Add(item);
                }
            }
            return list;
        }

        private bool RaiseCopy(bool cut)
        {
            var handler = CopyRequested;
            if (handler == null || _ctl.SelectedNodes.Count == 0)
            {
                return false;
            }
            var e = new ClipboardCopyEventArgs(GetSelectedItems(), GetInnerConnections(), cut);
            handler(this, e);
            var format = ClipboardFormat;
            if (e.Data != null && format != null)
            {
                Clipboard.SetData(format, e.Data);
            }
            return e.Handled;
        }

        private bool RaisePaste(Point world)
        {
            var handler = PasteRequested;
            if (handler == null)
            {
                return false;
            }
            var format = ClipboardFormat;
            object? data = format != null && Clipboard.ContainsData(format) ? Clipboard.GetData(format) : null;
            var e = new ClipboardPasteEventArgs(world, data);
            handler(this, e);
            return e.Handled;
        }

        private void RunCopy()
        {
            if (!RaiseCopy(false))
            {
                Forward(CopyCommand, SelectionParameter());
            }
        }

        private void RunCut()
            => InGesture(UndoBatch.Cut, () =>
            {
                if (CopyRequested != null)
                {
                    EnsureBatch();
                }
                if (RaiseCopy(true))
                {
                    _ctl.KeyDown(EEditorKey.Delete);
                }
                else if (CutCommand is { } cmd && SelectionParameter() is { } items && cmd.CanExecute(items))
                {
                    EnsureBatch();
                    cmd.Execute(items);
                }
                return true;
            });

        private void RunPaste(Point world)
            => InGesture(UndoBatch.Paste, () =>
            {
                if (PasteRequested != null)
                {
                    EnsureBatch();
                }
                if (!RaisePaste(world) && PasteCommand is { } cmd && cmd.CanExecute(world))
                {
                    EnsureBatch();
                    cmd.Execute(world);
                }
                return true;
            });
    }
}
