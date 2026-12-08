// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Images.Tiff;

/// <summary>Writes BigTIFF JPEG with bounded pixel, compressed segment and index storage.</summary>
internal static class BigTiffJpegStream
{
    /// <summary>The number of 64-bit entries patched together in each of the two tables.</summary>
    private const int BatchEntries = 256;

    /// <summary>The byte width of one batch of LONG8 offsets or lengths.</summary>
    private const int BatchBytes = BatchEntries * sizeof(ulong);

    /// <summary>Validates the streams and starts a seekable output operation.</summary>
    /// <param name="pixels">The top-down packed source.</param>
    /// <param name="size">The page dimensions.</param>
    /// <param name="destination">The writable seekable output.</param>
    /// <param name="options">The segment layout and compression settings.</param>
    /// <param name="cancellationToken">Cancels reads, compression and output.</param>
    /// <returns>The pending write.</returns>
    /// <exception cref="ArgumentException">The streams cannot meet the selected arrangement.</exception>
    internal static ValueTask Encode(Stream pixels, ImageSize size, Stream destination, in BigTiffJpegStreamOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pixels);
        ArgumentNullException.ThrowIfNull(destination);
        if (!pixels.CanRead || !destination.CanWrite || !destination.CanSeek || ReferenceEquals(pixels, destination))
        {
            throw new ArgumentException("BigTIFF JPEG requires separate readable input and seekable, writable output streams.");
        }

        cancellationToken.ThrowIfCancellationRequested();
        var geometry = GetGeometry(size, options);
        var randomRead = geometry.Across > 1;
        if (randomRead && !pixels.CanSeek)
        {
            throw new ArgumentException("Writing more than one tile across requires seekable pixel input.", nameof(pixels));
        }

