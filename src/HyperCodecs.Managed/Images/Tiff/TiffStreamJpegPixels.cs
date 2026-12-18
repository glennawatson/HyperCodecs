// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Images.Tiff;

/// <summary>Decodes JPEG-in-TIFF using one encoded segment at a time.</summary>
internal static class TiffStreamJpegPixels
{
    /// <summary>Loads the optional shared JPEG tables and decodes the page.</summary>
    /// <param name="directory">The seekable file and its first directory.</param>
    /// <param name="size">The visible page size.</param>
    /// <param name="output">The caller's red-green-blue-alpha buffer for the visible page.</param>
    /// <param name="cancellationToken">Cancels reads and pixel decoding.</param>
    /// <returns>The pending decode.</returns>
    internal static async ValueTask DecodeAsync(TiffStreamDirectory directory, ImageSize size, Memory<byte> output, CancellationToken cancellationToken)
    {
        var layout = await TiffStreamJpegLayout.ReadAsync(directory, size, cancellationToken).ConfigureAwait(false);
        var field = directory.FindField(TiffStreamTag.JpegTables);
        byte[]? tables = null;
        try
        {
            ReadOnlyMemory<byte> shared = default;
            if (field is { } value)
            {
                var length = GetTablesLength(directory, value);
                if (length <= directory.Header.OffsetSize)
                {
                    shared = directory.Entries.Slice(value.InlineOffset, length);
                }
                else
                {
                    var buffer = (tables = ArrayPool<byte>.Shared.Rent(length)).AsMemory(0, length);
                    await directory.Source.ReadAsync(value.Entry.ValueOrOffset, buffer, cancellationToken).ConfigureAwait(false);
                    shared = buffer;
                }
            }

            await DecodeSegmentsAsync(directory, layout, shared, output, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            Return(tables);
        }
    }

    /// <summary>Reads only declared strip or tile ranges and decodes them in row order.</summary>
    /// <param name="directory">The checked TIFF directory and source.</param>
    /// <param name="layout">The JPEG page layout.</param>
    /// <param name="tables">The optional shared JPEG tables.</param>
    /// <param name="output">The caller's red-green-blue-alpha page.</param>
    /// <param name="cancellationToken">Cancels reads or decoding.</param>
    /// <returns>The pending decode.</returns>
    private static async ValueTask DecodeSegmentsAsync(
        TiffStreamDirectory directory,
        TiffStreamJpegLayout layout,
        ReadOnlyMemory<byte> tables,
        Memory<byte> output,
        CancellationToken cancellationToken)
    {
        var grid = layout.Grid;
        var scratch = directory.Scratch;
        var source = directory.Source;
        byte[]? encoded = null;
        TiffJpegPixelsSegmentState state = default;
        try
        {
            for (var segment = 0; segment < grid.Count; segment++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var offset = await directory.ReadElementAsync(grid.Offsets, segment, scratch, cancellationToken).ConfigureAwait(false);
                var length = await directory.ReadElementAsync(grid.Lengths, segment, scratch, cancellationToken).ConfigureAwait(false);
                source.CheckRange(offset, length);
                var bytes = GetEncodedBuffer(ref encoded, length);
                await source.ReadAsync(offset, bytes, cancellationToken).ConfigureAwait(false);
                TiffJpegPixels.DecodeSegment(bytes.Span, layout.Geometry, new(layout.Color, layout.Sampling, tables.Span), segment, output.Span, ref state, cancellationToken);
            }
        }
        finally
        {
            state.Dispose();
            Return(encoded);
        }
    }

    /// <summary>Validates the optional shared table field before renting storage for its bytes.</summary>
    /// <param name="directory">The TIFF directory and file bounds.</param>
    /// <param name="field">The JPEG table field.</param>
    /// <returns>The validated length of the field.</returns>
    /// <exception cref="InvalidDataException">The optional field has an invalid type or length.</exception>
    private static int GetTablesLength(in TiffStreamDirectory directory, in TiffStreamField field)
    {
        var entry = field.Entry;
        var length = entry.Count;
        if (entry.FieldType != TiffFieldType.Undefined || length == 0 || length > (ulong)Array.MaxLength)
        {
            throw new InvalidDataException("Invalid TIFF JPEGTables length or type.");
        }

        if (length > (ulong)directory.Header.OffsetSize)
        {
            directory.Source.CheckRange(entry.ValueOrOffset, length);
        }

        return (int)length;
    }

    /// <summary>Reuses compressed storage after the preceding segment has been fully decoded.</summary>
    /// <param name="rented">The operation's current rental.</param>
    /// <param name="length">The checked length of the next encoded segment.</param>
    /// <returns>The exact encoded segment buffer.</returns>
    /// <exception cref="InvalidDataException">The segment is empty or too large for the buffer.</exception>
    private static Memory<byte> GetEncodedBuffer(ref byte[]? rented, ulong length)
    {
        if (length == 0 || length > (ulong)Array.MaxLength)
        {
            throw new InvalidDataException("Invalid TIFF JPEG segment length.");
        }

        var count = (int)length;
        if (rented is null || rented.Length < count)
        {
            var previous = rented;
            rented = null;
            Return(previous);
            rented = ArrayPool<byte>.Shared.Rent(count);
        }

        return rented.AsMemory(0, count);
    }

    /// <summary>Returns a buffer if this operation rented it.</summary>
    /// <param name="rented">The pooled buffer or null.</param>
    private static void Return(byte[]? rented)
    {
        if (rented is not null)
        {
            ArrayPool<byte>.Shared.Return(rented);
        }
    }
}
