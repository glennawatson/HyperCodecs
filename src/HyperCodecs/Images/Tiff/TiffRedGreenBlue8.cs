// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Tiff;

/// <summary>Expands opaque 8-bit red-green-blue samples into red-green-blue-alpha pixels.</summary>
internal static class TiffRedGreenBlue8
{
    /// <summary>The number of red-green-blue components in the input.</summary>
    internal const int Components = 3;

    /// <summary>The number of source bytes converted per vector.</summary>
    private const int RedGreenBlueGroup = 12;

    /// <summary>The lane map for four red-green-blue pixels, with zero in each alpha lane.</summary>
    private static readonly Vector128<byte> RedGreenBlueAlphaShuffle =
        Vector128.Create((byte)0x00, 0x01, 0x02, 0x80, 0x03, 0x04, 0x05, 0x80, 0x06, 0x07, 0x08, 0x80, 0x09, 0x0A, 0x0B, 0x80);

    /// <summary>Sets the alpha lanes of four red-green-blue-alpha pixels to fully opaque.</summary>
    private static readonly Vector128<byte> Opaque =
        Vector128.Create((byte)0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00, 0x00, 0xFF);

    /// <summary>Expands contiguous red-green-blue triples using SIMD with a scalar tail.</summary>
    /// <param name="source">The RGB8 row bytes.</param>
    /// <param name="output">Space for the same row in RGBA8.</param>
    internal static void Expand(ReadOnlySpan<byte> source, Span<byte> output)
    {
        if (Vector128.IsHardwareAccelerated)
        {
            var width = Vector128<byte>.Count;
            while (source.Length >= width)
            {
                var redGreenBlue = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(source));
                var redGreenBlueAlpha = Vector128.Shuffle(redGreenBlue, RedGreenBlueAlphaShuffle) | Opaque;
                redGreenBlueAlpha.StoreUnsafe(ref MemoryMarshal.GetReference(output));
                source = source[RedGreenBlueGroup..];
                output = output[width..];
            }
        }

        while (!source.IsEmpty)
        {
            source[..Components].CopyTo(output);
            output[Components] = byte.MaxValue;
            source = source[Components..];
            output = output[ImageSize.PixelBytes..];
        }
    }
}
