// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using HyperCodecs.Compat;

namespace HyperCodecs.Images.OpenExr;

/// <summary>Converts packed RGBA to planar associated OpenEXR FLOAT samples.</summary>
internal static class OpenExrEncoderSamples
{
    /// <summary>The packed green sample index.</summary>
    private const int Green = 1;

    /// <summary>The packed blue sample index.</summary>
    private const int Blue = 2;

    /// <summary>The packed alpha sample index.</summary>
    private const int Alpha = 3;

    /// <summary>The number of bits per channel in the packed byte input.</summary>
    private const int ChannelBits = 8;

    /// <summary>The multiplier that maps byte samples into the unit interval.</summary>
    private const float Scale = 1F / byte.MaxValue;

    /// <summary>Normalizes linear RGBA8 and associates RGB with alpha.</summary>
    /// <param name="pixels">The exact packed straight RGBA8 scanline.</param>
    /// <param name="destination">The exact planar FLOAT scanline.</param>
    internal static void WriteBytes(ReadOnlySpan<byte> pixels, Span<byte> destination)
    {
        var width = pixels.Length / ImageSize.PixelBytes;
        var planes = new OpenExrEncoderPlanes(destination, width);
        var start = Vector128.IsHardwareAccelerated && BitConverter.IsLittleEndian ? WriteByteBlocks(pixels, planes, width) : 0;
        for (var column = start; column < width; column++)
        {
            var offset = column * ImageSize.PixelBytes;
            var alpha = pixels[offset + Alpha] * Scale;
            var red = (pixels[offset] * Scale) * alpha;
            var green = (pixels[offset + Green] * Scale) * alpha;
            var blue = (pixels[offset + Blue] * Scale) * alpha;
            planes.WriteSample(column, red, green, blue, alpha);
        }
    }

    /// <summary>Transposes packed, associated FLOAT pixels without evaluating their samples.</summary>
    /// <param name="pixels">The exact packed FLOAT scanline.</param>
    /// <param name="destination">The exact planar FLOAT scanline.</param>
    internal static void WriteFloats(ReadOnlySpan<float> pixels, Span<byte> destination)
    {
        var width = pixels.Length / ImageSize.PixelBytes;
        var planes = new OpenExrEncoderPlanes(destination, width);
        var start = Vector128.IsHardwareAccelerated && BitConverter.IsLittleEndian ? WriteFloatBlocks(pixels, planes, width) : 0;
        for (var column = start; column < width; column++)
        {
            var offset = column * ImageSize.PixelBytes;
            planes.WriteSample(column, pixels[offset], pixels[offset + Green], pixels[offset + Blue], pixels[offset + Alpha]);
        }
    }

    /// <summary>Normalizes and associates complete four-pixel blocks of RGBA8 data.</summary>
    /// <param name="pixels">The packed scanline bytes.</param>
    /// <param name="planes">The destination plane layout.</param>
    /// <param name="width">The number of pixels in the scanline.</param>
    /// <returns>The index of the first scalar pixel.</returns>
    private static int WriteByteBlocks(ReadOnlySpan<byte> pixels, OpenExrEncoderPlanes planes, int width)
    {
        ref var input = ref MemoryMarshal.GetReference(pixels);
        var scale = Vector128.Create(Scale);
        var mask = Vector128.Create((uint)byte.MaxValue);
        var column = 0;
        for (; column <= width - Vector128<uint>.Count; column += Vector128<uint>.Count)
        {
            var samples = Vector128.LoadUnsafe(ref input, (nuint)(column * ImageSize.PixelBytes)).AsUInt32();
            var alpha = Vector128.ConvertToSingle(samples >> (Alpha * ChannelBits)) * scale;
            var red = (Vector128.ConvertToSingle(samples & mask) * scale) * alpha;
            var green = (Vector128.ConvertToSingle((samples >> (Green * ChannelBits)) & mask) * scale) * alpha;
            var blue = (Vector128.ConvertToSingle((samples >> (Blue * ChannelBits)) & mask) * scale) * alpha;
            planes.WriteBlock(column, red, green, blue, alpha);
        }

        return column;
    }

    /// <summary>Transposes four rows of packed channel samples into four planar vectors.</summary>
    /// <param name="pixels">The packed scanline samples.</param>
    /// <param name="planes">The destination plane layout.</param>
    /// <param name="width">The number of pixels in the scanline.</param>
    /// <returns>The index of the first scalar pixel.</returns>
    private static int WriteFloatBlocks(ReadOnlySpan<float> pixels, OpenExrEncoderPlanes planes, int width)
    {
        ref var input = ref MemoryMarshal.GetReference(pixels);
        var column = 0;
        for (; column <= width - Vector128<float>.Count; column += Vector128<float>.Count)
        {
            var offset = column * ImageSize.PixelBytes;
            var first = Vector128.LoadUnsafe(ref input, (nuint)offset).AsByte();
            var second = Vector128.LoadUnsafe(ref input, (nuint)(offset + (Green * ImageSize.PixelBytes))).AsByte();
            var third = Vector128.LoadUnsafe(ref input, (nuint)(offset + (Blue * ImageSize.PixelBytes))).AsByte();
            var fourth = Vector128.LoadUnsafe(ref input, (nuint)(offset + (Alpha * ImageSize.PixelBytes))).AsByte();

            // Each first-stage pair holds two channels. Combine its halves with the next pair.
            var redGreenFirst = VectorZip.LowerDoubleWords(first, second).AsSingle();
            var redGreenSecond = VectorZip.LowerDoubleWords(third, fourth).AsSingle();
            var blueAlphaFirst = VectorZip.UpperDoubleWords(first, second).AsSingle();
            var blueAlphaSecond = VectorZip.UpperDoubleWords(third, fourth).AsSingle();
            var red = Vector128.Create(redGreenFirst.GetLower(), redGreenSecond.GetLower());
            var green = Vector128.Create(redGreenFirst.GetUpper(), redGreenSecond.GetUpper());
            var blue = Vector128.Create(blueAlphaFirst.GetLower(), blueAlphaSecond.GetLower());
            var alpha = Vector128.Create(blueAlphaFirst.GetUpper(), blueAlphaSecond.GetUpper());
            planes.WriteBlock(column, red, green, blue, alpha);
        }

        return column;
    }
}
