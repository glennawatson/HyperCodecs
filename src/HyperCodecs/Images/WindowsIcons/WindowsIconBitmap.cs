// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.WindowsIcons;

/// <summary>Reads an ICO or CUR frame's color bitmap and opacity mask.</summary>
internal static class WindowsIconBitmap
{
    /// <summary>Exchanges red and blue without moving green or alpha.</summary>
    internal static readonly Vector128<byte> RedBlueIndices = Vector128.Create((byte)0x02, 0x01, 0x00, 0x03, 0x06, 0x05, 0x04, 0x07, 0x0A, 0x09, 0x08, 0x0B, 0x0E, 0x0D, 0x0C, 0x0F);

    /// <summary>Isolates the four alpha bytes in a SIMD block.</summary>
    internal static readonly Vector128<byte> AlphaMask = Vector128.Create((byte)0, 0, 0, byte.MaxValue, 0, 0, 0, byte.MaxValue, 0, 0, 0, byte.MaxValue, 0, 0, 0, byte.MaxValue);

    /// <summary>The number of bytes in a BGR24 pixel.</summary>
    private const int BlueGreenRedBytes = 3;

    /// <summary>The blue channel in RGBA output and red channel in BGR input.</summary>
    private const int ThirdChannel = 2;

    /// <summary>The alpha channel in RGBA output and BGRA input.</summary>
    private const int AlphaChannel = 3;

    /// <summary>Checks the DIB dimensions without reading bitmap rows.</summary>
    /// <param name="source">The encoded DIB payload.</param>
    /// <param name="directorySize">The visible dimensions from the directory.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The visible dimensions, excluding the AND mask.</returns>
    internal static ImageSize GetSize(ReadOnlySpan<byte> source, ImageSize directorySize, CancellationToken cancellationToken)
    {
        _ = WindowsIconBitmapHeader.Read(source, directorySize, cancellationToken);
        return directorySize;
    }

    /// <summary>Decodes a Windows image bitmap into packed, top-down RGBA8.</summary>
    /// <param name="source">The encoded DIB payload.</param>
    /// <param name="directorySize">The visible dimensions from the directory.</param>
    /// <param name="destination">The caller-owned RGBA8 output buffer.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The decoded dimensions.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The output buffer is too small.</exception>
    internal static ImageSize Decode(ReadOnlySpan<byte> source, ImageSize directorySize, Span<byte> destination, CancellationToken cancellationToken)
    {
        var header = WindowsIconBitmapHeader.Read(source, directorySize, cancellationToken);
        var sizeInBytes = directorySize.RedGreenBlueAlphaByteCount;
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, sizeInBytes, nameof(destination));

        var layout = WindowsIconBitmapLayout.Read(source, directorySize, header, cancellationToken);
        var rows = new BitmapRows(directorySize, header, layout);
        var pixels = destination[..sizeInBytes];
        var hasAlpha = DecodeRows(source, pixels, in rows, cancellationToken);
        if (layout.Channels.Alpha == 0 && !hasAlpha)
        {
            ApplyMask(source[layout.MaskOffset..], pixels, in rows, cancellationToken);
        }

