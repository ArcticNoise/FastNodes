using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using FastNodes.Core;

namespace FastNodes.Demo
{
    /// <summary>
    /// The one way the scenario names an artifact file. Labels carry presets like "500/5000", and a '/' in a file name is a
    /// directory separator, so every label goes through <see cref="FileName"/>. Windows rules, on every OS, because the files
    /// are written on Windows and the tests run on Linux, where only '/' is invalid.
    /// </summary>
    public static class ArtifactPath
    {
        private const string WindowsInvalid = "<>:\"/\\|?*";

        /// <summary>The label with every character Windows rejects in a file name replaced by '_'. Never empty.</summary>
        public static string FileName(string label)
        {
            var chars = (label ?? "").ToCharArray();
            for (int i = 0; i < chars.Length; i++)
            {
                if (chars[i] < ' ' || WindowsInvalid.Contains(chars[i], StringComparison.Ordinal))
                {
                    chars[i] = '_';
                }
            }
            // Windows drops trailing dots and spaces, which would silently rename the file.
            int end = chars.Length;
            while (end > 0 && (chars[end - 1] == '.' || chars[end - 1] == ' '))
            {
                chars[--end] = '_';
            }
            return chars.Length == 0 ? "_" : new string(chars);
        }

        /// <summary>dir/NN-label.ext with the label sanitized. Creates dir, so a deleted or missing folder cannot fail the write.</summary>
        public static string For(string dir, int index, string label, string extension)
        {
            Directory.CreateDirectory(dir);
            string name = FileName(ScenarioReport.Line($"{index:D2}-{label}{extension}"));
            return Path.Combine(dir, name);
        }
    }
}
