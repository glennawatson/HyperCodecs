// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace HyperCodecs.Images;

/// <summary>The checked source and destination of a draw, sliced into runs of pixels.</summary>
internal readonly ref struct ImageDrawBuffers
{
    /// <summary>The source bytes.</summary>
    private readonly ReadOnlySpan<byte> _source;

    /// <summary>The source layout.</summary>
    private readonly ImageBufferLayout _sourceLayout;

    /// <summary>The destination bytes.</summary>
    private readonly Span<byte> _destination;

    /// <summary>The destination layout.</summary>
    private readonly ImageBufferLayout _destinationLayout;

    /// <summary>Initializes a new instance of the <see cref="ImageDrawBuffers"/> struct.</summary>
    /// <param name="source">The source bytes.</param>
    /// <param name="sourceLayout">The checked source layout.</param>
    /// <param name="destination">The destination bytes.</param>
    /// <param name="destinationLayout">The checked destination layout.</param>
    internal ImageDrawBuffers(ReadOnlySpan<byte> source, ImageBufferLayout sourceLayout, Span<byte> destination, ImageBufferLayout destinationLayout)
    {
        _source = source;
        _sourceLayout = sourceLayout;
        _destination = destination;
        _destinationLayout = destinationLayout;
    }

    /// <summary>Gets a run of source pixels.</summary>
    /// <param name="x">The first column.</param>
    /// <param name="y">The row.</param>
    /// <param name="width">The number of pixels.</param>
    /// <returns>The pixels.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ReadOnlySpan<uint> SourceRow(int x, int y, int width) =>
        MemoryMarshal.Cast<byte, uint>(_source.Slice(_sourceLayout.Offset(x, y), width * ImageSize.PixelBytes));

    /// <summary>Gets a run of destination pixels.</summary>
    /// <param name="x">The first column.</param>
    /// <param name="y">The row.</param>
    /// <param name="width">The number of pixels.</param>
    /// <returns>The pixels.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Span<uint> DestinationRow(int x, int y, int width) =>
        MemoryMarshal.Cast<byte, uint>(_destination.Slice(_destinationLayout.Offset(x, y), width * ImageSize.PixelBytes));
}
