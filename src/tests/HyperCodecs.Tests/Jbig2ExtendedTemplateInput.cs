// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Generates original arithmetic regions using the extended T.88 neighbourhood.</summary>
internal static class Jbig2ExtendedTemplateInput
{
    /// <summary>The length of the file header, including the declared page count.</summary>
    internal const int FileHeader = sizeof(ulong) + 1 + sizeof(uint);

    /// <summary>The offset of the generic region's flags in the generated standalone file.</summary>
    internal const int GenericFlagsOffset = FileHeader + PageHeader + SegmentHeader + (sizeof(ulong) * 2) + 1;

    /// <summary>The size of a segment header with no references and a short association.</summary>
    private const int SegmentHeader = 11;

    /// <summary>The size of the page information segment including its header.</summary>
    private const int PageHeader = SegmentHeader + 19;

    /// <summary>The number of slots in the shared arithmetic contexts.</summary>
    private const int ContextCount = 1 << 16;

    /// <summary>The number of bits per sample byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The alternating prediction interval of the generated raster.</summary>
    private const int PredictionPeriod = 3;

    /// <summary>Gets the two signed coordinates per adaptive pixel, in A1 to A12 order.</summary>
    private static ReadOnlySpan<byte> Adaptive => [0xFB, 0, 0xFF, 0xAC, 0xFD, 0xFF, 0xFF, 0xFE, 1, 0xFD, 0x04, 0xFF, 0xFA, 0, 0xF9, 0, 0x03, 0xFE, 0x05, 0xFF, 0xFD, 0xFE, 0xFC, 0xFF];

    /// <summary>Creates a standalone file with a single extended region and its packed PDF reference.</summary>
    /// <param name="size">The generated raster dimensions.</param>
    /// <param name="prediction">Whether to use the typical-row prediction context.</param>
    /// <param name="streaming">Whether the generic region ends with a row count instead of declaring a length.</param>
    /// <param name="token">Cancels fixture generation.</param>
    /// <returns>The page file and reference PDF samples.</returns>
    internal static Jbig2ExtendedTemplateFixture Build(ImageSize size, bool prediction, bool streaming, CancellationToken token)
    {
        var stride = (size.Width + ByteBits - 1) / ByteBits;
        var pixels = MakeRaster(size, stride, prediction, token);
        var scratch = new byte[(size.RedGreenBlueAlphaByteCount * sizeof(ushort)) + sizeof(uint)];
        var writer = new Jpeg2000MqWriter(scratch);
        WriteSamples(ref writer, pixels, new(size, stride, prediction), token);
        return new(WriteFile(writer.Finish(), size, prediction, streaming), pixels);
    }

    /// <summary>Creates packed PDF samples with a deterministic asymmetric pattern.</summary>
    /// <param name="size">The visible dimensions.</param>
    /// <param name="stride">The packed row stride.</param>
    /// <param name="prediction">Whether designated rows duplicate their predecessors.</param>
    /// <param name="token">Cancels raster generation.</param>
    /// <returns>The packed PDF samples.</returns>
    private static byte[] MakeRaster(ImageSize size, int stride, bool prediction, CancellationToken token)
    {
        const int Threshold = 13;
        const int Period = 31;
        var pixels = new byte[size.Height * stride];
        for (var row = 0; row < size.Height; row++)
        {
            token.ThrowIfCancellationRequested();
            var y = prediction && (uint)row % PredictionPeriod == 1 ? row - 1 : row;
            for (var x = 0; x < size.Width; x++)
            {
                var white = ((x * PredictionPeriod) ^ (y * Threshold) ^ (x * y)) % Period >= Threshold;
                pixels[(row * stride) + (x / ByteBits)] |= (byte)((white ? 1 : 0) << (ByteBits - 1 - (x % ByteBits)));
            }
        }

        return pixels;
    }

    /// <summary>Encodes every explicit pixel and each typical-row state change.</summary>
    /// <param name="writer">The output arithmetic coder.</param>
    /// <param name="pixels">The stored reference samples.</param>
    /// <param name="layout">The dimensions, packed stride and prediction flag.</param>
    /// <param name="token">Cancels entropy encoding.</param>
    private static void WriteSamples(scoped ref Jpeg2000MqWriter writer, ReadOnlySpan<byte> pixels, Layout layout, CancellationToken token)
    {
        const int Typical = 0b1001_1011_0010_0101;
        var states = new byte[ContextCount];
        var previous = false;
        for (var row = 0; row < layout.Size.Height; row++)
        {
            token.ThrowIfCancellationRequested();
            if (layout.Prediction)
            {
                var repeat = (uint)row % PredictionPeriod == 1;
                writer.Write(ref states[Typical], repeat == previous ? 0 : 1);
                previous = repeat;
                if (repeat)
                {
                    continue;
                }
            }

            for (var column = 0; column < layout.Size.Width; column++)
            {
                var context = GetContext(pixels, layout, column, row);
                writer.Write(ref states[context], Black(pixels, layout, column, row));
            }
        }
    }

