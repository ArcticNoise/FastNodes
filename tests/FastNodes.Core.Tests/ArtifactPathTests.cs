using System;
using System.Collections.Generic;
using System.IO;
using FastNodes.Demo;
using Xunit;

namespace FastNodes.Core.Tests;

/// <summary>
/// Run 4 lost every visual-tree dump and zoom grab: labels like "500/5000-after-load" made a '/' in the file name, so the
/// path pointed into a folder that did not exist. These tests keep any label from breaking an artifact path again.
/// </summary>
public class ArtifactPathTests
{
    public static IEnumerable<object[]> WindowsInvalidChars()
    {
        foreach (char c in "<>:\"/\\|?*")
        {
            yield return new object[] { c };
        }
        for (int c = 0; c < 32; c++)
        {
            yield return new object[] { (char)c };
        }
    }

    [Theory]
    [MemberData(nameof(WindowsInvalidChars))]
    public void Every_char_windows_rejects_is_replaced(char bad)
    {
        string name = ArtifactPath.FileName("a" + bad + "b");
        Assert.Equal("a_b", name);
    }

    [Theory]
    [InlineData("500/5000-after-load", "500_5000-after-load")]
    [InlineData("stress-500-overview", "stress-500-overview")]
    [InlineData("ends with dot.", "ends with dot_")]
    [InlineData("ends with space ", "ends with space_")]
    [InlineData("", "_")]
    public void Labels_map_to_one_file_name(string label, string expected)
        => Assert.Equal(expected, ArtifactPath.FileName(label));

    [Fact]
    public void Path_stays_in_its_folder_and_the_file_can_be_written()
    {
        string root = Path.Combine(Path.GetTempPath(), "fastnodes-artifacts-" + Guid.NewGuid().ToString("N"));
        try
        {
            // The folder does not exist yet: For creates it, as a dump into a fresh artifacts folder needs.
            string dir = Path.Combine(root, "visual-tree");
            string label = "500/5000-after-load <>:\"\\|?*\t";
            string file = ArtifactPath.For(dir, 6, label, ".txt");

            Assert.Equal(dir, Path.GetDirectoryName(file));
            Assert.Equal("06-500_5000-after-load _________.txt", Path.GetFileName(file));
            File.WriteAllText(file, "x");
            Assert.True(File.Exists(file));
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    /// <summary>
    /// The structural guard: in the demo, Path.Combine never gets an interpolated or concatenated label. A name built from
    /// data goes through ArtifactPath.For, so the sanitizer cannot be skipped by a new call site.
    /// </summary>
    [Fact]
    public void Demo_builds_artifact_names_only_through_ArtifactPath()
    {
        string demo = Path.Combine(RepoRoot(), "samples", "FastNodes.Demo");
        var bad = new List<string>();
        foreach (string file in Directory.EnumerateFiles(demo, "*.cs", SearchOption.AllDirectories))
        {
            if (file.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            {
                continue;
            }
            string[] lines = File.ReadAllLines(file);
            for (int i = 0; i < lines.Length; i++)
            {
                foreach (string args in CombineArguments(lines[i]))
                {
                    if (args.Contains("$\"", StringComparison.Ordinal) || args.Contains('+', StringComparison.Ordinal))
                    {
                        bad.Add(FormattableString.Invariant($"{Path.GetFileName(file)}:{i + 1}: {lines[i].Trim()}"));
                    }
                }
            }
        }
        Assert.True(bad.Count == 0, "Build artifact names with ArtifactPath.For, not Path.Combine:\n" + string.Join("\n", bad));
    }

    /// <summary>The text between the parentheses of each Path.Combine call on the line, nesting included.</summary>
    private static IEnumerable<string> CombineArguments(string line)
    {
        const string call = "Path.Combine(";
        for (int at = line.IndexOf(call, StringComparison.Ordinal); at >= 0; at = line.IndexOf(call, at + 1, StringComparison.Ordinal))
        {
            int start = at + call.Length, depth = 1, j = start;
            for (; j < line.Length && depth > 0; j++)
            {
                if (line[j] == '(')
                {
                    depth++;
                }
                else if (line[j] == ')')
                {
                    depth--;
                }
            }
            yield return line.Substring(start, Math.Max(0, j - 1 - start));
        }
    }

    private static string RepoRoot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d != null && !File.Exists(Path.Combine(d.FullName, "Directory.Build.props")))
        {
            d = d.Parent;
        }
        return d?.FullName ?? throw new InvalidOperationException("repo root not found");
    }
}
