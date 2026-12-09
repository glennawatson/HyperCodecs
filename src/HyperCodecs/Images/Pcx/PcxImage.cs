// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using HyperCodecs.Compat;

namespace HyperCodecs.Images.Pcx;

/// <summary>Reads PCX images, including standalone pages embedded in DCX.</summary>
internal static class PcxImage
{
    /// <summary>The two set bits that identify a run marker.</summary>
    private const byte RunMarker = 0xC0;

    /// <summary>The six bits that encode the length of a run.</summary>
    private const byte RunMask = 0x3F;

    /// <summary>The byte position of the blue channel in a packed pixel.</summary>
    private const int BlueOffset = 2;

    /// <summary>The byte position of the alpha channel in a packed pixel.</summary>
    private const int AlphaOffset = 3;

    /// <summary>Checks whether bytes start with PCX identification fields.</summary>
    /// <param name="source">The encoded data.</param>
    /// <returns>Whether the file has a PCX signature.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool Matches(ReadOnlySpan<byte> source) => PcxHeader.Matches(source);

    /// <summary>Gets the dimensions that the PCX header declares.</summary>
    /// <param name="source">The encoded PCX.</param>
    /// <param name="cancellationToken">Cancels header parsing.</param>
    /// <returns>The dimensions excluding scanline padding.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ImageSize GetSize(ReadOnlySpan<byte> source, CancellationToken cancellationToken) =>
        PcxHeader.Read(source, cancellationToken).Size;

    /// <summary>Decodes a PCX page into packed top-down RGBA8 pixels.</summary>
    /// <param name="source">The complete encoded PCX page.</param>
    /// <param name="destination">The caller-owned RGBA8 buffer.</param>
    /// <param name="cancellationToken">Cancels header parsing or scanline decoding.</param>
    /// <returns>The dimensions excluding scanline padding.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The destination is too short for the decoded pixels.</exception>
    internal static ImageSize Decode(ReadOnlySpan<byte> source, Span<byte> destination, CancellationToken cancellationToken)
    {
        var header = PcxHeader.Read(source, cancellationToken);
        var byteCount = header.Size.RedGreenBlueAlphaByteCount;
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, byteCount, nameof(destination));

