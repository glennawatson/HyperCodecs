// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Bmp;

/// <summary>One bounded BMP run with coordinates in top-down display order.</summary>
/// <param name="column">The output column of the first index.</param>
/// <param name="row">The output scanline.</param>
/// <param name="count">The number of indices.</param>
/// <param name="pattern">The encoded index or pair of alternating indices.</param>
/// <param name="literal">The unpadded absolute-mode bytes, or empty for an encoded run.</param>
internal readonly ref struct BmpRunLengthRun(int column, int row, int count, byte pattern, ReadOnlySpan<byte> literal)
{
    /// <summary>Gets the output column of the first index.</summary>
    internal int Column { get; } = column;

    /// <summary>Gets the output scanline.</summary>
    internal int Row { get; } = row;

    /// <summary>Gets the number of indices.</summary>
    internal int Count { get; } = count;

    /// <summary>Gets the encoded index or pair of alternating indices.</summary>
    internal byte Pattern { get; } = pattern;

    /// <summary>Gets the unpadded absolute-mode bytes, or an empty span for an encoded run.</summary>
    internal ReadOnlySpan<byte> Literal { get; } = literal;
}
