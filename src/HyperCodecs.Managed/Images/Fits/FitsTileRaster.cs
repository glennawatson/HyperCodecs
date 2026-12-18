// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;
using HyperCodecs.Compat;

namespace HyperCodecs.Images.Fits;

/// <summary>Inflates only the tiles that intersect a selected FITS image plane.</summary>
internal static class FitsTileRaster
{
    /// <summary>Writes one plane in FITS storage order.</summary>
    /// <param name="source">The complete source file.</param>
    /// <param name="destination">The exact plane's output bytes.</param>
    /// <param name="information">The logical image geometry and BITPIX.</param>
    /// <param name="layout">The table and tile layout.</param>
    /// <param name="native">Whether the codec writes directly in native byte order.</param>
    /// <param name="token">Cancels between tiles.</param>
    internal static void Read(ReadOnlySpan<byte> source, Span<byte> destination, in FitsImageInformation information, in FitsTileLayout layout, bool native, CancellationToken token)
    {
        var sampleBytes = FitsSampleStorage.Width(information.SampleType);
        var stride = information.Size.Width * sampleBytes;
        var grid = layout.Grid;
        var tileBytes = FitsTileHeader.BoundedLength((long)grid.Width * grid.Height, sampleBytes);
        var totalBytes = FitsTileHeader.BoundedLength(tileBytes, grid.Slices);
        var lengths = ScratchLengths(information.Size.Width, layout, sampleBytes, totalBytes);
        var scratchBytes = FitsTileHeader.BoundedLength((long)lengths.Tile + lengths.Shuffle, 1);
        var scratch = scratchBytes != 0 ? ArrayPool<byte>.Shared.Rent(scratchBytes) : null;
        var state = new RasterState(stride, new(sampleBytes, native));
        try
        {
            var rows = source[layout.Table.DataOffset..];
            var heap = source.Slice(layout.HeapOffset, layout.HeapLength);
            var work = new TileScratch(scratch.AsSpan(0, lengths.Tile), scratch.AsSpan(lengths.Tile, lengths.Shuffle));
            ReadTiles(new(rows, heap, grid.FirstRow), destination, work, information.Size, in layout, ref state, token);
        }
        finally
        {
            state.Dispose();
            if (scratch is not null)
            {
                ArrayPool<byte>.Shared.Return(scratch);
            }
        }
    }

    /// <summary>Sizes scratch for discontiguous output and optional quantized byte transposition.</summary>
    /// <param name="width">The whole image width.</param>
    /// <param name="layout">The tile layout.</param>
    /// <param name="sampleBytes">The logical sample width.</param>
    /// <param name="totalBytes">The maximum logical bytes in one tile.</param>
    /// <returns>The two reusable buffer sizes.</returns>
    private static WorkspaceLengths ScratchLengths(int width, in FitsTileLayout layout, int sampleBytes, int totalBytes)
    {
        var grid = layout.Grid;
        var wholeRows = grid.Width == width && grid.Slices == 1;
        var shuffled = layout.Compression == FitsTileCompression.ShuffledGzip && sampleBytes > 1;
        var transpose = shuffled && layout.Quantization.Enabled;
        return new(!wholeRows || (shuffled && !transpose) ? totalBytes : 0, transpose ? totalBytes / sampleBytes * sizeof(int) : 0);
    }

    /// <summary>Visits only the table rows containing the selected plane.</summary>
    /// <param name="data">The fixed rows, heap, and selected plane's first table row.</param>
    /// <param name="destination">The complete output plane.</param>
    /// <param name="scratch">The reusable tile buffer when direct output is not possible.</param>
    /// <param name="size">The logical image dimensions.</param>
    /// <param name="layout">The tile geometry and column layout.</param>
    /// <param name="state">The output geometry and reusable inflater.</param>
    /// <param name="token">Cancels tile processing.</param>
    private static void ReadTiles(
        TableData data,
        Span<byte> destination,
        TileScratch scratch,
        ImageSize size,
        in FitsTileLayout layout,
        scoped ref RasterState state,
        CancellationToken token)
    {
        var (width, height) = size;
        var grid = layout.Grid;
        var rowIndex = data.RowIndex;
        for (var y = 0; y < height;)
        {
            var tileHeight = Math.Min(grid.Height, height - y);
            for (var x = 0; x < width;)
            {
                token.ThrowIfCancellationRequested();
                var tileWidth = Math.Min(grid.Width, width - x);
                var output = destination[((y * state.Stride) + (x * state.Format.Bytes))..];
                var tableRow = data.Rows.Slice(rowIndex * layout.Table.RowBytes, layout.Table.RowBytes);
                ReadTile(new(tableRow, data.Heap, rowIndex), output, scratch, new(tileWidth, tileHeight), layout, ref state, token);
                rowIndex++;
                x += tileWidth;
            }

            y += tileHeight;
        }
    }

