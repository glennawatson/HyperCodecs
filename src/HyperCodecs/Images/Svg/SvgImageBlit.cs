// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Svg;

/// <summary>Composites a raster matching the destination pixel grid.</summary>
internal static class SvgImageBlit
{
    /// <summary>The blue channel's RGBA byte offset.</summary>
    private const int BlueChannel = 2;

    /// <summary>Selects alpha from a native word containing one RGBA pixel.</summary>
    private static readonly Vector128<uint> AlphaMask = Vector128.Create(BitConverter.IsLittleEndian ? 0xFF000000U : 0x000000FFU);

    /// <summary>Composites a full aligned raster, selecting common alpha cases together.</summary>
    /// <param name="source">The straight-alpha raster to overlay.</param>
    /// <param name="surface">The matching destination and cancellation token.</param>
    internal static void Composite(ReadOnlySpan<byte> source, SvgSurface surface)
    {
        var stride = surface.Size.Width * ImageSize.PixelBytes;
        for (var offset = 0; offset < source.Length; offset += stride)
        {
            surface.CancellationToken.ThrowIfCancellationRequested();
            Row(source.Slice(offset, stride), surface.Pixels.Slice(offset, stride));
        }
    }

    /// <summary>Normalizes fully transparent samples on a directly decoded empty backdrop.</summary>
    /// <param name="pixels">The direct PNG output.</param>
    /// <param name="size">The output dimensions.</param>
    /// <param name="cancellationToken">Cancels normalization between rows.</param>
    internal static void ClearTransparent(Span<byte> pixels, ImageSize size, CancellationToken cancellationToken)
    {
        var words = MemoryMarshal.Cast<byte, uint>(pixels);
        for (var offset = 0; offset < words.Length; offset += size.Width)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ClearRow(words.Slice(offset, size.Width));
        }
    }

    /// <summary>Clears all four channels where the alpha channel is zero.</summary>
    /// <param name="row">The packed pixels in one row.</param>
    private static void ClearRow(Span<uint> row)
    {
        var index = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            ref var start = ref MemoryMarshal.GetReference(row);
            for (; index <= row.Length - Vector128<uint>.Count; index += Vector128<uint>.Count)
            {
                var pixels = Vector128.LoadUnsafe(ref start, (nuint)index);
                (pixels & ~Vector128.Equals(pixels & AlphaMask, Vector128<uint>.Zero)).StoreUnsafe(ref start, (nuint)index);
            }
        }

        var alpha = AlphaMask.GetElement(0);
        for (; index < row.Length; index++)
        {
            if ((row[index] & alpha) == 0)
            {
                row[index] = 0;
            }
        }
    }

    /// <summary>Transfers a row, blending only blocks that overlap partially transparent paint.</summary>
    /// <param name="source">The overlay row.</param>
    /// <param name="target">The backdrop row.</param>
    private static void Row(ReadOnlySpan<byte> source, Span<byte> target)
    {
        var offset = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            var overlay = MemoryMarshal.Cast<byte, uint>(source);
            var backdrop = MemoryMarshal.Cast<byte, uint>(target);
            for (; offset <= overlay.Length - Vector128<uint>.Count; offset += Vector128<uint>.Count)
            {
                var foreground = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(overlay), (nuint)offset);
                var background = Vector128.LoadUnsafe(ref MemoryMarshal.GetReference(backdrop), (nuint)offset);
                var alpha = foreground & AlphaMask;
                var transparent = Vector128.Equals(alpha, Vector128<uint>.Zero);
                var replace = Vector128.Equals(alpha, AlphaMask) | Vector128.Equals(background & AlphaMask, Vector128<uint>.Zero);
                if (Vector128.EqualsAll(transparent | replace, Vector128<uint>.AllBitsSet))
                {
                    Vector128.ConditionalSelect(transparent, background, foreground).StoreUnsafe(ref MemoryMarshal.GetReference(backdrop), (nuint)offset);
                }
                else
                {
                    var byteOffset = offset * ImageSize.PixelBytes;
                    Pixels(source.Slice(byteOffset, Vector128<byte>.Count), target.Slice(byteOffset, Vector128<byte>.Count));
                }
            }
        }

        var tail = offset * ImageSize.PixelBytes;
        Pixels(source[tail..], target[tail..]);
    }

    /// <summary>Composites pixels which do not use a vector selection.</summary>
    /// <param name="source">The packed source pixels.</param>
    /// <param name="target">The packed backdrop pixels.</param>
    private static void Pixels(ReadOnlySpan<byte> source, Span<byte> target)
    {
        for (var offset = 0; offset < source.Length; offset += ImageSize.PixelBytes)
        {
            var pixel = source.Slice(offset, ImageSize.PixelBytes);
            if (pixel[^1] != 0)
            {
                SvgRaster.Over(target[offset..], new(pixel[0], pixel[1], pixel[BlueChannel], pixel[^1]), 1, SvgSamples.AllLanes);
            }
        }
    }
}
