using System;

namespace FastNodes.LoadProbe
{
    /// <summary>The commit under test has no API the scenario needs.</summary>
    internal sealed class UnsupportedException : Exception
    {
        public UnsupportedException(string member) : base("missing " + member)
        {
        }
    }
}