    /// <summary>Inflates a tile and copies only the selected slice into the image.</summary>
    /// <param name="data">The row for this tile and the table heap.</param>
    /// <param name="output">The top-left output position of this tile.</param>
    /// <param name="scratch">The reusable tile buffer, or empty for direct writes.</param>
    /// <param name="size">The clipped image dimensions of this tile.</param>
    /// <param name="layout">The tile geometry and column layout.</param>
    /// <param name="state">The output geometry and reusable inflater.</param>
    /// <param name="token">Cancels inflating the tile.</param>
    private static void ReadTile(
        TableData data,
        Span<byte> output,
        TileScratch scratch,
        ImageSize size,
        in FitsTileLayout layout,
        scoped ref RasterState state,
        CancellationToken token)
    {
        var count = size.Width * size.Height;
        var sliceBytes = count * state.Format.Bytes;
        var total = sliceBytes * layout.Grid.Slices;
        var target = scratch.Tile.IsEmpty ? output[..total] : scratch.Tile[..total];
        var shuffled = Inflate(data, target, scratch.Shuffle, size, layout, ref state, token);
        if (scratch.Tile.IsEmpty)
        {
            return;
        }

        if (shuffled)
        {
            var first = layout.Grid.Slice * count;
            var planeSamples = count * layout.Grid.Slices;
            for (var y = 0; y < size.Height; y++)
            {
                FitsByteShuffle.Unshuffle(target, output[(y * state.Stride)..], first, size.Width, planeSamples, state.Format.Bytes);
                first += size.Width;
            }
        }
        else
        {
            var slice = target[(layout.Grid.Slice * sliceBytes)..];
            var rowBytes = size.Width * state.Format.Bytes;
            for (var y = 0; y < size.Height; y++)
            {
                slice.Slice(y * rowBytes, rowBytes).CopyTo(output[(y * state.Stride)..]);
            }
        }
    }

    /// <summary>Reads the primary, gzip fallback, or legacy raw descriptor for one tile.</summary>
    /// <param name="data">The table row and variable-length data.</param>
    /// <param name="target">The exact tile byte count.</param>
    /// <param name="shuffle">The temporary buffer for quantized, shuffled words.</param>
    /// <param name="size">The clipped spatial tile dimensions.</param>
    /// <param name="layout">The tile compression and column layout.</param>
    /// <param name="state">The output geometry and reusable inflater.</param>
    /// <param name="token">Cancels inflating the tile.</param>
    /// <returns>Whether the inflated tile is byte-shuffled.</returns>
    /// <exception cref="InvalidDataException">There is no complete payload for this image tile.</exception>
    private static bool Inflate(
        TableData data,
        Span<byte> target,
        Span<byte> shuffle,
        ImageSize size,
        in FitsTileLayout layout,
        scoped ref RasterState state,
        CancellationToken token)
    {
        var elementBytes = layout.Compression == FitsTileCompression.Plio ? sizeof(short) : 1;
        var compressed = layout.Columns.Compressed.Read(data.Rows, data.Heap, elementBytes);
        if (!compressed.IsEmpty)
        {
            if (layout.Quantization.Enabled)
            {
                DecodeQuantized(compressed, new(target, shuffle), data, size, layout, ref state, token);
                return false;
            }

            return DecodePrimary(compressed, target, size, layout, state.Format, ref state, token);
        }

        var secondary = layout.Columns.GzipFallback.Read(data.Rows, data.Heap, 1);
        if (!secondary.IsEmpty)
        {
            state.InflateGzip(secondary, target, token);
            ConvertFallback(target, state.Format);
            return false;
        }

        var raw = layout.Columns.RawFallback.Read(data.Rows, data.Heap, state.Format.Bytes);
        if (raw.Length != target.Length)
        {
            throw new InvalidDataException("The FITS tile has no complete compressed or fallback payload.");
        }

        raw.CopyTo(target);
        ConvertFallback(target, state.Format);
        return false;
    }

    /// <summary>Inflates signed 32-bit samples and reconstructs the declared floating-point tile.</summary>
    /// <param name="compressed">The bounded compressed tile.</param>
    /// <param name="work">The full logical destination and transpose scratch.</param>
    /// <param name="data">The current table row and its original index.</param>
    /// <param name="size">The clipped spatial tile dimensions.</param>
    /// <param name="layout">The primary codec and quantization metadata.</param>
    /// <param name="state">The logical sample width and reusable inflater.</param>
    /// <param name="token">Cancels decoding and reconstruction.</param>
    private static void DecodeQuantized(
        ReadOnlySpan<byte> compressed,
        TileScratch work,
        TableData data,
        ImageSize size,
        in FitsTileLayout layout,
        scoped ref RasterState state,
        CancellationToken token)
    {
        var count = work.Tile.Length / state.Format.Bytes;
        var integerBytes = count * sizeof(int);
        var encoded = work.Tile[^integerBytes..];
        var destination = work.Shuffle.IsEmpty ? encoded : work.Shuffle[..integerBytes];
        if (DecodePrimary(compressed, destination, size, layout, new(sizeof(int), false), ref state, token))
        {
            FitsByteShuffle.Unshuffle(destination, encoded, 0, count, count, sizeof(int));
        }

        FitsQuantizedSamples.Restore(encoded, work.Tile, data.Rows, data.RowIndex, layout, state.Format.Native, token);
    }

