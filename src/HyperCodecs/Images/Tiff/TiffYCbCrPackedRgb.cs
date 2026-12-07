// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Tiff;

/// <summary>Converts full-resolution interleaved TIFF YCbCr without staging the sample rows.</summary>
internal static class TiffYCbCrPackedRgb
{
    /// <summary>The source position of Cr.</summary>
    private const int RedChroma = 2;

    /// <summary>Four luma codes widened to unsigned 32-bit lanes.</summary>
    private static readonly Vector128<byte> LumaLanes =
        Vector128.Create((byte)0x00, 0x80, 0x80, 0x80, 0x03, 0x80, 0x80, 0x80, 0x06, 0x80, 0x80, 0x80, 0x09, 0x80, 0x80, 0x80);

    /// <summary>Four blue chroma codes widened to unsigned 32-bit lanes.</summary>
    private static readonly Vector128<byte> CbLanes =
        Vector128.Create((byte)0x01, 0x80, 0x80, 0x80, 0x04, 0x80, 0x80, 0x80, 0x07, 0x80, 0x80, 0x80, 0x0A, 0x80, 0x80, 0x80);

    /// <summary>Four red chroma codes widened to unsigned 32-bit lanes.</summary>
    private static readonly Vector128<byte> CrLanes =
        Vector128.Create((byte)0x02, 0x80, 0x80, 0x80, 0x05, 0x80, 0x80, 0x80, 0x08, 0x80, 0x80, 0x80, 0x0B, 0x80, 0x80, 0x80);

    /// <summary>Converts one packed row, using four pixels per vector where supported.</summary>
    /// <param name="source">A row of interleaved YCbCr triples.</param>
    /// <param name="output">The corresponding RGBA row.</param>
    /// <param name="matrix">The page's coding ranges and transform.</param>
    internal static void ConvertRow(ReadOnlySpan<byte> source, Span<byte> output, in TiffYCbCrMatrix matrix)
    {
        if (Vector128.IsHardwareAccelerated && BitConverter.IsLittleEndian)
        {
            var processed = WriteVectors(source, output, matrix);
            source = source[(processed * TiffRgb8.Components)..];
            output = output[(processed * ImageSize.PixelBytes)..];
        }

        while (!source.IsEmpty)
        {
            TiffYCbCrMatrix.Write(matrix, source[0], source[1], source[RedChroma], output);
            source = source[TiffRgb8.Components..];
            output = output[ImageSize.PixelBytes..];
        }
    }

    /// <summary>Loads interleaved triples and packs four converted pixels into each vector store.</summary>
    /// <param name="source">The packed YCbCr samples.</param>
    /// <param name="output">The packed RGBA bytes.</param>
    /// <param name="matrix">The shared per-page transform.</param>
    /// <returns>The number of pixels stored.</returns>
    private static int WriteVectors(ReadOnlySpan<byte> source, Span<byte> output, in TiffYCbCrMatrix matrix)
    {
        var colors = TiffYCbCrColorVectors.Create(matrix);
        var offset = 0;
        var written = 0;
        var pixelCount = Vector128<uint>.Count;
        while (offset <= source.Length - Vector128<byte>.Count)
        {
            var bytes = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(source), (nuint)offset);
            var y = Vector128.ConvertToSingle(Vector128.Shuffle(bytes, LumaLanes).AsInt32());
            var cb = Vector128.ConvertToSingle(Vector128.Shuffle(bytes, CbLanes).AsInt32());
            var cr = Vector128.ConvertToSingle(Vector128.Shuffle(bytes, CrLanes).AsInt32());
            var rgba = TiffYCbCrColorVectors.Pack(colors, y, cb, cr);
            rgba.StoreUnsafe(ref MemoryMarshal.GetReference(output), (nuint)(written * ImageSize.PixelBytes));
            offset += pixelCount * TiffRgb8.Components;
            written += pixelCount;
        }

        return written;
    }
}