    /// <summary>Gathers neighbours in Figure 3(b) raster order using the original coordinate bytes.</summary>
    /// <param name="pixels">The reference raster.</param>
    /// <param name="layout">The dimensions and row stride.</param>
    /// <param name="column">The target column.</param>
    /// <param name="row">The target row.</param>
    /// <returns>The arithmetic context index.</returns>
    private static int GetContext(ReadOnlySpan<byte> pixels, Layout layout, int column, int row)
    {
        const int Center = 8;
        const int Last = 15;
        ReadOnlySpan<byte> order = [0x0B, 0x04, 0x02, 0x05, 0x09, 0x0C, 0x03, 0, 0, 0, 0x06, 0x0A, 0x08, 0x07, 1, 0];
        var context = 0;
        for (var slot = 0; slot < order.Length; slot++)
        {
            var adaptive = order[slot];
            var x = slot == Last ? -1 : slot - Center;
            var y = slot == Last ? 0 : -1;
            if (adaptive != 0)
            {
                var offset = (adaptive - 1) * sizeof(ushort);
                x = (sbyte)Adaptive[offset];
                y = (sbyte)Adaptive[offset + 1];
            }

            context = (context << 1) | Black(pixels, layout, column + x, row + y);
        }

        return context;
    }

    /// <summary>Reads one black-one sample, treating pixels outside the raster as white.</summary>
    /// <param name="pixels">The raster in PDF sample polarity.</param>
    /// <param name="layout">The dimensions and row stride.</param>
    /// <param name="column">The sample column.</param>
    /// <param name="row">The sample row.</param>
    /// <returns>One for black or zero for white.</returns>
    private static int Black(ReadOnlySpan<byte> pixels, Layout layout, int column, int row) =>
        (uint)column >= (uint)layout.Size.Width || row < 0
            ? 0
            : 1 ^ ((pixels[(row * layout.Stride) + (column / ByteBits)] >> (ByteBits - 1 - (column % ByteBits))) & 1);

    /// <summary>Writes the region, header and end-of-page segment around the coded pixels.</summary>
    /// <param name="data">The arithmetic-coded samples without their end marker.</param>
    /// <param name="size">The page and region dimensions.</param>
    /// <param name="prediction">Whether typical-row prediction is enabled.</param>
    /// <param name="streaming">Whether to write an unknown region length.</param>
    /// <returns>The standalone file.</returns>
    private static byte[] WriteFile(ReadOnlySpan<byte> data, ImageSize size, bool prediction, bool streaming)
    {
        const int RegionData = FileHeader + PageHeader + SegmentHeader;
        const byte StreamingType = 38;
        const byte EndOfPage = 49;
        const byte Extended = 0x10;
        const byte Predict = 0x08;
        const ushort EofMarker = 0xFFAC;
        var wire = new byte[GenericFlagsOffset + 1 + Adaptive.Length + data.Length + sizeof(ushort) + (streaming ? sizeof(uint) : 0) + SegmentHeader];
        Span<byte> bytes = wire;
        ReadOnlySpan<byte> headers =
        [
            0x97, 0x4A, 0x42, 0x32, 0x0D, 0x0A, 0x1A, 0x0A, 0x05, 0, 0, 0, 1,
            0, 0, 0, 0, 0x30, 0, 1, 0, 0, 0, 0x13,
            0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0,
            0, 0, 0, 1, 0x27, 0, 1, 0, 0, 0, 0,
        ];
        headers.CopyTo(bytes);
        WriteDimensions(bytes[(FileHeader + SegmentHeader)..], size);
        WriteDimensions(bytes[RegionData..], size);
        bytes[GenericFlagsOffset] = prediction ? (byte)(Extended | Predict) : Extended;
        var entropy = GenericFlagsOffset + 1 + Adaptive.Length;
        Adaptive.CopyTo(bytes[(GenericFlagsOffset + 1)..]);
        data.CopyTo(bytes[entropy..]);
        var end = entropy + data.Length;
        BinaryPrimitives.WriteUInt16BigEndian(bytes[end..], EofMarker);
        var trailer = bytes[(end + sizeof(ushort))..];
        BinaryPrimitives.WriteUInt32BigEndian(bytes[(RegionData - sizeof(uint))..], streaming ? uint.MaxValue : (uint)(end + sizeof(ushort) - RegionData));
        if (streaming)
        {
            bytes[RegionData - SegmentHeader + sizeof(uint)] = StreamingType;
            BinaryPrimitives.WriteUInt32BigEndian(trailer, (uint)size.Height);
            trailer = trailer[sizeof(uint)..];
        }

        trailer[sizeof(uint) - 1] = 0x02;
        trailer[sizeof(uint)] = EndOfPage;
        const int PageAssociation = sizeof(uint) + sizeof(ushort);
        trailer[PageAssociation] = 1;
        return wire;
    }

    /// <summary>Writes the width and height at the start of a segment payload.</summary>
    /// <param name="bytes">The page or region payload.</param>
    /// <param name="size">The encoded dimensions.</param>
    private static void WriteDimensions(Span<byte> bytes, ImageSize size)
    {
        BinaryPrimitives.WriteInt32BigEndian(bytes, size.Width);
        BinaryPrimitives.WriteInt32BigEndian(bytes[sizeof(uint)..], size.Height);
    }

    /// <summary>Specifies the shape and typical prediction of the encoded region.</summary>
    /// <param name="Size">The visible dimensions.</param>
    /// <param name="Stride">The bytes in a packed row.</param>
    /// <param name="Prediction">Whether typical prediction is enabled.</param>
    private readonly record struct Layout(ImageSize Size, int Stride, bool Prediction);
}
