// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Scripts;

/// <summary>Finds EventPipe traces for the audit tools.</summary>
internal static class AuditTraceFiles
{
    /// <summary>Returns one trace file or the traces under the selected directory without following nested links.</summary>
    /// <param name="path">The file or directory selected by the caller.</param>
    /// <returns>The full paths to the traces.</returns>
    internal static IEnumerable<string> Enumerate(string path)
    {
        var directory = new DirectoryInfo(path);
        if (!directory.Exists)
        {
            yield return directory.FullName;
            yield break;
        }

        var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = false };

        foreach (var trace in directory.EnumerateFiles("*.nettrace", options))
        {
            yield return trace.FullName;
        }
    }
}
