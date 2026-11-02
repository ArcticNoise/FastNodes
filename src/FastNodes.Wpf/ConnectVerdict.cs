namespace FastNodes
{
    /// <summary>The answer of an <see cref="IConnectionValidator"/>: allowed, or rejected with an optional reason to show.</summary>
    public readonly struct ConnectVerdict
    {
        private ConnectVerdict(bool allowed, string? reason)
        {
            Allowed = allowed;
            Reason = reason;
        }

        public static ConnectVerdict Allow => new ConnectVerdict(true, null);

        public bool Allowed { get; }

        /// <summary>Why the link is rejected, or null.</summary>
        public string? Reason { get; }

        public static ConnectVerdict Reject(string? reason = null) => new ConnectVerdict(false, reason);
    }
}
