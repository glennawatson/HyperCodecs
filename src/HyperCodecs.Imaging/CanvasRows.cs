// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Imaging;

/// <summary>Row operations that put a solid colour beneath premultiplied pixels.</summary>
internal static class CanvasRows
{
    /// <summary>Puts a colour beneath each pixel: the pixel plus the colour scaled by the pixel's transparency.</summary>
    /// <param name="row">The row's bytes, changed in place.</param>
    /// <param name="word">The premultiplied colour.</param>
    internal static void Under(Span<byte> row, uint word)
    {
        ref var start = ref MemoryMarshal.GetReference(row);
        var index = 0;
        if (Vector256.IsHardwareAccelerated)
        {
            var colour = Vector256.Create(word).AsByte();
            for (; index <= row.Length - Vector256<byte>.Count; index += Vector256<byte>.Count)
            {
                var pixels = Vector256.LoadUnsafe(ref start, (nuint)index);
                var inverse = Vector256<byte>.AllBitsSet - Vector256.Shuffle(pixels, FramePixel.AlphaBroadcast256);
                (pixels + ByteScale.Multiply(colour, inverse)).StoreUnsafe(ref start, (nuint)index);
            }
        }

        if (Vector128.IsHardwareAccelerated)
        {
            var colour = Vector128.Create(word).AsByte();
            for (; index <= row.Length - Vector128<byte>.Count; index += Vector128<byte>.Count)
            {
                var pixels = Vector128.LoadUnsafe(ref start, (nuint)index);
                var inverse = Vector128<byte>.AllBitsSet - Vector128.Shuffle(pixels, FramePixel.AlphaBroadcast);
                (pixels + ByteScale.Multiply(colour, inverse)).StoreUnsafe(ref start, (nuint)index);
            }
        }

        Span<byte> colourBytes = stackalloc byte[FramePixel.Bytes];
        MemoryMarshal.Write(colourBytes, word);
        for (; index < row.Length; index += FramePixel.Bytes)
        {
            var inverse = byte.MaxValue - row[index + FramePixel.AlphaIndex];
            for (var channel = 0; channel < FramePixel.Bytes; channel++)
            {
                row[index + channel] = (byte)(row[index + channel] + ByteScale.DivideBy255(colourBytes[channel] * inverse));
            }
        }
    }
}
