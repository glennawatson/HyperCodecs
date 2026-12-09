// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Bmp;

/// <summary>Converts BMP byte-oriented colour rows to opaque RGBA.</summary>
internal static class BmpBlueGreenRedRows
{
    /// <summary>The number of bytes per 24-bit pixel.</summary>
    internal const int BlueGreenRedBytes = 3;

    /// <summary>Reorders four BGR triples and clears their alpha bytes.</summary>
    private static readonly Vector128<byte> BlueGreenRedIndices =
        Vector128.Create((byte)0x02, 0x01, 0x00, 0xFF, 0x05, 0x04, 0x03, 0xFF, 0x08, 0x07, 0x06, 0xFF, 0x0B, 0x0A, 0x09, 0xFF);

    /// <summary>Reorders four BGRX pixels and clears their reserved bytes.</summary>
    private static readonly Vector128<byte> BlueGreenRedUnusedIndices =
        Vector128.Create((byte)0x02, 0x01, 0x00, 0xFF, 0x06, 0x05, 0x04, 0xFF, 0x0A, 0x09, 0x08, 0xFF, 0x0E, 0x0D, 0x0C, 0xFF);

    /// <summary>Sets the opacity byte of four RGBA pixels.</summary>
    private static readonly Vector128<byte> Opaque =
        Vector128.Create((byte)0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0xFF);

    /// <summary>Gets whether the runtime implements byte shuffles in hardware.</summary>
    internal static bool IsShuffleAccelerated => Vector128.IsHardwareAccelerated;

    /// <summary>Converts a 24-bit BGR or 32-bit BGRX scanline without using its padding as pixels.</summary>
    /// <param name="source">The stored row including padding.</param>
    /// <param name="destination">The packed RGBA row, without padding.</param>
    /// <param name="stride">The source bytes per pixel.</param>
    /// <param name="vectorize">Whether hardware byte shuffles are available and enabled.</param>
    internal static void Decode(ReadOnlySpan<byte> source, Span<byte> destination, int stride, bool vectorize)
    {
        if (vectorize)
        {
            var indices = stride == BlueGreenRedBytes ? BlueGreenRedIndices : BlueGreenRedUnusedIndices;
            var consumed = Vector128<uint>.Count * stride;
            while (source.Length >= Vector128<byte>.Count && destination.Length >= Vector128<byte>.Count)
            {
                var blueGreenRed = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(source));
                var redGreenBlueAlpha = Vector128.Shuffle(blueGreenRed, indices) | Opaque;
                redGreenBlueAlpha.StoreUnsafe(ref MemoryMarshal.GetReference(destination));
                source = source[consumed..];
                destination = destination[Vector128<byte>.Count..];
            }
        }

        while (!destination.IsEmpty)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(destination, BmpPalette.ReadBlueGreenRed(source));
            source = source[stride..];
            destination = destination[ImageSize.PixelBytes..];
        }
    }
}
