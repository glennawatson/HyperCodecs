// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Images.Tiff;

/// <summary>Retains the first segment's process and optional padded tile storage for one decode.</summary>
internal record struct TiffJpegPixelsSegmentState : IDisposable
{
    /// <summary>The first segment's JPEG process.</summary>
    private JpegMarker? _process;

    /// <summary>A padded tile reused for the fixed frame dimensions in the grid.</summary>
    private byte[]? _tile;

    /// <summary>Returns the rented tile when the page is finished.</summary>
    public void Dispose()
    {
        if (_tile is not { } tile)
        {
            return;
        }

        _tile = null;
        ArrayPool<byte>.Shared.Return(tile);
    }

    /// <summary>Requires the JPEG compression process to be consistent across segments (TTN2).</summary>
    /// <param name="process">The current segment's SOF marker.</param>
    /// <exception cref="InvalidDataException">The process does not match the first segment.</exception>
    internal void CheckProcess(JpegMarker process)
    {
        if (_process is { } first && first != process)
        {
            throw new InvalidDataException("TIFF JPEG segments must use the same coding process.");
        }

        _process = process;
    }

    /// <summary>Rents or reuses the page's decoded tile buffer.</summary>
    /// <param name="bytes">The fixed number of red-green-blue-alpha bytes per tile.</param>
    /// <returns>The exact writable tile.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Span<byte> Tile(int bytes) => (_tile ??= ArrayPool<byte>.Shared.Rent(bytes)).AsSpan(0, bytes);
}
