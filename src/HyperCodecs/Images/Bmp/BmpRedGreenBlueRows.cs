// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using HyperCodecs.Compat;

namespace HyperCodecs.Images.Bmp;

/// <summary>Writes RGB24 directly from BMP byte triples or palette indices.</summary>
internal static class BmpRedGreenBlueRows
{
    /// <summary>The number of RGB bytes produced by each palette block.</summary>
    private const int BlockBytes = ImageSize.PixelBytes * PackedRedGreenBlueSamples.PixelBytes;

    /// <summary>Reverses the channel order of four consecutive BGR triples.</summary>
    private static readonly Vector128<byte> BlueGreenRedIndices =
        Vector128.Create((byte)0x02, 0x01, 0x00, 0x05, 0x04, 0x03, 0x08, 0x07, 0x06, 0x0B, 0x0A, 0x09, 0xFF, 0xFF, 0xFF, 0xFF);

    /// <summary>Reverses channel order without storing alpha or row padding.</summary>
    /// <param name="source">The stored BGR triples and row padding.</param>
    /// <param name="output">The exact RGB24 row.</param>
    internal static void WriteBlueGreenRed(ReadOnlySpan<byte> source, Span<byte> output)
    {
        if (BmpBlueGreenRedRows.IsShuffleAccelerated)
        {
            // The last four bytes of each store are overwritten by later pixels in the same row.
            while (output.Length >= Vector128<byte>.Count)
            {
                var blueGreenRed = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(source));
                Vector128.Shuffle(blueGreenRed, BlueGreenRedIndices).StoreUnsafe(ref MemoryMarshal.GetReference(output));
                source = source[BlockBytes..];
                output = output[BlockBytes..];
            }
        }

        while (!output.IsEmpty)
        {
            output[0] = source[BmpPalette.RedByte];
            output[1] = source[1];
            output[BmpPalette.RedByte] = source[0];
            source = source[PackedRedGreenBlueSamples.PixelBytes..];
            output = output[PackedRedGreenBlueSamples.PixelBytes..];
        }
    }

    /// <summary>Expands the supplied number of indices without decoding trailing row bits.</summary>
    /// <param name="source">The packed index bytes for a scanline or literal run.</param>
    /// <param name="output">The exact RGB24 pixels to write.</param>
    /// <param name="depth">The number of bits per index.</param>
    /// <param name="palette">The validated colour table.</param>
    /// <param name="vectors">The byte-shuffle lookup tables, if available.</param>
    internal static void WriteIndexed(ReadOnlySpan<byte> source, Span<byte> output, int depth, ReadOnlySpan<uint> palette, in BmpPaletteVectors vectors)
    {
        if (vectors.Entries != 0 && depth != BmpHeader.MonochromeDepth)
        {
            var width = Vector128<byte>.Count;
            var packed = depth == BmpHeader.NibbleDepth;
            var inputBytes = packed ? width / BmpRows.NibblesPerByte : width;
            var outputBytes = width * PackedRedGreenBlueSamples.PixelBytes;
            while (output.Length >= outputBytes)
            {
                var indices = ReadVector(source, packed);
                WriteVector(indices, output, in vectors);
                source = source[inputBytes..];
                output = output[outputBytes..];
            }
        }

        for (var index = 0; !output.IsEmpty; index++)
        {
            var color = BmpPalette.Lookup(palette, BmpRows.ReadIndex(source, depth, index));
            WritePixel(color, output);
            output = output[PackedRedGreenBlueSamples.PixelBytes..];
        }
    }

    /// <summary>Fills an RGB24 run with one colour or with two alternating colours.</summary>
    /// <param name="output">The exact RGB24 pixels to write.</param>
    /// <param name="first">The even-position RGBA colour.</param>
    /// <param name="next">The odd-position RGBA colour.</param>
    internal static void Fill(Span<byte> output, uint first, uint next)
    {
        if (first == next && (byte)first == (byte)(first >> BmpHeader.IndexDepth) && (byte)first == (byte)(first >> BmpHeader.WordDepth))
        {
            output.Fill((byte)first);
            return;
        }

        if (BmpBlueGreenRedRows.IsShuffleAccelerated)
        {
            var block = Vector128.Create(first, next, first, next).AsByte();
            while (output.Length >= BlockBytes)
            {
                PackedRedGreenBlueSamples.WriteBlock(block, output);
                output = output[BlockBytes..];
            }
        }

        for (var index = 0; !output.IsEmpty; index++)
        {
            WritePixel((index & 1) == 0 ? first : next, output);
            output = output[PackedRedGreenBlueSamples.PixelBytes..];
        }
    }

    /// <summary>Stores the colour components without touching the next pixel.</summary>
    /// <param name="redGreenBlueAlpha">The colour with red in the low byte.</param>
    /// <param name="output">At least one RGB24 pixel.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void WritePixel(uint redGreenBlueAlpha, Span<byte> output)
    {
        output[0] = (byte)redGreenBlueAlpha;
        output[1] = (byte)(redGreenBlueAlpha >> BmpHeader.IndexDepth);
        output[BmpPalette.RedByte] = (byte)(redGreenBlueAlpha >> BmpHeader.WordDepth);
    }

    /// <summary>Loads sixteen byte indices, expanding high-first nibbles when needed.</summary>
    /// <param name="source">The packed index bytes.</param>
    /// <param name="packed">Whether the source stores two indices per byte.</param>
    /// <returns>The visible index bytes.</returns>
    private static Vector128<byte> ReadVector(ReadOnlySpan<byte> source, bool packed)
    {
        ref var first = ref MemoryMarshal.GetReference(source);
        if (!packed)
        {
            return Vector128.LoadUnsafe(ref first);
        }

        var vector = Vector128.Create(Vector64.LoadUnsafe(ref first), Vector64<byte>.Zero);
        var mask = Vector128.Create((byte)BmpRows.NibbleMask);
        var high = (vector.AsUInt16() >>> BmpHeader.NibbleDepth).AsByte() & mask;
        return VectorZip.LowerBytes(high, vector & mask);
    }

    /// <summary>Validates every index before gathering and interleaving the palette colours.</summary>
    /// <param name="indices">The sixteen visible indices.</param>
    /// <param name="output">The destination for the packed colours.</param>
    /// <param name="vectors">The byte-shuffle lookup tables.</param>
    /// <exception cref="InvalidDataException">An index refers past the palette.</exception>
    private static void WriteVector(Vector128<byte> indices, Span<byte> output, in BmpPaletteVectors vectors)
    {
        if (Vector128.GreaterThanOrEqualAny(indices, Vector128.Create((byte)vectors.Entries)))
        {
            throw BmpPalette.MissingEntry();
        }

        PackedRedGreenBlueSamples.WritePlanarBlock(
            Vector128.Shuffle(vectors.Red, indices),
            Vector128.Shuffle(vectors.Green, indices),
            Vector128.Shuffle(vectors.Blue, indices),
            output);
    }
}
