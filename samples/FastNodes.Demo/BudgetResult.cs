using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using FastNodes.Core;

namespace FastNodes.Demo
{
    /// <summary>One budget verdict. The scenario logs it as a BUDGET PASS or BUDGET FAIL check.</summary>
    public readonly struct BudgetResult
    {
        public BudgetResult(string name, bool ok, string detail) { Name = name; Ok = ok; Detail = detail; }
        public string Name { get; }
        public bool Ok { get; }
        public string Detail { get; }
        public override string ToString() => (Ok ? "PASS " : "FAIL ") + Name + " (" + Detail + ")";
    }
}
