// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>The byte changes and the length a fuzz case keeps.</summary>
/// <param name="Changes">The bytes to replace.</param>
/// <param name="Length">The number of bytes to keep.</param>
internal sealed record JpegXtFuzzDamage(JpegXtFuzzChange[] Changes, int Length)
{
    /// <inheritdoc />
    public override string ToString() => $"{Changes.Length} changes, {Length} bytes";

    /// <summary>Applies the changes and cuts the file.</summary>
    /// <param name="file">The undamaged file.</param>
    /// <returns>The damaged copy.</returns>
    internal byte[] Apply(byte[] file)
    {
        var copy = file.AsSpan(0, Length).ToArray();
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
