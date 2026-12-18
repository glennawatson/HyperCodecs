// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images;

/// <summary>The current writable fax line and the reference line that precedes it.</summary>
/// <param name="current">The packed current line.</param>
/// <param name="previous">The packed preceding line, or empty for a white reference.</param>
internal readonly ref struct FaxPdfRows(Span<byte> current, ReadOnlySpan<byte> previous)
{
    /// <summary>Gets the writable line being decoded.</summary>
    internal Span<byte> Current { get; } = current;

    /// <summary>Gets the preceding line used for differential decoding.</summary>
    internal ReadOnlySpan<byte> Previous { get; } = previous;

    /// <summary>Creates a line pair in a contiguous packed raster.</summary>
    /// <param name="pixels">The entire writable packed raster.</param>
    /// <param name="stride">The number of bytes in each line.</param>
    /// <param name="row">The zero-based current line index.</param>
    /// <returns>The current line and a view of the preceding line if available.</returns>
    internal static FaxPdfRows At(Span<byte> pixels, int stride, int row)
    {
        var offset = row * stride;
        var previous = row == 0 ? [] : pixels.Slice(offset - stride, stride);
        return new(pixels.Slice(offset, stride), previous);
    }
}