        Span<uint> palette = stackalloc uint[PcxPalette.MaximumEntries];
        var dataEnd = PcxPalette.Prepare(source, header, palette);
        var pixels = source[PcxHeader.Length..dataEnd];
        DecodeRows(pixels, destination[..byteCount], header, palette, cancellationToken);
        return header.Size;
    }

    /// <summary>Reads the scanlines with a single scratch row for compressed data.</summary>
    /// <param name="source">The pixel data excluding the header and trailing palette.</param>
    /// <param name="destination">The packed RGBA output.</param>
    /// <param name="header">The validated image and row layout.</param>
    /// <param name="palette">The expanded indexed colours.</param>
    /// <param name="cancellationToken">Cancels scanline decoding.</param>
    private static void DecodeRows(ReadOnlySpan<byte> source, Span<byte> destination, PcxHeader header, ReadOnlySpan<uint> palette, CancellationToken cancellationToken)
    {
        var rowBytes = header.RowBytes;
        var outputStride = header.Size.Width * ImageSize.PixelBytes;
        var buffer = header.IsRunLength ? ArrayPool<byte>.Shared.Rent(rowBytes) : null;
        try
        {
            var scratch = buffer is not null ? buffer.AsSpan(0, rowBytes) : Span<byte>.Empty;
            while (!destination.IsEmpty)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var row = ReadRow(ref source, scratch, rowBytes);
                WriteRow(row, destination[..outputStride], header, palette);
                destination = destination[outputStride..];
            }
        }
        finally
        {
            if (buffer is not null)
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }
    }

    /// <summary>Reads one row, borrowing uncompressed bytes directly when possible.</summary>
    /// <param name="source">The unread payload, advanced as bytes are consumed.</param>
    /// <param name="scratch">The run-length output buffer, or an empty span for raw data.</param>
    /// <param name="rowBytes">The padded bytes across all planes.</param>
    /// <returns>The complete uncompressed scanline.</returns>
    /// <exception cref="InvalidDataException">The encoded scanline is truncated or malformed.</exception>
    private static ReadOnlySpan<byte> ReadRow(ref ReadOnlySpan<byte> source, Span<byte> scratch, int rowBytes)
    {
        if (!scratch.IsEmpty)
        {
            source = ExpandRow(source, scratch);
            return scratch;
        }

        if (source.Length < rowBytes)
        {
            throw new InvalidDataException("Truncated uncompressed PCX scanline.");
        }

        var row = source[..rowBytes];
        source = source[rowBytes..];
        return row;
    }

    /// <summary>Expands a run-length encoded row across all its colour planes.</summary>
    /// <param name="source">The unread run-length data.</param>
    /// <param name="destination">The full decompressed scanline including padding.</param>
    /// <returns>The bytes after the row.</returns>
    /// <exception cref="InvalidDataException">The run data is truncated or does not fit the scanline.</exception>
    private static ReadOnlySpan<byte> ExpandRow(ReadOnlySpan<byte> source, Span<byte> destination)
    {
        while (!destination.IsEmpty)
        {
            if (source.IsEmpty)
            {
                throw new InvalidDataException("Truncated PCX run-length data.");
            }

            var value = source[0];
            source = source[1..];
            if (value < RunMarker)
            {
                destination[0] = value;
                destination = destination[1..];
                continue;
            }

            var count = value & RunMask;

            // Runs can cross plane boundaries, but each scanline must end at a run boundary.
            if (count == 0 || count > destination.Length || source.IsEmpty)
            {
                throw new InvalidDataException("Invalid PCX scanline run.");
            }

            destination[..count].Fill(source[0]);
            destination = destination[count..];
            source = source[1..];
        }

        return source;
    }

    /// <summary>Converts a scanline into packed straight-alpha pixels.</summary>
    /// <param name="row">The uncompressed scanline, including padding for each plane.</param>
    /// <param name="destination">The visible output row with no padding.</param>
    /// <param name="header">The validated image and row layout.</param>
    /// <param name="palette">The expanded indexed colours.</param>
    private static void WriteRow(ReadOnlySpan<byte> row, Span<byte> destination, PcxHeader header, ReadOnlySpan<uint> palette)
    {
        if (header.IsTrueColor)
        {
            WriteColorRow(row, destination, header);
        }
        else if (header.BitsPerPlane == PcxHeader.ByteDepth)
        {
            WriteIndexedRow(row, destination, header.Size.Width, palette);
        }
        else
        {
            WritePackedRow(row, destination, header, palette);
        }
    }

    /// <summary>Interleaves the truecolour planes without copying padding.</summary>
    /// <param name="row">The consecutive color planes in the current scanline.</param>
    /// <param name="destination">The packed output row.</param>
    /// <param name="header">The validated image and row layout.</param>
    private static void WriteColorRow(ReadOnlySpan<byte> row, Span<byte> destination, PcxHeader header)
    {
        var stride = header.BytesPerPlane;
        var red = row[..stride];
        var green = row.Slice(stride, stride);
        var blue = row.Slice(BlueOffset * stride, stride);
        var alpha = row[(AlphaOffset * stride)..];
        var width = header.Size.Width;
        var x = Vector128.IsHardwareAccelerated ? WriteColorBlocks(red, green, blue, alpha, destination, width) : 0;
        for (; x < width; x++)
        {
            var pixel = destination[(x * ImageSize.PixelBytes)..];
            pixel[0] = red[x];
            pixel[1] = green[x];
            pixel[BlueOffset] = blue[x];
            pixel[AlphaOffset] = alpha.IsEmpty ? byte.MaxValue : alpha[x];
        }
    }

    /// <summary>Interleaves complete vector blocks, leaving the remainder to the scalar writer.</summary>
    /// <param name="red">The padded red plane.</param>
    /// <param name="green">The padded green plane.</param>
    /// <param name="blue">The padded blue plane.</param>
    /// <param name="alpha">The padded alpha plane, or empty for an opaque image.</param>
    /// <param name="destination">The packed output row.</param>
    /// <param name="width">The number of visible pixels in the row.</param>
    /// <returns>The number of pixels written.</returns>
    private static int WriteColorBlocks(
        ReadOnlySpan<byte> red,
        ReadOnlySpan<byte> green,
        ReadOnlySpan<byte> blue,
        ReadOnlySpan<byte> alpha,
        Span<byte> destination,
        int width)
    {
        var block = Vector128<byte>.Count;
        var x = 0;
        for (; x <= width - block; x += block)
        {
            var redBlock = Vector128.Create(red[x..]);
            var greenBlock = Vector128.Create(green[x..]);
            var blueBlock = Vector128.Create(blue[x..]);
            var alphaBlock = alpha.IsEmpty ? Vector128<byte>.AllBitsSet : Vector128.Create(alpha[x..]);
            var pixels = destination[(x * ImageSize.PixelBytes)..];
            WriteColorHalf(VectorZip.LowerBytes(redBlock, greenBlock), VectorZip.LowerBytes(blueBlock, alphaBlock), pixels);
            WriteColorHalf(VectorZip.UpperBytes(redBlock, greenBlock), VectorZip.UpperBytes(blueBlock, alphaBlock), pixels[(block * sizeof(ushort))..]);
        }

        return x;
    }

    /// <summary>Interleaves red-green and blue-alpha pairs into RGBA pixels.</summary>
    /// <param name="redGreen">The red-green pairs.</param>
    /// <param name="blueAlpha">The blue-alpha pairs.</param>
    /// <param name="destination">Space for the eight packed pixels.</param>
    private static void WriteColorHalf(Vector128<byte> redGreen, Vector128<byte> blueAlpha, Span<byte> destination)
    {
        VectorZip.LowerWords(redGreen, blueAlpha).CopyTo(destination);
        VectorZip.UpperWords(redGreen, blueAlpha).CopyTo(destination[Vector128<byte>.Count..]);
    }

    /// <summary>Converts one byte-sized palette index per pixel.</summary>
    /// <param name="row">The padded input row of palette indices.</param>
    /// <param name="destination">The packed output row.</param>
    /// <param name="width">The number of visible indices in the row.</param>
    /// <param name="palette">The expanded indexed colours.</param>
    private static void WriteIndexedRow(ReadOnlySpan<byte> row, Span<byte> destination, int width, ReadOnlySpan<uint> palette)
    {
        for (var x = 0; x < width; x++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(destination[(x * ImageSize.PixelBytes)..], palette[row[x]]);
        }
    }

    /// <summary>Converts packed samples or one-bit planes to palette indices.</summary>
    /// <param name="row">The padded input planes of palette indices.</param>
    /// <param name="destination">The packed output row.</param>
    /// <param name="header">The validated image and row layout.</param>
    /// <param name="palette">The expanded indexed colours.</param>
    private static void WritePackedRow(ReadOnlySpan<byte> row, Span<byte> destination, PcxHeader header, ReadOnlySpan<uint> palette)
    {
        var depth = header.BitsPerPlane;
        var mask = (1 << depth) - 1;
        for (var x = 0; x < header.Size.Width; x++)
        {
            var bit = x * depth;
            var offset = bit / PcxHeader.ByteDepth;
            var shift = PcxHeader.ByteDepth - depth - (bit % PcxHeader.ByteDepth);
            var index = (row[offset] >> shift) & mask;

            // For EGA images, plane zero carries the least significant bit of the index.
            for (var plane = 1; plane < header.PlaneCount; plane++)
            {
                index |= ((row[(plane * header.BytesPerPlane) + offset] >> shift) & mask) << plane;
            }

            BinaryPrimitives.WriteUInt32LittleEndian(destination[(x * ImageSize.PixelBytes)..], palette[index]);
        }
    }
}
