// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.SunRaster;

/// <summary>Shuffles four Sun rasterfile truecolour pixels into RGBA8.</summary>
internal static class SunRasterColorVectors
{
    /// <summary>The shuffle clears each alpha lane before the opaque mask is applied.</summary>
    private const byte ZeroLane = 0xFF;

    /// <summary>Reorders RGB triples and fills alpha lanes with zero.</summary>
    private static readonly Vector128<byte> RedGreenBlue = Vector128.Create((byte)0x00, 0x01, 0x02, ZeroLane, 0x03, 0x04, 0x05, ZeroLane, 0x06, 0x07, 0x08, ZeroLane, 0x09, 0x0A, 0x0B, ZeroLane);

    /// <summary>Reorders BGR triples and fills alpha lanes with zero.</summary>
    private static readonly Vector128<byte> BlueGreenRed = Vector128.Create((byte)0x02, 0x01, 0x00, ZeroLane, 0x05, 0x04, 0x03, ZeroLane, 0x08, 0x07, 0x06, ZeroLane, 0x0B, 0x0A, 0x09, ZeroLane);

    /// <summary>Drops the leading spare bytes and preserves RGB channel order.</summary>
    private static readonly Vector128<byte> UnusedRedGreenBlue = Vector128.Create((byte)0x01, 0x02, 0x03, ZeroLane, 0x05, 0x06, 0x07, ZeroLane, 0x09, 0x0A, 0x0B, ZeroLane, 0x0D, 0x0E, 0x0F, ZeroLane);

    /// <summary>Drops the leading spare bytes and switches BGR to RGB.</summary>
    private static readonly Vector128<byte> UnusedBlueGreenRed = Vector128.Create((byte)0x03, 0x02, 0x01, ZeroLane, 0x07, 0x06, 0x05, ZeroLane, 0x0B, 0x0A, 0x09, ZeroLane, 0x0F, 0x0E, 0x0D, ZeroLane);

    /// <summary>Sets every output alpha byte to 255.</summary>
    private static readonly Vector128<byte> Opaque = Vector128.Create((byte)0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0xFF);

    /// <summary>Processes complete vector batches without reading outside the source scanline.</summary>
    /// <param name="source">The stored scanline.</param>
    /// <param name="destination">The packed pixels for that scanline.</param>
    /// <param name="pixelBytes">The stored bytes per pixel.</param>
    /// <param name="redFirst">Whether the first colour byte is red.</param>
    /// <returns>The number of pixels written before the scalar tail.</returns>
    internal static int Convert(ReadOnlySpan<byte> source, Span<uint> destination, int pixelBytes, bool redFirst)
    {
        var indices = GetIndices(pixelBytes, redFirst);
        var pixelsPerVector = Vector128<uint>.Count;
        var inputStep = pixelsPerVector * pixelBytes;
        var output = MemoryMarshal.AsBytes(destination);
        var inputBytes = 0;
        var outputBytes = 0;

        // A 24-bit batch consumes 12 bytes, but a vector load must fit all 16 bytes in the row.
        while (source.Length - inputBytes >= Vector128<byte>.Count && output.Length - outputBytes >= Vector128<byte>.Count)
        {
            var pixels = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(source), (nuint)inputBytes);
            var redGreenBlueAlpha = Vector128.Shuffle(pixels, indices) | Opaque;
            redGreenBlueAlpha.StoreUnsafe(ref MemoryMarshal.GetReference(output), (nuint)outputBytes);
            inputBytes += inputStep;
            outputBytes += Vector128<byte>.Count;
        }

        return outputBytes / sizeof(uint);
    }

    /// <summary>Gets the shuffle for the channel order and source pixel size.</summary>
    /// <param name="pixelBytes">The stored bytes per pixel.</param>
    /// <param name="redFirst">Whether the first colour byte is red.</param>
    /// <returns>The indices of source colour bytes in RGBA order.</returns>
    private static Vector128<byte> GetIndices(int pixelBytes, bool redFirst)
    {
        if (pixelBytes == SunRasterHeader.ColorPlanes)
        {
            return redFirst ? RedGreenBlue : BlueGreenRed;
        }

        return redFirst ? UnusedRedGreenBlue : UnusedBlueGreenRed;
    }
}
