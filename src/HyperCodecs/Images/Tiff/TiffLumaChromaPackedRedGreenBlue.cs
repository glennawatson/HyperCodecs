// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Tiff;

/// <summary>Converts full-resolution interleaved TIFF luma-chroma without staging the sample rows.</summary>
internal static class TiffLumaChromaPackedRedGreenBlue
{
    /// <summary>The source position of red chroma.</summary>
    private const int RedChroma = 2;

    /// <summary>Four luma codes widened to unsigned 32-bit lanes.</summary>
    private static readonly Vector128<byte> LumaLanes =
        Vector128.Create((byte)0x00, 0x80, 0x80, 0x80, 0x03, 0x80, 0x80, 0x80, 0x06, 0x80, 0x80, 0x80, 0x09, 0x80, 0x80, 0x80);

    /// <summary>Four blue chroma codes widened to unsigned 32-bit lanes.</summary>
    private static readonly Vector128<byte> ChromaBlueLanes =
        Vector128.Create((byte)0x01, 0x80, 0x80, 0x80, 0x04, 0x80, 0x80, 0x80, 0x07, 0x80, 0x80, 0x80, 0x0A, 0x80, 0x80, 0x80);

    /// <summary>Four red chroma codes widened to unsigned 32-bit lanes.</summary>
    private static readonly Vector128<byte> ChromaRedLanes =
        Vector128.Create((byte)0x02, 0x80, 0x80, 0x80, 0x05, 0x80, 0x80, 0x80, 0x08, 0x80, 0x80, 0x80, 0x0B, 0x80, 0x80, 0x80);

    /// <summary>Converts one packed row, using four pixels per vector where supported.</summary>
    /// <param name="source">A row of interleaved luma-chroma triples.</param>
    /// <param name="output">The corresponding red-green-blue-alpha row.</param>
    /// <param name="matrix">The page's coding ranges and transform.</param>
    internal static void ConvertRow(ReadOnlySpan<byte> source, Span<byte> output, in TiffLumaChromaMatrix matrix)
    {
        if (Vector128.IsHardwareAccelerated)
        {
            var processed = WriteVectors(source, output, matrix);
            source = source[(processed * TiffRedGreenBlue8.Components)..];
            output = output[(processed * ImageSize.PixelBytes)..];
        }

        while (!source.IsEmpty)
        {
            TiffLumaChromaMatrix.Write(matrix, source[0], source[1], source[RedChroma], output);
            source = source[TiffRedGreenBlue8.Components..];
            output = output[ImageSize.PixelBytes..];
        }
    }

    /// <summary>Loads interleaved triples and packs four converted pixels into each vector store.</summary>
    /// <param name="source">The packed luma-chroma samples.</param>
    /// <param name="output">The packed red-green-blue-alpha bytes.</param>
    /// <param name="matrix">The shared per-page transform.</param>
    /// <returns>The number of pixels stored.</returns>
    private static int WriteVectors(ReadOnlySpan<byte> source, Span<byte> output, in TiffLumaChromaMatrix matrix)
    {
        var colors = TiffLumaChromaColorVectors.Create(matrix);
        var offset = 0;
        var written = 0;
        var pixelCount = Vector128<uint>.Count;
        while (offset <= source.Length - Vector128<byte>.Count)
        {
            var bytes = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(source), (nuint)offset);
            var y = Vector128.ConvertToSingle(Vector128.Shuffle(bytes, LumaLanes).AsInt32());
            var chromaBlue = Vector128.ConvertToSingle(Vector128.Shuffle(bytes, ChromaBlueLanes).AsInt32());
            var chromaRed = Vector128.ConvertToSingle(Vector128.Shuffle(bytes, ChromaRedLanes).AsInt32());
            var redGreenBlueAlpha = TiffLumaChromaColorVectors.Pack(colors, y, chromaBlue, chromaRed);
            redGreenBlueAlpha.StoreUnsafe(ref MemoryMarshal.GetReference(output), (nuint)(written * ImageSize.PixelBytes));
            offset += pixelCount * TiffRedGreenBlue8.Components;
            written += pixelCount;
        }

        return written;
    }
}
