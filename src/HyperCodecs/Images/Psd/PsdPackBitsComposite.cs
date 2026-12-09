// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;

namespace HyperCodecs.Images.Psd;

/// <summary>Writes the channel-major PackBits length table and payload to a forward-only destination.</summary>
internal static class PsdPackBitsComposite
{
    /// <summary>The maximum payload requested from the destination in one write.</summary>
    private const int BytesPerWrite = 16_384;

    /// <summary>Writes independently compressed rows using a single pooled scratch buffer.</summary>
    /// <param name="pixels">The whole packed RGBA8 image.</param>
    /// <param name="width">The number of pixels per row.</param>
    /// <param name="destination">The writer positioned after the compression marker.</param>
    /// <param name="large">Whether PSB uses four-byte row sizes.</param>
    /// <param name="channels">Three for RGB8 or four for RGB16 plus alpha.</param>
    /// <param name="cancellationToken">Cancels row extraction and compression.</param>
    internal static void Write(ReadOnlySpan<byte> pixels, int width, IBufferWriter<byte> destination, bool large, int channels, CancellationToken cancellationToken)
    {
        var layout = new Layout(width * ImageSize.PixelBytes, channels, large);
        var rowLength = width * (layout.Wide ? sizeof(ushort) : 1);
        var maximumLength = PsdPackBitsPackets.MaximumEncodedLength(rowLength);
        var buffer = ArrayPool<byte>.Shared.Rent(rowLength + maximumLength);
        try
        {
            var row = buffer.AsSpan(0, rowLength);
            var packed = buffer.AsSpan(rowLength, maximumLength);

            // Adobe's Image Data Section requires every row length before the first payload.
            WritePass(pixels, destination, layout, row, Span<byte>.Empty, cancellationToken);
            WritePass(pixels, destination, layout, row, packed, cancellationToken);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>Traverses each plane in scanline order to write the table or the packet bytes.</summary>
    /// <param name="pixels">The whole packed RGBA8 image.</param>
    /// <param name="destination">The forward-only output writer.</param>
    /// <param name="layout">The source row stride and output layout.</param>
    /// <param name="row">Scratch space for one uncompressed sample row.</param>
    /// <param name="packed">Scratch space for the packets, or empty when writing the table.</param>
    /// <param name="cancellationToken">Cancels between rows and packets.</param>
    private static void WritePass(
        ReadOnlySpan<byte> pixels,
        IBufferWriter<byte> destination,
        Layout layout,
        Span<byte> row,
        Span<byte> packed,
        CancellationToken cancellationToken)
    {
        for (var channel = 0; channel < layout.Channels; channel++)
        {
            var source = pixels;
            while (!source.IsEmpty)
            {
                cancellationToken.ThrowIfCancellationRequested();
                CopyRow(source[..layout.SourceRowBytes], row, channel, layout.Wide);
                var length = PsdPackBitsPackets.Encode(row, packed, cancellationToken);
                if (packed.IsEmpty)
                {
                    WriteLength(destination, layout.Large, length);
                }
                else
                {
                    ImageBufferWrites.Write(packed[..length], destination, BytesPerWrite, cancellationToken);
                }

                source = source[layout.SourceRowBytes..];
            }
        }
    }

    /// <summary>Extracts a row using the same planar sample conversion as the raw writer.</summary>
    /// <param name="source">The packed RGBA8 scanline.</param>
    /// <param name="row">The uncompressed byte or word plane.</param>
    /// <param name="channel">The source channel to extract.</param>
    /// <param name="wide">Whether red-green-blue and alpha use sixteen-bit samples.</param>
    private static void CopyRow(ReadOnlySpan<byte> source, Span<byte> row, int channel, bool wide)
    {
        if (wide)
        {
            PsdPlanarSamples.WriteWords(source, row, channel);
            return;
        }

        PsdPlanarSamples.WriteBytes(source, row, channel);
    }

    /// <summary>Writes a PackBits scanline size in the document's big-endian table width.</summary>
    /// <param name="destination">The writer for the size table.</param>
    /// <param name="large">Whether this uses four-byte PSB entries.</param>
    /// <param name="length">The compressed scanline size.</param>
    private static void WriteLength(IBufferWriter<byte> destination, bool large, int length)
    {
        if (large)
        {
            BinaryPrimitives.WriteUInt32BigEndian(destination.GetSpan(sizeof(uint)), (uint)length);
            destination.Advance(sizeof(uint));
            return;
        }

        // Even a 30,000-pixel PSD row of sixteen-bit literals is below the ushort limit.
        BinaryPrimitives.WriteUInt16BigEndian(destination.GetSpan(sizeof(ushort)), checked((ushort)length));
        destination.Advance(sizeof(ushort));
    }

    /// <summary>The layout shared by the two forward passes.</summary>
    /// <param name="SourceRowBytes">The input scanline stride.</param>
    /// <param name="Channels">The output plane count.</param>
    /// <param name="Large">Whether the document uses PSB table sizes.</param>
    private readonly record struct Layout(int SourceRowBytes, int Channels, bool Large)
    {
        /// <summary>Gets whether the composite uses 16-bit colour and opacity samples.</summary>
        internal bool Wide => Channels == ImageSize.PixelBytes;
    }
}
