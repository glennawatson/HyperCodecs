// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>A file, the byte changes made to it and the length kept.</summary>
/// <param name="File">The undamaged file.</param>
/// <param name="Changes">The bytes to replace.</param>
/// <param name="Length">The number of bytes to keep.</param>
internal sealed record FuzzDamagedFile(byte[] File, FuzzByteChange[] Changes, int Length)
{
    /// <inheritdoc />
    public override string ToString() => $"{File.Length} byte file, {Changes.Length} changes, {Length} bytes kept";

    /// <summary>Applies the changes and cuts the file.</summary>
    /// <returns>The damaged copy.</returns>
    internal byte[] Apply()
    {
        var copy = File.AsSpan(0, Length).ToArray();
        foreach (var change in Changes)
        {
            if (change.Position < copy.Length)
            {
                copy[change.Position] = change.Value;
            }
        }

        return copy;
    }
}
