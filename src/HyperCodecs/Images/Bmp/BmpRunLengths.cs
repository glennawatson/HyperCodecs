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
    /// <summary>Writes bottom-up run-length rows to a top-down RGBA buffer.</summary>
    /// <param name="source">The bounded compressed pixel payload.</param>
    /// <param name="destination">The packed RGBA output.</param>
    /// <param name="header">The validated bitmap format.</param>
    /// <param name="palette">The non-empty colour table.</param>
    /// <param name="cancellationToken">Cancels run decoding.</param>
    /// <exception cref="InvalidDataException">The command stream has no end-of-bitmap escape.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Decode(ReadOnlySpan<byte> source, Span<byte> destination, BmpHeader header, ReadOnlySpan<uint> palette, CancellationToken cancellationToken) =>
        Decode(source, destination, header, palette, redGreenBlue: false, cancellationToken);

    /// <summary>Writes bottom-up run-length runs to packed top-down RGB or RGBA.</summary>
    /// <param name="source">The bounded compressed pixel payload.</param>
    /// <param name="destination">The packed output buffer.</param>
    /// <param name="header">The validated bitmap format.</param>
    /// <param name="palette">The non-empty colour table.</param>
    /// <param name="redGreenBlue">Whether to write three rather than four bytes per pixel.</param>
    /// <param name="cancellationToken">Cancels run decoding.</param>
    internal static void Decode(ReadOnlySpan<byte> source, Span<byte> destination, BmpHeader header, ReadOnlySpan<uint> palette, bool redGreenBlue, CancellationToken cancellationToken)
    {
        var nibbles = header.Compression == BmpCompression.RunLength4;
        var pixelBytes = redGreenBlue ? PackedRedGreenBlueSamples.PixelBytes : ImageSize.PixelBytes;
        cancellationToken.ThrowIfCancellationRequested();
        var vectors = redGreenBlue ? BmpPaletteVectors.Create(palette) : default;
        if (!redGreenBlue)
        {
            Fill(destination, palette[0], palette[0], redGreenBlue: false);
        }

        var nextPixel = 0;
        var reader = new BmpRunLengthReader(source, header.Size, nibbles);
        while (reader.TryRead(out var run, cancellationToken))
        {
            if (redGreenBlue)
            {
                var runPixel = ((header.Size.Height - 1 - run.Row) * header.Size.Width) + run.Column;
                if (runPixel > nextPixel)
                {
                    BmpRunLengthBackground.Fill(destination, header.Size, nextPixel, runPixel, palette[0]);
                }

                nextPixel = runPixel + run.Count;
            }

            var start = ((run.Row * header.Size.Width) + run.Column) * pixelBytes;
            var output = destination.Slice(start, run.Count * pixelBytes);
            WriteRun(output, in run, palette, in vectors, nibbles, redGreenBlue);
        }

        if (redGreenBlue && nextPixel < destination.Length / PackedRedGreenBlueSamples.PixelBytes)
        {
            BmpRunLengthBackground.Fill(destination, header.Size, nextPixel, destination.Length / PackedRedGreenBlueSamples.PixelBytes, palette[0]);
        }
    }

    /// <summary>Expands an encoded or absolute run into the selected pixel layout.</summary>
    /// <param name="output">The exact pixel span covered by the run.</param>
    /// <param name="run">The checked packet.</param>
    /// <param name="palette">The colour table.</param>
    /// <param name="vectors">The byte-shuffle lookup tables for a small palette.</param>
    /// <param name="nibbles">Whether the file packs two indices per byte.</param>
    /// <param name="redGreenBlue">Whether to omit the opacity byte.</param>
    private static void WriteRun(Span<byte> output, scoped in BmpRunLengthRun run, ReadOnlySpan<uint> palette, in BmpPaletteVectors vectors, bool nibbles, bool redGreenBlue)
    {
        if (run.Literal.IsEmpty)
        {
            var first = BmpPalette.Lookup(palette, nibbles ? BmpRows.Nibble(run.Pattern, 0) : run.Pattern);
            var next = nibbles && run.Count > 1 ? BmpPalette.Lookup(palette, BmpRows.Nibble(run.Pattern, 1)) : first;
            Fill(output, first, next, redGreenBlue);
            return;
        }

        if (redGreenBlue)
        {
            var depth = nibbles ? BmpHeader.NibbleDepth : BmpHeader.IndexDepth;
            BmpRedGreenBlueRows.WriteIndexed(run.Literal, output, depth, palette, in vectors);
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
    /// <param name="redGreenBlue">Whether to write packed RGB24.</param>
    private static void Fill(Span<byte> output, uint first, uint next, bool redGreenBlue)
    {
        if (redGreenBlue)
        {
            BmpRedGreenBlueRows.Fill(output, first, next);
            return;
        }

        if (first == next)
        {
            MemoryMarshal.Cast<byte, uint>(output).Fill(NativeWords.Reorder(first));
            return;
        }

        var pixels = output.Length / ImageSize.PixelBytes;
        for (var index = 0; index < pixels; index++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(output[(index * ImageSize.PixelBytes)..], (index & 1) == 0 ? first : next);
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
        for (var pixelIndex = 0; pixelIndex < pixels; pixelIndex++)
        {
            var index = nibbles ? BmpRows.Nibble(source[pixelIndex / BmpRows.NibblesPerByte], pixelIndex) : source[pixelIndex];
            BinaryPrimitives.WriteUInt32LittleEndian(output[(pixelIndex * ImageSize.PixelBytes)..], BmpPalette.Lookup(palette, index));
        }
    }
}
