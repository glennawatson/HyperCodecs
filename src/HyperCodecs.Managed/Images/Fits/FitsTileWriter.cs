// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using HyperCodecs.Compat;

namespace HyperCodecs.Images.Fits;

/// <summary>Writes independently compressed FITS tiles with a variable-length binary table.</summary>
internal static class FitsTileWriter
{
    /// <summary>The target raw tile size, bounding scratch memory except for a single wider row.</summary>
    private const int TargetTileBytes = 32_768;

    /// <summary>The first scale field following the primary and fallback descriptors.</summary>
    private const int ScaleOffset = FitsTileColumn.ShortWidth + FitsTileColumn.ShortWidth;

    /// <summary>Encodes a nonempty array as a tiled extension, optionally preceded by an empty primary.</summary>
    /// <typeparam name="T">The exact managed sample type.</typeparam>
    /// <param name="samples">The entire array in FITS storage order.</param>
    /// <param name="axes">The array dimensions with the first axis varying fastest.</param>
    /// <param name="scaling">The original calibration of the image.</param>
    /// <param name="options">The tile codec, primary header data unit flag, and codec options.</param>
    /// <param name="destination">The output buffer writer.</param>
    /// <param name="token">Cancels compression and writing.</param>
    /// <exception cref="ArgumentException">The selected codec does not support the input sample type.</exception>
    internal static void Write<T>(
        ReadOnlySpan<T> samples,
        ReadOnlySpan<int> axes,
        in FitsScaling scaling,
        in FitsTileWriteOptions options,
        IBufferWriter<byte> destination,
        CancellationToken token)
        where T : unmanaged
    {
        token.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentOutOfRangeException.ThrowIfZero(samples.Length, nameof(samples));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(axes.Length, FitsFraming.MaximumTileAxes, nameof(axes));
        FitsImageWriter.ValidateShape(axes, samples.Length);
        var compression = options.Compression;
        ArgumentOutOfRangeException.ThrowIfLessThan((uint)compression, (uint)FitsTileCompression.Gzip);
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)compression, (uint)FitsTileCompression.HCompress);
        ArgumentOutOfRangeException.ThrowIfNegative(options.HCompressScale);
        var type = FitsSampleStorage.Of<T>();
        ValidateCodec(compression, type, options.Quantization);
        FitsImageWriter.ValidateCalibration(type, scaling);
        var sampleBytes = FitsSampleStorage.Width(type);
        var bytes = MemoryMarshal.AsBytes(samples);
        const int PlaneAxes = 2;
        var height = axes.Length < PlaneAxes ? 1 : axes[1];
        var tileHeight = SelectTileHeight(axes[0], height, sampleBytes, compression);
        var planes = samples.Length / (axes[0] * height);
        var rows = FitsTileGrid.Count(height, tileHeight) * planes;
        WriteTable(bytes, axes, destination, options.WithPrimary, new(type, scaling, compression, rows, 0, tileHeight, options.HCompressScale, options.Quantization), new(height, sampleBytes), token);
    }

    /// <summary>Validates the logical sample representation before writing the headers.</summary>
    /// <param name="compression">The selected codec.</param>
    /// <param name="type">The exact logical FITS type.</param>
    /// <param name="quantization">The optional floating-point settings.</param>
    /// <exception cref="ArgumentException">The codec does not support the given sample type.</exception>
    private static void ValidateCodec(FitsTileCompression compression, FitsSampleType type, FitsQuantizedEncodingOptions? quantization)
    {
        if (quantization is { } options)
        {
            ValidateQuantization(compression, type, options);
            return;
        }

        if (compression == FitsTileCompression.Rice && !FitsRiceFormat.Supports(type))
        {
            throw new ArgumentException("FITS Rice requires 8-, 16-, or 32-bit integer samples.", nameof(compression));
        }

        if (compression == FitsTileCompression.Plio && !FitsPlioFormat.Supports(type))
        {
            throw new ArgumentException("FITS PLIO requires nonnegative integer mask samples.", nameof(compression));
        }

        if (compression == FitsTileCompression.HCompress && !FitsHCompressHeader.Supports(type))
        {
            throw new ArgumentException("FITS HCOMPRESS requires 8-, 16-, or 32-bit integer samples.", nameof(compression));
        }
    }

    /// <summary>Checks the floating-point input and the requested grid.</summary>
    /// <param name="compression">The encoder for the signed integers.</param>
    /// <param name="type">The floating-point sample representation.</param>
    /// <param name="options">The quantization step and dither configuration.</param>
    /// <exception cref="ArgumentException">The codec or the sample type cannot carry the quantized grid.</exception>
    private static void ValidateQuantization(FitsTileCompression compression, FitsSampleType type, FitsQuantizedEncodingOptions options)
    {
        if (type is not (FitsSampleType.Single or FitsSampleType.Double) || compression == FitsTileCompression.Plio)
        {
            throw new ArgumentException("FITS floating-point quantization requires float or double samples and a signed-integer codec.");
        }

        ArgumentOutOfRangeException.ThrowIfNotEqual(double.IsFinite(options.Step), true, nameof(options));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.Step, nameof(options));
        ArgumentOutOfRangeException.ThrowIfNegative(options.DitherSeed, nameof(options));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(options.DitherSeed, FitsDither.Length, nameof(options));
        if (options.PreserveZero)
        {
            ArgumentOutOfRangeException.ThrowIfZero(options.DitherSeed, nameof(options));
        }
    }

    /// <summary>Chooses a full-width tile height with no undersized HCOMPRESS edge tile.</summary>
    /// <param name="width">The full image width.</param>
    /// <param name="height">The full image height.</param>
    /// <param name="sampleBytes">The number of bytes per sample.</param>
    /// <param name="compression">The selected compression.</param>
    /// <returns>The height of a full tile.</returns>
    private static int SelectTileHeight(int width, int height, int sampleBytes, FitsTileCompression compression)
    {
        var tileHeight = Math.Clamp(TargetTileBytes / (width * sampleBytes), 1, height);
        if (compression != FitsTileCompression.HCompress)
        {
            return tileHeight;
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(width, FitsHCompressHeader.MinimumSide);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, FitsHCompressHeader.MinimumSide);
        tileHeight = Math.Max(FitsHCompressHeader.MinimumSide, tileHeight);
        while (height % tileHeight is > 0 and < FitsHCompressHeader.MinimumSide)
        {
            tileHeight++;
        }

        return tileHeight;
    }

    /// <summary>Builds the compressed heap before writing PCOUNT and the descriptors.</summary>
    /// <param name="samples">The entire array in native byte order.</param>
    /// <param name="axes">The original image dimensions.</param>
    /// <param name="destination">The output buffer writer.</param>
    /// <param name="withPrimary">Whether to write an empty primary header data unit first.</param>
    /// <param name="image">The logical metadata and table shape.</param>
    /// <param name="plane">The height and sample width of an image plane.</param>
    /// <param name="token">Cancels processing.</param>
    private static void WriteTable(
        ReadOnlySpan<byte> samples,
        ReadOnlySpan<int> axes,
        IBufferWriter<byte> destination,
        bool withPrimary,
        in FitsTileWriteInformation image,
        PlaneFormat plane,
        CancellationToken token)
    {
        var pool = ArrayPool<byte>.Shared;
        byte[]? heap = null;
        byte[]? scratch = null;
        var rowBytes = axes[0] * plane.SampleBytes;
        var tileBytes = rowBytes * image.TileHeight;
        var tableBytes = FitsTileHeader.BoundedLength(image.Rows, image.RowBytes);
        var table = pool.Rent(tableBytes);
        var buffers = default(TileBuffers);
        try
        {
            var quantizedBytes = image.Quantization.HasValue ? tileBytes / plane.SampleBytes * sizeof(int) : 0;
            var gzip = image.Quantization.HasValue || image.Compression is FitsTileCompression.Gzip or FitsTileCompression.ShuffledGzip;
            var scratchBytes = gzip ? Math.Max(quantizedBytes, tileBytes) : 0;
            scratch = gzip ? pool.Rent(checked(scratchBytes + quantizedBytes)) : null;
            var layout = new TileEncoding(rowBytes, tileBytes, plane, image.Compression, image.HCompressScale, image.Quantization);
            buffers = new(scratch.AsSpan(0, scratchBytes), MemoryMarshal.Cast<byte, int>(scratch.AsSpan(scratchBytes, quantizedBytes)));
            var used = CompressRows(samples, table.AsSpan(0, tableBytes), ref buffers, ref heap, layout, token);
            var dataBytes = checked(used + tableBytes);
            if (withPrimary)
            {
                FitsHeaderWriter.Write(destination, [], FitsSampleType.UnsignedByte, FitsScaling.Identity, false, token);
            }

            FitsHeaderWriter.WriteTiled(destination, axes, image with { HeapBytes = used }, token);
            ImageBufferWrites.Write(table.AsSpan(0, tableBytes), destination, FitsSampleStorage.BatchBytes, token);
            ImageBufferWrites.Write(heap.AsSpan(0, used), destination, FitsSampleStorage.BatchBytes, token);
            FitsImageWriter.WritePadding(destination, dataBytes, token);
        }
        finally
        {
            buffers.Dispose();
            pool.Return(table);
            if (scratch is not null)
            {
                pool.Return(scratch);
            }

            if (heap is not null)
            {
                pool.Return(heap);
            }
        }
    }

    /// <summary>Compresses each tile without spanning image planes and writes its FITS P descriptor.</summary>
    /// <param name="samples">The native sample bytes.</param>
    /// <param name="table">The complete table of descriptors.</param>
    /// <param name="scratch">The uncompressed byte buffer for one tile.</param>
    /// <param name="heap">The reusable heap array, grown only as required.</param>
    /// <param name="layout">The compressor and tile sample layout.</param>
    /// <param name="token">Cancels between rows.</param>
    /// <returns>The number of occupied heap bytes.</returns>
    private static int CompressRows(
        ReadOnlySpan<byte> samples,
        Span<byte> table,
        scoped ref TileBuffers scratch,
        ref byte[]? heap,
        in TileEncoding layout,
        CancellationToken token)
    {
        var encodedBytes = layout.TileBytes / layout.Plane.SampleBytes * layout.StoredWidth;
        var limit = layout.Compression switch
        {
            FitsTileCompression.Plio or FitsTileCompression.HCompress => 0,
            FitsTileCompression.Rice => FitsRiceEncoder.Bound(encodedBytes, layout.StoredWidth),
            _ => GzipCapacity(encodedBytes),
        };
        var elementBytes = layout.Compression == FitsTileCompression.Plio ? sizeof(short) : 1;
        var quantized = layout.Quantization.HasValue;
        var tableRowBytes = quantized ? FitsTileWriteInformation.QuantizedRowBytes : FitsTileColumn.ShortWidth;
        var used = 0;
        var row = 0;
        var planeBytes = layout.RowBytes * layout.Plane.Height;
        var remaining = planeBytes;
        while (!samples.IsEmpty)
        {
            token.ThrowIfCancellationRequested();
            var tileBytes = Math.Min(layout.TileBytes, remaining);
            var native = samples[..tileBytes];
            var count = quantized
                ? CompressQuantizedRow(native, table[..tableRowBytes], ref scratch, ref heap, new(used, limit, row), layout, token)
                : CompressTile(native, ref scratch, ref heap, used, limit, layout, token);
            if (!quantized)
            {
                WriteDescriptor(table, count / elementBytes, used);
            }

            table = table[tableRowBytes..];
            used += count;
            row++;
            samples = samples[tileBytes..];
            remaining -= tileBytes;
            remaining = remaining == 0 ? planeBytes : remaining;
        }

        return used;
    }

    /// <summary>Writes a quantized primary descriptor or a lossless fallback descriptor and the grid coordinates.</summary>
    /// <param name="native">The original tile in native byte order.</param>
    /// <param name="record">The row of the binary table.</param>
    /// <param name="scratch">The reusable integer and gzip buffers.</param>
    /// <param name="heap">The pooled heap.</param>
    /// <param name="position">The heap offset, allocation bound and table row index.</param>
    /// <param name="layout">The primary codec and quantization settings.</param>
    /// <param name="token">Cancels processing the tile.</param>
    /// <returns>The number of bytes appended to the heap.</returns>
    private static int CompressQuantizedRow(
        ReadOnlySpan<byte> native,
        Span<byte> record,
        scoped ref TileBuffers scratch,
        ref byte[]? heap,
        TilePosition position,
        in TileEncoding layout,
        CancellationToken token)
    {
        record.Clear();
        var options = layout.Quantization.GetValueOrDefault();
        var integers = scratch.Integers[..(native.Length / layout.Plane.SampleBytes)];
        if (FitsQuantizedTileEncoder.TryEncode(native, integers, layout.Plane.SampleBytes, options, position.Row, token, out var zero))
        {
            var used = CompressTile(MemoryMarshal.AsBytes(integers), ref scratch, ref heap, position.Offset, position.Limit, layout, token);
            WriteDescriptor(record, used, position.Offset);
            BinaryPrimitives.WriteDoubleBigEndian(record[ScaleOffset..], options.Step);
            BinaryPrimitives.WriteDoubleBigEndian(record[(ScaleOffset + sizeof(double))..], zero);
            return used;
        }

        var capacity = GzipCapacity(native.Length);
        heap = FitsTileHeap.EnsureCapacity(heap, position.Offset, capacity);
        var fallback = CompressGzip(native, ref scratch, heap, position.Offset, capacity, layout with { Compression = FitsTileCompression.Gzip, Quantization = null });
        WriteDescriptor(record[FitsTileColumn.ShortWidth..], fallback, position.Offset);
        return fallback;
    }

    /// <summary>Writes a FITS P descriptor.</summary>
    /// <param name="row">The row at the descriptor offset.</param>
    /// <param name="count">The number of stored elements.</param>
    /// <param name="offset">The byte offset in the heap.</param>
    private static void WriteDescriptor(Span<byte> row, int count, int offset)
    {
        BinaryPrimitives.WriteInt32BigEndian(row, count);
        BinaryPrimitives.WriteInt32BigEndian(row[sizeof(int)..], offset);
    }

    /// <summary>Bounds the space needed by one gzip member.</summary>
    /// <param name="bytes">The exact uncompressed size.</param>
    /// <returns>The heap capacity to reserve.</returns>
    private static int GzipCapacity(int bytes)
    {
        const int ExpansionDivisor = 16;
        const int HeaderAllowance = 128;
        return checked(bytes + (bytes / ExpansionDivisor) + HeaderAllowance);
    }

    /// <summary>Appends the primary payload for one tile to the pooled heap.</summary>
    /// <param name="native">The native sample bytes.</param>
    /// <param name="scratch">The byte-order conversion buffer for gzip.</param>
    /// <param name="heap">The pooled heap.</param>
    /// <param name="used">The next free heap offset.</param>
    /// <param name="limit">The worst-case size for gzip and Rice.</param>
    /// <param name="layout">The compressor and sample layout.</param>
    /// <param name="token">Cancels compression.</param>
    /// <returns>The actual compressed size in bytes.</returns>
    private static int CompressTile(ReadOnlySpan<byte> native, scoped ref TileBuffers scratch, ref byte[]? heap, int used, int limit, in TileEncoding layout, CancellationToken token)
    {
        if (layout.Compression == FitsTileCompression.Plio)
        {
            return FitsPlioEncoder.Encode(native, layout.Plane.SampleBytes, ref heap, used, token);
        }

        if (layout.Compression == FitsTileCompression.HCompress)
        {
            var width = layout.RowBytes / layout.Plane.SampleBytes;
            var size = new ImageSize(width, native.Length / layout.StoredWidth / width);
            return FitsHCompressTile.Encode(native, size, layout.StoredWidth, layout.HCompressScale, ref heap, used, token);
        }

        heap = FitsTileHeap.EnsureCapacity(heap, used, limit);
        return layout.Compression == FitsTileCompression.Rice
            ? FitsRiceEncoder.Encode(native, heap.AsSpan(used, limit), layout.StoredWidth, token)
            : CompressGzip(native, ref scratch, heap, used, limit, layout);
    }

    /// <summary>Converts native samples to FITS byte order and compresses the gzip member.</summary>
    /// <param name="native">The exact tile's sample bits.</param>
    /// <param name="scratch">The uncompressed gzip input workspace and compressor.</param>
    /// <param name="heap">The reusable compressed heap array.</param>
    /// <param name="offset">The first byte of the tile's output.</param>
    /// <param name="capacity">The byte capacity for the tile's output.</param>
    /// <param name="layout">The compressor and sample layout.</param>
    /// <returns>The number of compressed bytes.</returns>
    private static int CompressGzip(ReadOnlySpan<byte> native, scoped ref TileBuffers scratch, byte[] heap, int offset, int capacity, in TileEncoding layout)
    {
        var tile = scratch.Gzip[..native.Length];
        var width = layout.StoredWidth;
        if (layout.Compression == FitsTileCompression.ShuffledGzip && width > 1)
        {
            FitsByteShuffle.ShuffleNative(native, tile, native.Length / width, width);
        }
        else
        {
            FitsSampleStorage.Copy(native, tile, width);
        }

        return scratch.CompressGzip(tile, heap, offset, capacity);
    }

    /// <summary>The byte layout and compressor for one encoding operation.</summary>
    /// <param name="RowBytes">The stored bytes in one row.</param>
    /// <param name="TileBytes">The maximum stored bytes in one tile.</param>
    /// <param name="Plane">The height and sample layout of a plane.</param>
    /// <param name="Compression">The selected lossless tile codec.</param>
    /// <param name="HCompressScale">The absolute coefficient quantization step.</param>
    /// <param name="Quantization">The optional floating-point quantizer.</param>
    private readonly record struct TileEncoding(
        int RowBytes,
        int TileBytes,
        PlaneFormat Plane,
        FitsTileCompression Compression,
        int HCompressScale,
        FitsQuantizedEncodingOptions? Quantization)
    {
        /// <summary>Gets the sample width given to the primary compressor.</summary>
        internal int StoredWidth => Quantization.HasValue ? sizeof(int) : Plane.SampleBytes;
    }

    /// <summary>The current heap allocation and tile row.</summary>
    /// <param name="Offset">The used heap bytes.</param>
    /// <param name="Limit">The primary codec's worst-case size.</param>
    /// <param name="Row">The zero-based table row.</param>
    private readonly record struct TilePosition(int Offset, int Limit, int Row);

    /// <summary>The reused conversion buffers for one encoding operation.</summary>
    /// <param name="gzip">The native-to-storage byte-order buffer.</param>
    /// <param name="integers">The quantized integer words.</param>
    private ref struct TileBuffers(Span<byte> gzip, Span<int> integers) : IDisposable
    {
        /// <summary>Gets the gzip input scratch.</summary>
        internal readonly Span<byte> Gzip { get; } = gzip;

        /// <summary>Gets the quantized words.</summary>
        internal readonly Span<int> Integers { get; } = integers;

        /// <summary>Gets or sets the operation-owned gzip compressor after its first use.</summary>
        private GzipTileEncoder? Encoder { get; set; }

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly void Dispose() => Encoder?.Dispose();

        /// <summary>Compresses one tile, acquiring the gzip encoder only when needed.</summary>
        /// <param name="tile">The tile in FITS byte order.</param>
        /// <param name="heap">The output heap.</param>
        /// <param name="offset">The first byte for this tile.</param>
        /// <param name="capacity">The reserved output capacity.</param>
        /// <returns>The size of the compressed member.</returns>
        internal int CompressGzip(scoped ReadOnlySpan<byte> tile, byte[] heap, int offset, int capacity)
        {
            Encoder ??= GzipTileEncoder.Open();
            return GzipTileEncoder.Encode(Encoder.GetValueOrDefault(), tile, heap, offset, capacity);
        }
    }

    /// <summary>The native byte layout of one stored plane.</summary>
    /// <param name="Height">The number of rows in the plane.</param>
    /// <param name="SampleBytes">The byte width of one sample.</param>
    private readonly record struct PlaneFormat(int Height, int SampleBytes);
}