        return directorySize;
    }

    /// <summary>Decodes rows and detects whether implicit BGRA32 alpha has any nonzero values.</summary>
    /// <param name="source">The encoded bitmap including its palette.</param>
    /// <param name="destination">The tightly packed output pixels.</param>
    /// <param name="rows">The validated bitmap row layout.</param>
    /// <param name="cancellationToken">Cancels decoding between rows.</param>
    /// <returns>Whether any implicit BGRA alpha value is nonzero.</returns>
    private static bool DecodeRows(ReadOnlySpan<byte> source, Span<byte> destination, in BitmapRows rows, CancellationToken cancellationToken)
    {
        var rowBytes = rows.Size.Width * ImageSize.PixelBytes;
        var palette = source[rows.Layout.PaletteOffset..rows.Layout.PixelOffset];
        var hasAlpha = false;
        for (var y = 0; y < rows.Size.Height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var rowOffset = rows.Layout.PixelOffset + (rows.StoredRow(y) * rows.Layout.PixelStride);
            var input = source.Slice(rowOffset, rows.Layout.PixelStride);
            var output = destination.Slice(y * rowBytes, rowBytes);
            hasAlpha |= DecodeRow(input, palette, output, in rows);
        }

        return hasAlpha;
    }

    /// <summary>Selects the row converter based on the DIB's stored pixel layout.</summary>
    /// <param name="input">The stored row including padding.</param>
    /// <param name="palette">The RGBQUAD color table, if any.</param>
    /// <param name="output">The tightly packed output row.</param>
    /// <param name="rows">The bitmap storage layout.</param>
    /// <returns>Whether the row has nonzero implicit BGRA alpha.</returns>
    private static bool DecodeRow(ReadOnlySpan<byte> input, ReadOnlySpan<byte> palette, Span<byte> output, in BitmapRows rows)
    {
        var depth = rows.Header.Depth;
        ReadOnlySpan<int> indexed = [WindowsIconBitmapHeader.MonochromeDepth, WindowsIconBitmapHeader.NibbleDepth, WindowsIconBitmapHeader.IndexedDepth];
        if (indexed.Contains(depth))
        {
            WriteIndexed(input, palette, output, depth);
            return false;
        }

        if (depth == WindowsIconBitmapHeader.BlueGreenRedDepth)
        {
            WriteBlueGreenRed(input, output);
            return false;
        }

        if (depth == WindowsIconBitmapHeader.BlueGreenRedAlphaDepth && rows.Header.Compression == WindowsIconBitmapHeader.RedGreenBlue)
        {
            return WriteBlueGreenRedAlpha(input, output);
        }

        WriteBitfields(input, output, in rows);
        return false;
    }

    /// <summary>Expands packed palette indices, most significant bits first.</summary>
    /// <param name="input">The stored row.</param>
    /// <param name="palette">The stored RGBQUAD palette.</param>
    /// <param name="output">The tightly packed output row.</param>
    /// <param name="depth">The number of bits in each index.</param>
    /// <exception cref="InvalidDataException">A pixel's palette index is out of range.</exception>
    private static void WriteIndexed(ReadOnlySpan<byte> input, ReadOnlySpan<byte> palette, Span<byte> output, int depth)
    {
        const int ByteMask = WindowsIconBitmapLayout.BitsPerByte - 1;
        var indexMask = (1 << depth) - 1;
        var paletteCount = palette.Length / WindowsIconBitmapLayout.PaletteEntryBytes;
        var bit = 0;
        for (var x = 0; x < output.Length; x += ImageSize.PixelBytes)
        {
            var shift = WindowsIconBitmapLayout.BitsPerByte - depth - (bit & ByteMask);
            var index = (input[bit / WindowsIconBitmapLayout.BitsPerByte] >> shift) & indexMask;
            if (index >= paletteCount)
            {
                throw new InvalidDataException("A Windows image bitmap pixel refers past its palette.");
            }

            var color = palette[(index * WindowsIconBitmapLayout.PaletteEntryBytes)..];
            WritePixel(color, output[x..], byte.MaxValue);
            bit += depth;
        }
    }

    /// <summary>Converts an opaque BGR24 row into RGBA.</summary>
    /// <param name="input">The stored row.</param>
    /// <param name="output">The tightly packed output row.</param>
    private static void WriteBlueGreenRed(ReadOnlySpan<byte> input, Span<byte> output)
    {
        var offset = 0;
        for (var x = 0; x < output.Length; x += ImageSize.PixelBytes)
        {
            WritePixel(input[offset..], output[x..], byte.MaxValue);
            offset += BlueGreenRedBytes;
        }
    }

    /// <summary>Converts a BGRA32 row and reports whether it contains any nonzero alpha values.</summary>
    /// <param name="input">The stored row.</param>
    /// <param name="output">The tightly packed output row.</param>
    /// <returns>Whether any stored alpha sample is nonzero.</returns>
    private static bool WriteBlueGreenRedAlpha(ReadOnlySpan<byte> input, Span<byte> output)
    {
        var offset = 0;
        var blocks = Vector128<byte>.Zero;
        if (Vector128.IsHardwareAccelerated)
        {
            ref var source = ref MemoryMarshal.GetReference(input);
            ref var destination = ref MemoryMarshal.GetReference(output);
            for (; offset <= output.Length - Vector128<byte>.Count; offset += Vector128<byte>.Count)
            {
                var block = Vector128.LoadUnsafe(in source, (nuint)offset);
                Vector128.Shuffle(block, RedBlueIndices).StoreUnsafe(ref destination, (nuint)offset);
                blocks |= block;
            }
        }

        var alpha = 0;
        for (; offset < output.Length; offset += ImageSize.PixelBytes)
        {
            var pixel = input[offset..];
            var sample = pixel[AlphaChannel];
            WritePixel(pixel, output[offset..], sample);
            alpha |= sample;
        }

        return alpha != 0 || (blocks & AlphaMask) != Vector128<byte>.Zero;
    }

    /// <summary>Expands a row of 16-bit or 32-bit bitfield words.</summary>
    /// <param name="input">The stored row.</param>
    /// <param name="output">The tightly packed output row.</param>
    /// <param name="rows">The bitmap storage layout.</param>
    private static void WriteBitfields(ReadOnlySpan<byte> input, Span<byte> output, in BitmapRows rows)
    {
        var bytes = rows.Header.Depth / WindowsIconBitmapLayout.BitsPerByte;
        var offset = 0;
        for (var x = 0; x < output.Length; x += ImageSize.PixelBytes)
        {
            var data = input[offset..];
            var word = bytes == sizeof(ushort) ? BinaryPrimitives.ReadUInt16LittleEndian(data) : BinaryPrimitives.ReadUInt32LittleEndian(data);
            rows.Layout.Channels.Write(word, output[x..]);
            offset += bytes;
        }
    }

    /// <summary>Writes a stored BGR color and the supplied alpha sample as RGBA.</summary>
    /// <param name="input">A BGR or BGRA pixel.</param>
    /// <param name="output">The output pixel.</param>
    /// <param name="alpha">The alpha sample to store.</param>
    private static void WritePixel(ReadOnlySpan<byte> input, Span<byte> output, byte alpha)
    {
        output[0] = input[ThirdChannel];
        output[1] = input[1];
        output[ThirdChannel] = input[0];
        output[AlphaChannel] = alpha;
    }

    /// <summary>Replaces implicit alpha with the legacy one-bit AND mask.</summary>
    /// <param name="mask">The stored AND mask.</param>
    /// <param name="destination">The output pixels with colors filled.</param>
    /// <param name="rows">The bitmap storage layout.</param>
    /// <param name="cancellationToken">Cancels mask application between rows.</param>
    /// <exception cref="InvalidDataException">The frame has no opacity mask.</exception>
    private static void ApplyMask(ReadOnlySpan<byte> mask, Span<byte> destination, in BitmapRows rows, CancellationToken cancellationToken)
    {
        if (rows.Layout.MaskStride == 0)
        {
            throw new InvalidDataException("The Windows image bitmap has neither stored alpha nor an opacity mask.");
        }

        var rowBytes = rows.Size.Width * ImageSize.PixelBytes;
        for (var y = 0; y < rows.Size.Height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var input = mask.Slice(rows.StoredRow(y) * rows.Layout.MaskStride, rows.Layout.MaskStride);
            var output = destination.Slice(y * rowBytes, rowBytes);
            WriteMask(input, output);
        }
    }

    /// <summary>Applies one mask row; background inversion has no straight-alpha representation.</summary>
    /// <param name="input">The stored mask row.</param>
    /// <param name="output">The tightly packed RGBA output row.</param>
    private static void WriteMask(ReadOnlySpan<byte> input, Span<byte> output)
    {
        const int HighBit = WindowsIconBitmapLayout.BitsPerByte - 1;
        var pixel = 0;
        for (var x = AlphaChannel; x < output.Length; x += ImageSize.PixelBytes)
        {
            var value = input[pixel / WindowsIconBitmapLayout.BitsPerByte] >> (HighBit - (pixel & HighBit));
            output[x] = (value & 1) == 0 ? byte.MaxValue : (byte)0;
            pixel++;
        }
    }

    /// <summary>The image dimensions and row ordering of a Windows bitmap.</summary>
    /// <param name="Size">The visible dimensions.</param>
    /// <param name="Header">The validated DIB header.</param>
    /// <param name="Layout">The validated source offsets and row widths.</param>
    private readonly record struct BitmapRows(ImageSize Size, WindowsIconBitmapHeader Header, WindowsIconBitmapLayout Layout)
    {
        /// <summary>Maps an output row to its position in a stored bitmap.</summary>
        /// <param name="y">The top-down row index.</param>
        /// <returns>The stored row index.</returns>
        internal int StoredRow(int y) => Header.TopDown ? y : Size.Height - 1 - y;
    }
}
