// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>The validated range table and assembled length of a scattered JPX codestream.</summary>
/// <param name="entries">The consecutive fragment records in codestream order.</param>
/// <param name="byteCount">The number of bytes to assemble, or zero when no copy is needed.</param>
internal readonly ref struct Jpeg2000FragmentList(ReadOnlySpan<byte> entries, int byteCount)
{
    /// <summary>Gets the consecutive fragment records in codestream order.</summary>
    internal ReadOnlySpan<byte> Entries { get; } = entries;

    /// <summary>Gets the number of bytes to assemble, or zero when no copy is needed.</summary>
    internal int ByteCount { get; } = byteCount;
}
