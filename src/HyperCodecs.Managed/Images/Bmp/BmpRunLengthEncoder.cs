// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Images.Bmp;

/// <summary>Writes opaque, palette-indexed Windows bitmaps with run-length compression.</summary>
internal static class BmpRunLengthEncoder
{
    /// <summary>Appends a bottom-up bitmap using RLE4 or RLE8.</summary>
    /// <param name="indices">The top-down raster, one byte per pixel.</param>
    /// <param name="size">The raster dimensions.</param>
    /// <param name="paletteRedGreenBlue">The ordered RGB palette.</param>
    /// <param name="destination">The output writer.</param>
    /// <param name="compression">The run-length coding mode.</param>
    /// <param name="cancellationToken">Cancels validation and output.</param>
    internal static void Encode(
        ReadOnlySpan<byte> indices,
        ImageSize size,
        ReadOnlySpan<byte> paletteRedGreenBlue,
        IBufferWriter<byte> destination,
        BmpCompression compression,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        cancellationToken.ThrowIfCancellationRequested();
        var depth = compression == BmpCompression.RunLength4 ? BmpHeader.NibbleDepth : BmpHeader.IndexDepth;
        var maximumIndex = BmpIndexRows.Validate(indices, size, paletteRedGreenBlue, depth);
        var dataLength = Measure(indices, size, maximumIndex, compression, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        BmpOutputHeader.Write(destination, new(size, BmpHeader.InformationLength, depth, compression, TopDown: false), dataLength, paletteRedGreenBlue, []);
        WriteRows(destination, indices, size, compression, cancellationToken);
    }

    /// <summary>Checks the palette indices and counts command bytes before writing the header.</summary>
    /// <param name="indices">The validated index raster.</param>
    /// <param name="size">The raster dimensions.</param>
    /// <param name="maximumIndex">The last palette index.</param>
    /// <param name="compression">The run-length coding mode.</param>
    /// <param name="cancellationToken">Cancels the scan.</param>
    /// <returns>The exact length of the compressed pixel array.</returns>
    /// <exception cref="ArgumentException">A pixel references a missing palette entry.</exception>
    private static uint Measure(ReadOnlySpan<byte> indices, ImageSize size, byte maximumIndex, BmpCompression compression, CancellationToken cancellationToken)
    {
        var length = (uint)(sizeof(ushort) * (size.Height + 1));
        for (var offset = 0; offset < indices.Length; offset += size.Width)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = indices.Slice(offset, size.Width);
            BmpIndexRows.ValidateColours(row, maximumIndex, cancellationToken);
            length += (uint)RunRow(row, null, compression, cancellationToken);
        }

        return length;
    }

    /// <summary>Measures one row and writes it when a destination is supplied.</summary>
    /// <param name="row">The source row.</param>
    /// <param name="destination">The writer, or null when measuring.</param>
    /// <param name="compression">The run-length coding mode.</param>
    /// <param name="cancellationToken">Cancels packet construction.</param>
    /// <returns>The byte length of the encoded row.</returns>
    private static int RunRow(ReadOnlySpan<byte> row, IBufferWriter<byte>? destination, BmpCompression compression, CancellationToken cancellationToken) =>
        compression == BmpCompression.RunLength4
            ? BmpRunLength4Packets.RunRow(row, destination, cancellationToken)
            : BmpRunLength8Packets.RunRow(row, destination, cancellationToken);

    /// <summary>Writes the index rows from bottom to top and terminates the bitmap.</summary>
    /// <param name="destination">The writer at the start of the compressed pixel array.</param>
    /// <param name="indices">The top-down index raster.</param>
    /// <param name="size">The raster dimensions.</param>
    /// <param name="compression">The run-length coding mode.</param>
    /// <param name="cancellationToken">Cancels writing.</param>
    private static void WriteRows(IBufferWriter<byte> destination, ReadOnlySpan<byte> indices, ImageSize size, BmpCompression compression, CancellationToken cancellationToken)
    {
        for (var offset = indices.Length - size.Width; offset >= 0; offset -= size.Width)
        {
            _ = RunRow(indices.Slice(offset, size.Width), destination, compression, cancellationToken);
            BmpRunLength8Packets.WriteEscape(destination, 0);
        }

        cancellationToken.ThrowIfCancellationRequested();
        BmpRunLength8Packets.WriteEscape(destination, 1);
    }
}
