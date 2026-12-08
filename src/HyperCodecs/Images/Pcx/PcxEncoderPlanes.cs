// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Pcx;

/// <summary>Separates the visible RGB samples into the three PCX scanline planes.</summary>
internal static class PcxEncoderPlanes
{
    /// <summary>The offset of the blue sample in each RGBA pixel and the index of the blue plane.</summary>
    private const int Blue = PcxHeader.RedGreenBluePlanes - 1;

    /// <summary>The number of pixels in a vector of packed RGBA samples.</summary>
    private const int PixelsPerVector = sizeof(uint);

    /// <summary>Groups four pixels into consecutive red, green and blue samples.</summary>
    private static readonly Vector128<byte> SampleOrder =
        Vector128.Create((byte)0x00, 0x04, 0x08, 0x0C, 0x01, 0x05, 0x09, 0x0D, 0x02, 0x06, 0x0A, 0x0E, 0xFF, 0xFF, 0xFF, 0xFF);

    /// <summary>Writes visible row samples, leaving per-plane padding untouched.</summary>
    /// <param name="pixels">The exact packed RGBA8 input row.</param>
    /// <param name="destination">The consecutive padded RGB planes.</param>
    /// <param name="stride">The byte count of one plane including padding.</param>
    /// <param name="vectorize">Whether to enable the SIMD path before the scalar tail.</param>
    internal static void Write(ReadOnlySpan<byte> pixels, Span<byte> destination, int stride, bool vectorize)
    {
        var width = pixels.Length / ImageSize.PixelBytes;
        var red = destination[..width];
        var green = destination.Slice(stride, width);
        var blue = destination.Slice(Blue * stride, width);
        var index = 0;
        if (vectorize)
        {
            for (; index <= width - PixelsPerVector; index += PixelsPerVector)
            {
                var packed = Vector128.Create(pixels[(index * ImageSize.PixelBytes)..]);
                var samples = Vector128.Shuffle(packed, SampleOrder).AsUInt32();
                MemoryMarshal.Write(red[index..], samples.GetElement(0));
                MemoryMarshal.Write(green[index..], samples.GetElement(1));
                MemoryMarshal.Write(blue[index..], samples.GetElement(Blue));
            }
        }

        for (; index < width; index++)
        {
            var pixel = pixels[(index * ImageSize.PixelBytes)..];
            red[index] = pixel[0];
            green[index] = pixel[1];
            blue[index] = pixel[Blue];
        }
    }
}
