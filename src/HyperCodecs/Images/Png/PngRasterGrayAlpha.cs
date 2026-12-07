// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Png;

/// <summary>Expands PNG gray and alpha pairs to straight BGRA without staging the row.</summary>
internal static class PngRasterGrayAlpha
{
    /// <summary>The number of gray and alpha samples in a pixel.</summary>
    private const int Channels = 2;

    /// <summary>Repeats grayscale samples into the low three bytes of a BGRA pixel.</summary>
    private const uint GrayRepeat = 0x0001_0101;

    /// <summary>The bit position of the alpha byte.</summary>
    private const int AlphaShift = (ImageSize.PixelBytes - 1) * PngHeader.ByteBits;

    /// <summary>Expands the first four gray and alpha pairs from a vector.</summary>
    private static readonly Vector128<byte> Lower = Vector128.Create((byte)0, 0, 0, 1, 2, 2, 2, 3, 4, 4, 4, 5, 6, 6, 6, 7);

    /// <summary>Expands the last four gray and alpha pairs from a vector.</summary>
    private static readonly Vector128<byte> Upper = Vector128.Create((byte)8, 8, 8, 9, 10, 10, 10, 11, 12, 12, 12, 13, 14, 14, 14, 15);

    /// <summary>Writes the high bytes of gray and opacity to each BGRA pixel in a PNG pass.</summary>
    /// <param name="source">The adjacent gray and alpha samples in the scanline.</param>
    /// <param name="target">The BGRA destination starting at the first pass pixel.</param>
    /// <param name="depth">The number of bits in each original sample.</param>
    /// <param name="step">The distance in pixels between pass samples.</param>
    internal static void Write(ReadOnlySpan<byte> source, Span<byte> target, int depth, int step)
    {
        var sampleBytes = depth / PngHeader.ByteBits;
        if (step == 1 && Vector128.IsHardwareAccelerated)
        {
            var blockBytes = Vector128<byte>.Count * sampleBytes;
            while (source.Length >= blockBytes)
            {
                var pairs = sampleBytes == 1 ? Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(source)) : PngRasterRows.ReadHighBytes(source);
                ref var output = ref MemoryMarshal.GetReference(target);
                Vector128.Shuffle(pairs, Lower).StoreUnsafe(ref output);
                Vector128.Shuffle(pairs, Upper).StoreUnsafe(ref output, (nuint)Vector128<byte>.Count);
                source = source[blockBytes..];
                target = target[PngRasterRows.WideBlockBytes..];
            }
        }

        var sourceStride = sampleBytes * Channels;
        var targetStride = step * ImageSize.PixelBytes;
        var destination = 0;
        for (var offset = 0; offset < source.Length; offset += sourceStride)
        {
            var pixel = (source[offset] * GrayRepeat) | ((uint)source[offset + sampleBytes] << AlphaShift);
            BinaryPrimitives.WriteUInt32LittleEndian(target[destination..], pixel);
            destination += targetStride;
        }
    }
}
