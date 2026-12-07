// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.IO.Compression;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Compat;

/// <summary>Inflates a Photoshop zlib stream a scanline at a time.</summary>
#if NET11_0_OR_GREATER
internal ref struct PsdZlibReader : IDisposable
#else
internal readonly ref struct PsdZlibReader : IDisposable
#endif
{
#if NET11_0_OR_GREATER
    /// <summary>The inflater shared by all scanlines.</summary>
    private readonly ZLibDecoder _decoder;

    /// <summary>The compressed bytes not yet consumed.</summary>
    private ReadOnlySpan<byte> _remaining;

    /// <summary>Whether the inflater has validated the trailer.</summary>
    private bool _ended;
#else
    /// <summary>The inflater shared by all scanlines.</summary>
    private readonly ZLibStream _decoder;
#endif

    /// <summary>Initializes a new instance of the <see cref="PsdZlibReader"/> struct.</summary>
    /// <param name="source">The complete compressed payload.</param>
    internal PsdZlibReader(ReadOnlyMemory<byte> source)
    {
#if NET11_0_OR_GREATER
        _decoder = new();
        _remaining = source.Span;
#else
        _decoder = new(new StrictZlibInput(source), CompressionMode.Decompress);
#endif
    }

    /// <summary>Fills one complete scanline.</summary>
    /// <param name="destination">The exact scanline space.</param>
    /// <param name="cancellationToken">Cancels inflation.</param>
    /// <exception cref="InvalidDataException">The stream ends before the declared raster size.</exception>
    internal void Read(scoped Span<byte> destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
#if NET11_0_OR_GREATER
        if (_ended || Decode(destination) != destination.Length)
        {
            throw new InvalidDataException("Truncated Photoshop scanline data.");
        }
#else
        while (!destination.IsEmpty)
        {
            var count = _decoder.Read(destination);
            if (count == 0)
            {
                throw new InvalidDataException("Truncated Photoshop scanline data.");
            }

            destination = destination[count..];
            cancellationToken.ThrowIfCancellationRequested();
        }
#endif
    }

    /// <summary>Validates the zlib trailer and rejects excess uncompressed data.</summary>
    /// <param name="cancellationToken">Cancels validation.</param>
    /// <exception cref="InvalidDataException">The stream contains excess raster data.</exception>
    internal void Finish(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Span<byte> extra = stackalloc byte[1];
#if NET11_0_OR_GREATER
        if (!_ended && (Decode(extra) != 0 || !_ended))
#else
        if (_decoder.Read(extra) != 0)
#endif
        {
            throw new InvalidDataException("The Photoshop zlib stream exceeds the declared raster size.");
        }
    }

    /// <summary>Releases the inflater.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Dispose() => _decoder.Dispose();

    /// <inheritdoc />
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    void IDisposable.Dispose() => Dispose();

#if NET11_0_OR_GREATER
    /// <summary>Reads output and advances the compressed input.</summary>
    /// <param name="destination">The requested output space.</param>
    /// <returns>The count of decoded bytes.</returns>
    /// <exception cref="InvalidDataException">The zlib data is invalid or truncated.</exception>
    private int Decode(scoped Span<byte> destination)
    {
        var status = _decoder.Decompress(_remaining, destination, out var consumed, out var written);
        if (status is not (OperationStatus.Done or OperationStatus.DestinationTooSmall))
        {
            throw new InvalidDataException("Invalid or truncated Photoshop zlib data.");
        }

        _remaining = _remaining[consumed..];
        _ended = status == OperationStatus.Done;
        return written;
    }
#endif
}
