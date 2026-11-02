namespace FastNodes.Wpf.Tests
{
    // Consumer-style view models with no library base class.
    public sealed class TSocket
    {
        public TSocket(string name) { Name = name; }
        public string Name { get; }
    }
}
