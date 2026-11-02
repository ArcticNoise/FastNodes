namespace FastNodes.Wpf.Tests
{
    public sealed class TLink
    {
        public TLink(TSocket from, TSocket to) { From = from; To = to; }
        public TSocket From { get; }
        public TSocket To { get; }
    }
}
