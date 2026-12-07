// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace HyperCodecs.Images.Bmp;

/// <summary>Decodes the encoded and absolute modes of RLE4 and RLE8 bitmaps.</summary>
internal static class BmpRunLengths
{
    /// <summary>Writes bottom-up RLE rows to a top-down RGBA buffer.</summary>
    /// <param name="source">The bounded compressed pixel payload.</param>
    /// <param name="destination">The packed RGBA output.</param>
    /// <param name="header">The validated bitmap format.</param>
    /// <param name="palette">The non-empty colour table.</param>
    /// <param name="cancellationToken">Cancels run decoding.</param>
    /// <exception cref="InvalidDataException">The command stream has no end-of-bitmap escape.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Decode(ReadOnlySpan<byte> source, Span<byte> destination, BmpHeader header, ReadOnlySpan<uint> palette, CancellationToken cancellationToken) =>
        Decode(source, destination, header, palette, rgb: false, cancellationToken);

    /// <summary>Writes bottom-up RLE runs to packed top-down RGB or RGBA.</summary>
    /// <param name="source">The bounded compressed pixel payload.</param>
    /// <param name="destination">The packed output buffer.</param>
    /// <param name="header">The validated bitmap format.</param>
    /// <param name="palette">The non-empty colour table.</param>
    /// <param name="rgb">Whether to write three rather than four bytes per pixel.</param>
    /// <param name="cancellationToken">Cancels run decoding.</param>
    internal static void Decode(ReadOnlySpan<byte> source, Span<byte> destination, BmpHeader header, ReadOnlySpan<uint> palette, bool rgb, CancellationToken cancellationToken)
    {
        var nibbles = header.Compression == BmpCompression.Rle4;
        var pixelBytes = rgb ? PackedRgbSamples.PixelBytes : ImageSize.PixelBytes;
        cancellationToken.ThrowIfCancellationRequested();
        var vectors = rgb ? BmpPaletteVectors.Create(palette) : default;
        if (!rgb)
        {
            Fill(destination, palette[0], palette[0], rgb: false);
        }

        var nextPixel = 0;
        var reader = new BmpRleReader(source, header.Size, nibbles);
        while (reader.TryRead(out var run, cancellationToken))
        {
            if (rgb)
            {
                var runPixel = ((header.Size.Height - 1 - run.Row) * header.Size.Width) + run.Column;
                if (runPixel > nextPixel)
                {
                    BmpRleBackground.Fill(destination, header.Size, nextPixel, runPixel, palette[0]);
                }

                nextPixel = runPixel + run.Count;
            }

            var start = ((run.Row * header.Size.Width) + run.Column) * pixelBytes;
            var output = destination.Slice(start, run.Count * pixelBytes);
            WriteRun(output, in run, palette, in vectors, nibbles, rgb);
        }

        if (rgb && nextPixel < destination.Length / PackedRgbSamples.PixelBytes)
        {
            BmpRleBackground.Fill(destination, header.Size, nextPixel, destination.Length / PackedRgbSamples.PixelBytes, palette[0]);
        }
    }

    /// <summary>Expands an encoded or absolute run into the selected pixel layout.</summary>
    /// <param name="output">The exact pixel span covered by the run.</param>
    /// <param name="run">The checked packet.</param>
    /// <param name="palette">The colour table.</param>
    /// <param name="vectors">The byte-shuffle lookup tables for a small palette.</param>
    /// <param name="nibbles">Whether the file packs two indices per byte.</param>
    /// <param name="rgb">Whether to omit the opacity byte.</param>
    private static void WriteRun(Span<byte> output, scoped in BmpRleRun run, ReadOnlySpan<uint> palette, in BmpPaletteVectors vectors, bool nibbles, bool rgb)
    {
        if (run.Literal.IsEmpty)
        {
            var first = BmpPalette.Lookup(palette, nibbles ? BmpRows.Nibble(run.Pattern, 0) : run.Pattern);
            var next = nibbles && run.Count > 1 ? BmpPalette.Lookup(palette, BmpRows.Nibble(run.Pattern, 1)) : first;
            Fill(output, first, next, rgb);
            return;
        }

        if (rgb)
        {
            var depth = nibbles ? BmpHeader.NibbleDepth : BmpHeader.IndexDepth;
            BmpRgbRows.WriteIndexed(run.Literal, output, depth, palette, in vectors);
        }
        else
        {
            WriteAbsolute(run.Literal, output, palette, nibbles);
        }
    }

    /// <summary>Alternates the two colours in an encoded run.</summary>
    /// <param name="output">The packed output span for the run.</param>
    /// <param name="first">The colour of even positions.</param>
    /// <param name="next">The colour of odd positions.</param>
    /// <param name="rgb">Whether to write packed RGB24.</param>
    private static void Fill(Span<byte> output, uint first, uint next, bool rgb)
    {
        if (rgb)
        {
            BmpRgbRows.Fill(output, first, next);
            return;
        }

        if (first == next)
        {
            MemoryMarshal.Cast<byte, uint>(output).Fill(BitConverter.IsLittleEndian ? first : BinaryPrimitives.ReverseEndianness(first));
            return;
        }

        var pixels = output.Length / ImageSize.PixelBytes;
        for (var i = 0; i < pixels; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(output[(i * ImageSize.PixelBytes)..], (i & 1) == 0 ? first : next);
        }
    }

    /// <summary>Writes every index stored in a literal run.</summary>
    /// <param name="source">The complete, unpadded run.</param>
    /// <param name="output">The RGBA output span for the run.</param>
    /// <param name="palette">The bitmap colour table.</param>
    /// <param name="nibbles">Whether the source packs two indices per byte.</param>
    private static void WriteAbsolute(ReadOnlySpan<byte> source, Span<byte> output, ReadOnlySpan<uint> palette, bool nibbles)
    {
        var pixels = output.Length / ImageSize.PixelBytes;
        for (var i = 0; i < pixels; i++)
        {
            var index = nibbles ? BmpRows.Nibble(source[i / BmpRows.NibblesPerByte], i) : source[i];
            BinaryPrimitives.WriteUInt32LittleEndian(output[(i * ImageSize.PixelBytes)..], BmpPalette.Lookup(palette, index));
        }
    }
}