    /// <summary>Converts a fallback tile when the caller requested native byte order.</summary>
    /// <param name="target">The decompressed fallback samples.</param>
    /// <param name="format">The requested order and sample width.</param>
    private static void ConvertFallback(Span<byte> target, SampleFormat format)
    {
        if (!format.Native || format.Bytes == 1)
        {
            return;
        }

        FitsSampleStorage.Copy(target, target, format.Bytes);
    }

    /// <summary>Decodes a tile using the primary column's algorithm.</summary>
    /// <param name="compressed">The bounded compressed tile.</param>
    /// <param name="target">The output bytes.</param>
    /// <param name="size">The clipped spatial tile dimensions.</param>
    /// <param name="layout">The algorithm and Rice block size.</param>
    /// <param name="format">The primary decoder's sample width and output byte order.</param>
    /// <param name="state">The operation-owned inflater, if needed.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>Whether the result uses the GZIP_2 shuffled byte order.</returns>
    private static bool DecodePrimary(
        ReadOnlySpan<byte> compressed,
        Span<byte> target,
        ImageSize size,
        in FitsTileLayout layout,
        SampleFormat format,
        scoped ref RasterState state,
        CancellationToken token)
    {
        switch (layout.Compression)
        {
            case FitsTileCompression.Plio:
            {
                FitsPlioDecoder.Decode(compressed, target, format.Bytes, format.Native, token);
                return false;
            }

            case FitsTileCompression.HCompress:
            {
                FitsHCompressTile.Decode(compressed, target, size, format.Bytes, format.Native, token);
                return false;
            }

            case FitsTileCompression.Rice:
            {
                FitsRiceDecoder.Decode(compressed, target, format.Bytes, layout.RiceBlockSize, token);
                return false;
            }

            default:
            {
                state.InflateGzip(compressed, target, token);
                return format.Bytes > 1 && layout.Compression == FitsTileCompression.ShuffledGzip;
            }
        }
    }

    /// <summary>The sample width and output byte order.</summary>
    /// <param name="Bytes">The stored sample width.</param>
    /// <param name="Native">Whether the samples are in native byte order.</param>
    private readonly record struct SampleFormat(int Bytes, bool Native);

    /// <summary>The destination layout and lazily acquired decoder for one plane.</summary>
    /// <param name="stride">The output row width.</param>
    /// <param name="format">The output sample width and byte order.</param>
    private struct RasterState(int stride, SampleFormat format) : IDisposable
    {
        /// <summary>Gets the output row width.</summary>
        internal readonly int Stride { get; } = stride;

        /// <summary>Gets the output sample width and byte order.</summary>
        internal readonly SampleFormat Format { get; } = format;

        /// <summary>Gets or sets the inflater when any tile requires gzip.</summary>
        private BoundedGzip? Decoder { get; set; }

        /// <inheritdoc />
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly void Dispose() => Decoder?.Dispose();

        /// <summary>Decodes a gzip tile, acquiring the decoder only upon actual use.</summary>
        /// <param name="source">The compressed member.</param>
        /// <param name="target">The exact output tile.</param>
        /// <param name="token">Cancels inflation.</param>
        internal void InflateGzip(ReadOnlySpan<byte> source, Span<byte> target, CancellationToken token)
        {
            Decoder ??= BoundedGzip.Open();
            BoundedGzip.Decode(Decoder.GetValueOrDefault(), source, target, token);
        }
    }

    /// <summary>The two scratch lengths within one rented array.</summary>
    /// <param name="Tile">The complete logical tile when it cannot be decoded into the destination.</param>
    /// <param name="Shuffle">The additional bytes for a quantized GZIP_2 tile.</param>
    private readonly record struct WorkspaceLengths(int Tile, int Shuffle);

    /// <summary>Scratch space reused across tiles.</summary>
    /// <param name="tile">The complete logical tile when direct output is not possible.</param>
    /// <param name="shuffle">The space for shuffled quantized words.</param>
    private readonly ref struct TileScratch(Span<byte> tile, Span<byte> shuffle)
    {
        /// <summary>Gets the reusable logical tile.</summary>
        internal Span<byte> Tile { get; } = tile;

        /// <summary>Gets the reusable transpose scratch.</summary>
        internal Span<byte> Shuffle { get; } = shuffle;
    }

    /// <summary>The two bounded byte ranges used for table descriptors.</summary>
    /// <param name="rows">The fixed descriptor rows.</param>
    /// <param name="heap">The variable-length data.</param>
    /// <param name="rowIndex">The current row in the complete table, starting at zero.</param>
    private readonly ref struct TableData(ReadOnlySpan<byte> rows, ReadOnlySpan<byte> heap, int rowIndex)
    {
        /// <summary>Gets the fixed descriptor rows.</summary>
        internal ReadOnlySpan<byte> Rows { get; } = rows;

        /// <summary>Gets the separately bounded heap.</summary>
        internal ReadOnlySpan<byte> Heap { get; } = heap;

        /// <summary>Gets the original row number for subtractive dithering.</summary>
        internal int RowIndex { get; } = rowIndex;
    }
}
