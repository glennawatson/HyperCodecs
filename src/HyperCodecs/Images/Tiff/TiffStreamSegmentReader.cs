// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Compat;

namespace HyperCodecs.Images.Tiff;

/// <summary>Reads encoded strips or tiles without consuming any unrelated bytes in the stream.</summary>
/// <param name="Field">Scratch for one out-of-line directory value.</param>
/// <param name="Zlib">The operation's reusable inflater.</param>
internal readonly record struct TiffStreamSegmentReader(Memory<byte> Field, BoundedZlibSession Zlib)
{
    /// <summary>Reads one plane or chunky segment into an exact-size unpacked buffer.</summary>
    /// <param name="reader">Reusable segment read state.</param>
    /// <param name="directory">The seekable file and its directory.</param>
    /// <param name="grid">The strip or tile tables.</param>
    /// <param name="index">The index in plane order.</param>
    /// <param name="format">The compression and segment geometry.</param>
    /// <param name="samples">The unpacked pixel data.</param>
    /// <param name="cancellationToken">Cancels the read and decompression.</param>
    /// <returns>The pending segment read.</returns>
    /// <exception cref="InvalidDataException">The uncompressed segment is too short.</exception>
    internal static async ValueTask ReadAsync(
        TiffStreamSegmentReader reader,
        TiffStreamDirectory directory,
        TiffStreamSegmentGrid grid,
        int index,
        TiffSegmentFormat format,
        Memory<byte> samples,
        CancellationToken cancellationToken)
    {
        var offset = await directory.ReadElementAsync(grid.Offsets, index, reader.Field, cancellationToken).ConfigureAwait(false);
        var length = await directory.ReadElementAsync(grid.Lengths, index, reader.Field, cancellationToken).ConfigureAwait(false);
        var source = directory.Source;
        source.CheckRange(offset, length);
        if (format.Compression == TiffCompression.Uncompressed)
        {
            if (length < (ulong)samples.Length)
            {
                throw new InvalidDataException("The uncompressed TIFF segment is truncated.");
            }

            await source.ReadAsync(offset, samples, cancellationToken).ConfigureAwait(false);
            if (format.LeastSignificantBitFirst)
            {
                TiffCompression.ReverseByteBits(samples.Span, cancellationToken);
            }

            return;
        }

        await ExpandAsync(reader, source, new(offset, length), format, samples, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Reads a coded segment into temporary storage and expands it.</summary>
    /// <param name="reader">The reusable inflater.</param>
    /// <param name="source">The file-relative input.</param>
    /// <param name="range">The checked position and encoded size.</param>
    /// <param name="format">The compression and fill order.</param>
    /// <param name="samples">The exact unpacked segment size.</param>
    /// <param name="cancellationToken">Cancels file reads and decompression.</param>
    /// <returns>The pending expansion.</returns>
    /// <exception cref="InvalidDataException">The encoded segment cannot fit in a managed buffer.</exception>
    private static async ValueTask ExpandAsync(
        TiffStreamSegmentReader reader,
        TiffStreamSource source,
        SegmentRange range,
        TiffSegmentFormat format,
        Memory<byte> samples,
        CancellationToken cancellationToken)
    {
        if (range.Length == 0 || range.Length > (ulong)Array.MaxLength)
        {
            throw new InvalidDataException("Invalid TIFF compressed segment length.");
        }

        var length = (int)range.Length;
        var rented = ArrayPool<byte>.Shared.Rent(length);
        try
        {
            var encoded = rented.AsMemory(0, length);
            await source.ReadAsync(range.Offset, encoded, cancellationToken).ConfigureAwait(false);
            TiffCompression.Decode(encoded.Span, samples.Span, format, reader.Zlib, cancellationToken);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rented);
        }
    }

    /// <summary>The encoded extent of one segment.</summary>
    /// <param name="Offset">The file-relative location.</param>
    /// <param name="Length">The byte count.</param>
    private readonly record struct SegmentRange(ulong Offset, ulong Length);
}