        var packing = options.Sampling.Color == JpegColor.Gray ? JpegEncoderLayout.Gray : JpegEncoderLayout.RedGreenBlueUnused32;
        var rowBytes = (long)size.Width * packing.BytesPerPixel;
        var inputOrigin = randomRead ? pixels.Position : 0;
        ArgumentOutOfRangeException.ThrowIfGreaterThan((ulong)rowBytes * (uint)size.Height, (ulong)(long.MaxValue - inputOrigin), nameof(size));
        var transfer = new Transfer(pixels, destination, inputOrigin, destination.Position, rowBytes, packing);
        return WriteAsync(transfer, new(geometry, options.Sampling), options.Quality, cancellationToken);
    }

    /// <summary>Checks the image dimensions and chooses the stored strip or tile shape.</summary>
    /// <param name="size">The visible image dimensions.</param>
    /// <param name="options">The JPEG quality and optional tile dimensions.</param>
    /// <returns>The verified geometry.</returns>
    private static TiffGeometry GetGeometry(ImageSize size, in BigTiffJpegStreamOptions options)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Width, nameof(size));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Height, nameof(size));
        ArgumentOutOfRangeException.ThrowIfLessThan(options.Quality, 1, "quality");
        ArgumentOutOfRangeException.ThrowIfGreaterThan(options.Quality, JpegEncoderTables.MaximumQuality, "quality");
        if (options.TileSize is { } tileSize)
        {
            return TiffJpegEncoder.TileGeometry(size, tileSize);
        }

        ArgumentOutOfRangeException.ThrowIfGreaterThan(size.Width, (int)ushort.MaxValue, nameof(size));
        return TiffJpegEncoder.StripGeometry(size, options.Sampling);
    }

    /// <summary>Streams one segment at a time and publishes the completed TIFF directory last.</summary>
    /// <param name="transfer">The operation's source and destination positions.</param>
    /// <param name="directory">The prepared BigTIFF layout.</param>
    /// <param name="quality">The requested quality.</param>
    /// <param name="cancellationToken">Cancels reads or writes.</param>
    /// <returns>The pending write.</returns>
    private static async ValueTask WriteAsync(Transfer transfer, BigTiffJpegDirectory directory, int quality, CancellationToken cancellationToken)
    {
        var geometry = directory.Geometry;
        var maximum = (long)Math.Min(geometry.Width, geometry.Size.Width) * Math.Min(geometry.Height, geometry.Size.Height) * transfer.Packing.BytesPerPixel;
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maximum, (long)Array.MaxLength, "tileSize");
        var raw = ArrayPool<byte>.Shared.Rent((int)maximum);
        byte[]? work = null;
        float[]? factors = null;
        try
        {
            work = ArrayPool<byte>.Shared.Rent(BatchBytes + BatchBytes + JpegEncoderTables.QuantisationLength);
            var steps = work.AsMemory(BatchBytes + BatchBytes, JpegEncoderTables.QuantisationLength);
            factors = PrepareTables(directory.Sampling, quality, steps.Span);
            var buffers = new Buffers(raw, work.AsMemory(0, BatchBytes + BatchBytes), factors);
            var firstLength = await WriteSegmentsAsync(transfer, directory, buffers, cancellationToken).ConfigureAwait(false);
            await WriteDirectoryAsync(transfer, directory, buffers, steps, firstLength, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(raw);
            if (work is not null)
            {
                ArrayPool<byte>.Shared.Return(work);
            }

            if (factors is not null)
            {
                ArrayPool<float>.Shared.Return(factors);
            }
        }
    }

    /// <summary>Builds custom quantisers only when the immutable default tables do not apply.</summary>
    /// <param name="sampling">The number of quantisation table pairs.</param>
    /// <param name="quality">The requested quantisation quality.</param>
    /// <param name="steps">The serialized quantisation steps for a custom quality.</param>
    /// <returns>The rented custom factors or null for the defaults.</returns>
    private static float[]? PrepareTables(JpegEncoderSampling sampling, int quality, Span<byte> steps)
    {
        if (quality == JpegEncoderTables.DefaultQuality)
        {
            return null;
        }

        var count = sampling.TablePairs * JpegDiscreteCosineTransformOrder.Coefficients;
        var factors = ArrayPool<float>.Shared.Rent(count);
        JpegEncoderTables.CreateQuantisation(quality, steps[..count], factors.AsSpan(0, count));
        return factors;
    }

    /// <summary>Writes aligned segments and patches each batch of index values without retaining the complete index.</summary>
    /// <param name="transfer">The streams and their initial positions.</param>
    /// <param name="directory">The file-relative layout.</param>
    /// <param name="buffers">The raster, table and compressed bytes for this operation.</param>
    /// <param name="cancellationToken">Cancels reads and writes.</param>
    /// <returns>The last segment length, used only for a one-segment page.</returns>
    private static async ValueTask<ulong> WriteSegmentsAsync(Transfer transfer, BigTiffJpegDirectory directory, Buffers buffers, CancellationToken cancellationToken)
    {
        var destination = transfer.Destination;
        destination.Position = checked(transfer.Origin + directory.FirstPayload);
        var count = directory.Count;
        var across = directory.Geometry.Across;
        ulong length = 0;
        TiffStripBuffer payload = default;
        try
        {
            for (long first = 0; first < count;)
            {
                var batch = (int)Math.Min(count - first, BatchEntries);
                for (var index = 0; index < batch; index++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var segment = first + index;
                    var rectangle = directory.Geometry.Place((int)(segment % across), (int)(segment / across));
                    var rowBytes = rectangle.Width * transfer.Packing.BytesPerPixel;
                    var pixels = buffers.Raw.AsMemory(0, rowBytes * rectangle.Height);
                    await ReadPixelsAsync(transfer, rectangle, rowBytes, pixels, cancellationToken).ConfigureAwait(false);
                    var offset = destination.Position - transfer.Origin;
                    var padding = TiffDeflateRaster.Padding(offset, sizeof(ulong));
                    payload.Pad(padding);
                    WriteCompressed(pixels.Span, rectangle, directory, buffers, transfer.Packing, ref payload, cancellationToken);
                    length = (ulong)(payload.Length - padding);
                    BinaryPrimitives.WriteUInt64LittleEndian(buffers.Work.Span[(index * sizeof(ulong))..], (ulong)(offset + padding));
                    BinaryPrimitives.WriteUInt64LittleEndian(buffers.Work.Span[(BatchBytes + (index * sizeof(ulong)))..], length);
                    await payload.WriteToStreamAsync(destination, cancellationToken).ConfigureAwait(false);
                    payload.Reset();
                }

                if (count != 1)
                {
                    await WriteIndexAsync(transfer, directory, buffers.Work, first, batch, cancellationToken).ConfigureAwait(false);
                }

                first += batch;
            }
        }
        finally
        {
            payload.Dispose();
        }

        return length;
    }

    /// <summary>Reads only the visible bytes for a segment. JPEG extends the tile edges while loading each coded unit.</summary>
    /// <param name="transfer">The pixel stream and raster stride.</param>
    /// <param name="rectangle">The visible part of the segment.</param>
    /// <param name="rowBytes">The packed byte count of each visible row.</param>
    /// <param name="destination">The packed segment buffer.</param>
    /// <param name="cancellationToken">Cancels input reads.</param>
    /// <returns>The pending read.</returns>
    private static async ValueTask ReadPixelsAsync(Transfer transfer, TiffSegmentRectangle rectangle, int rowBytes, Memory<byte> destination, CancellationToken cancellationToken)
    {
        var source = transfer.Pixels;
        if (rowBytes == transfer.RowBytes)
        {
            await source.ReadExactlyAsync(destination, cancellationToken).ConfigureAwait(false);
            return;
        }

        var start = transfer.InputOrigin + (rectangle.Y * transfer.RowBytes) + ((long)rectangle.X * transfer.Packing.BytesPerPixel);
        for (var row = 0; row < rectangle.Height; row++)
        {
            source.Position = start + (row * transfer.RowBytes);
            await source.ReadExactlyAsync(destination.Slice(row * rowBytes, rowBytes), cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Compresses a packed visible segment into a full-height JPEG frame for tiles or a short final strip.</summary>
    /// <param name="pixels">The segment's packed source.</param>
    /// <param name="rectangle">The visible and stored row counts.</param>
    /// <param name="directory">The segment width and sample layout.</param>
    /// <param name="buffers">The compression tables and payload.</param>
    /// <param name="packing">The source byte packing.</param>
    /// <param name="payload">The operation-owned compressed buffer.</param>
    /// <param name="cancellationToken">Cancels JPEG encoding.</param>
    private static void WriteCompressed(
        ReadOnlySpan<byte> pixels,
        TiffSegmentRectangle rectangle,
        in BigTiffJpegDirectory directory,
        in Buffers buffers,
        JpegEncoderLayout packing,
        ref TiffStripBuffer payload,
        CancellationToken cancellationToken)
    {
        var size = new ImageSize(rectangle.Width, rectangle.Height);
        var frame = new JpegEncoderRaster(pixels, size, new(directory.Geometry.Width, rectangle.StoredRows), size.Width * packing.BytesPerPixel, directory.Sampling, packing);
        var factors = buffers.Factors is { } custom ? custom.AsSpan() : JpegEncoderTables.QuantisationFactors;
        TiffJpegEncoder.WriteFrame(frame, factors, JpegEncoderTables.HuffmanCodes, new TiffStripBufferWriter(ref payload), cancellationToken);
    }

    /// <summary>Patches a contiguous set of LONG8 offsets and byte counts, preserving the payload position.</summary>
    /// <param name="transfer">The output and its header origin.</param>
    /// <param name="directory">The table locations.</param>
    /// <param name="work">The two encoded batches.</param>
    /// <param name="first">The index of the first value.</param>
    /// <param name="count">The number of valid values in each batch.</param>
    /// <param name="cancellationToken">Cancels index writes.</param>
    /// <returns>The pending writes.</returns>
    private static async ValueTask WriteIndexAsync(Transfer transfer, BigTiffJpegDirectory directory, Memory<byte> work, long first, int count, CancellationToken cancellationToken)
    {
        var destination = transfer.Destination;
        var end = destination.Position;
        var element = transfer.Origin + (first * sizeof(ulong));
        var bytes = count * sizeof(ulong);
        try
        {
            destination.Position = element + directory.OffsetTable;
            await destination.WriteAsync(work[..bytes], cancellationToken).ConfigureAwait(false);
            destination.Position = element + directory.LengthTable;
            await destination.WriteAsync(work.Slice(BatchBytes, bytes), cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            destination.Position = end;
        }
    }

    /// <summary>Writes the directory, optional references and shared JPEG table datastream.</summary>
    /// <param name="transfer">The output and header location.</param>
    /// <param name="directory">The prepared metadata layout.</param>
    /// <param name="buffers">The metadata scratch and quantisation factors.</param>
    /// <param name="steps">The custom quantisation steps, if used.</param>
    /// <param name="firstLength">The inline length when the page has one segment.</param>
    /// <param name="cancellationToken">Cancels the backfill.</param>
    /// <returns>The pending write.</returns>
    private static async ValueTask WriteDirectoryAsync(
        Transfer transfer,
        BigTiffJpegDirectory directory,
        Buffers buffers,
        ReadOnlyMemory<byte> steps,
        ulong firstLength,
        CancellationToken cancellationToken)
    {
        var destination = transfer.Destination;
        var end = destination.Position;
        var metadata = buffers.Work[..(int)directory.OffsetTable];
        var header = metadata.Span[..directory.JpegTablesOffset];
        directory.Write(header, firstLength);
        var tables = metadata.Span[directory.JpegTablesOffset..];
        var values = buffers.Factors is null ? JpegEncoderTables.QuantisationSteps : steps.Span;
        JpegEncoderMarkers.WriteSharedTables(values, directory.Sampling.TablePairs, tables[..directory.JpegTablesLength]);
        tables[directory.JpegTablesLength..].Clear();
        destination.Position = transfer.Origin;
        try
        {
            await destination.WriteAsync(metadata, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            destination.Position = end;
        }
    }

    /// <summary>The input and output stream positions and pixel shape.</summary>
    /// <param name="Pixels">The readable pixel stream.</param>
    /// <param name="Destination">The seekable output.</param>
    /// <param name="InputOrigin">The pixel data start, when it is seekable.</param>
    /// <param name="Origin">The absolute TIFF header position.</param>
    /// <param name="RowBytes">The source byte stride, potentially larger than an array.</param>
    /// <param name="Packing">The source JPEG layout.</param>
    private readonly record struct Transfer(Stream Pixels, Stream Destination, long InputOrigin, long Origin, long RowBytes, JpegEncoderLayout Packing);

    /// <summary>Reusable storage for a streamed page.</summary>
    /// <param name="Raw">The packed visible input for one segment.</param>
    /// <param name="Work">The bounded index and directory storage.</param>
    /// <param name="Factors">The custom quantisation factors, or null for the defaults.</param>
    private readonly record struct Buffers(byte[] Raw, Memory<byte> Work, float[]? Factors);
}
