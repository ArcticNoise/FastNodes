using System.Windows;

namespace FastNodes.Demo
{
    public sealed class NoteNode : NodeViewModel
    {
        private string _text;
        public NoteNode(Point p, string text) : base("Note", p) { _text = text; Output = Out("Text", EPortType.Text); }
        public string Text { get => _text; set => Set(ref _text, value); }
        public SocketViewModel Output { get; }
    }
}
