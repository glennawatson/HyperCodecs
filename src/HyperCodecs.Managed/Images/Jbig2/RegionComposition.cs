// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Jbig2;

/// <summary>Composes black-one region bits onto an opaque red-green-blue-alpha page.</summary>
internal static class RegionComposition
{
    /// <summary>The exclusive OR operator.</summary>
    private const byte ExclusiveOr = 0x02;

    /// <summary>The exclusive NOR operator.</summary>
    private const byte ExclusiveNor = 0x03;

    /// <summary>The number of pixels in a packed source byte.</summary>
    private const int BytePixels = 8;

    /// <summary>The number of red-green-blue-alpha pixels in one vector.</summary>
    private const int VectorPixels = 4;

    /// <summary>The lowest nibble of a source byte.</summary>
    private const byte NibbleMask = 0x0F;

    /// <summary>The mask for checking cancellation within a large row.</summary>
    private const int CancellationMask = 0xFFF;

    /// <summary>Gets opaque black as native byte order red-green-blue-alpha.</summary>
    internal static uint OpaqueBlack => BitConverter.IsLittleEndian ? 0xFF00_0000U : 0x0000_00FFU;

    /// <summary>Gets the four source-bit masks in pixel order.</summary>
    private static Vector128<uint> PixelMasks => Vector128.Create(0x08U, 0x04U, 0x02U, 0x01U);

    /// <summary>Combines the visible part of a region with the caller's red-green-blue-alpha buffer.</summary>
    /// <param name="bitmap">The packed region.</param>
    /// <param name="region">The region position and composition operator.</param>
    /// <param name="page">The page dimensions.</param>
    /// <param name="pixels">The opaque red-green-blue-alpha page pixels.</param>
    /// <param name="cancellationToken">Cancels composition.</param>
    internal static void Draw(ReadOnlySpan<byte> bitmap, GenericRegion region, ImageSize page, Span<byte> pixels, CancellationToken cancellationToken)
    {
        if (region.X >= page.Width || region.Y >= page.Height)
        {
            return;
        }

        var width = Math.Min(region.Size.Width, page.Width - (int)region.X);
        var height = Math.Min(region.Size.Height, page.Height - (int)region.Y);
        var sourceStride = BilevelBitmap.GetStride(region.Size.Width);
        var output = MemoryMarshal.Cast<byte, uint>(pixels);
        for (var row = 0; row < height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var pixelIndex = (((int)region.Y + row) * page.Width) + (int)region.X;
            DrawRow(bitmap.Slice(row * sourceStride, sourceStride), output.Slice(pixelIndex, width), region.Operation, cancellationToken);
        }
    }

    /// <summary>Packs a page rectangle for use as a direct refinement reference.</summary>
    /// <param name="region">The rectangle and its location on the page.</param>
    /// <param name="page">The page dimensions.</param>
    /// <param name="pixels">The current red-green-blue-alpha page.</param>
    /// <param name="cancellationToken">Cancels copying.</param>
    /// <returns>The packed reference and its rental.</returns>
    internal static RegionBitmap Snapshot(GenericRegion region, ImageSize page, ReadOnlySpan<byte> pixels, CancellationToken cancellationToken)
    {
        // Only cancellation can interrupt the copy, and a rental that is not returned to the pool is simply replaced later.
        var bitmap = RegionBitmap.Rent(region);
        SnapshotCore(region, page, MemoryMarshal.Cast<byte, uint>(pixels), bitmap.Pixels, cancellationToken);
        return bitmap;
    }

    /// <summary>Applies the operator to black-one source and destination values.</summary>
    /// <param name="destination">The page's current pixel.</param>
    /// <param name="source">The region's pixel.</param>
    /// <param name="operation">The composition operator.</param>
    /// <returns>The combined black-one pixel.</returns>
    internal static bool Combine(bool destination, bool source, byte operation) => operation switch
    {
        0 => destination || source,
        1 => destination && source,
        ExclusiveOr => destination ^ source,
        ExclusiveNor => destination == source,
        _ => source,
    };

    /// <summary>Writes black-one bits for the visible part of the reference rectangle.</summary>
    /// <param name="region">The rectangle and its location.</param>
    /// <param name="page">The page dimensions.</param>
    /// <param name="pixels">The page's native-order red-green-blue-alpha pixels.</param>
    /// <param name="bitmap">The packed reference output.</param>
    /// <param name="cancellationToken">Cancels copying.</param>
    private static void SnapshotCore(
        GenericRegion region,
        ImageSize page,
        ReadOnlySpan<uint> pixels,
        Span<byte> bitmap,
        CancellationToken cancellationToken)
    {
        bitmap.Clear();
        if (region.X >= page.Width || region.Y >= page.Height)
        {
            return;
        }

        var width = Math.Min(region.Size.Width, page.Width - (int)region.X);
        var height = Math.Min(region.Size.Height, page.Height - (int)region.Y);
        var stride = BilevelBitmap.GetStride(region.Size.Width);
        for (var row = 0; row < height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var pixelIndex = (((int)region.Y + row) * page.Width) + (int)region.X;
            var destination = bitmap.Slice(row * stride, stride);
            PackReferenceRow(pixels.Slice(pixelIndex, width), destination, cancellationToken);
        }
    }

    /// <summary>Converts opaque red-green-blue-alpha pixels to packed black-one bits.</summary>
    /// <param name="pixels">The visible source pixels.</param>
    /// <param name="row">The zero-initialized reference row.</param>
    /// <param name="cancellationToken">Cancels copying.</param>
    private static void PackReferenceRow(ReadOnlySpan<uint> pixels, Span<byte> row, CancellationToken cancellationToken)
    {
        for (var column = 0; column < pixels.Length; column++)
        {
            if ((column & CancellationMask) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            BilevelBitmap.Set(row, column, pixels[column] == OpaqueBlack ? 1 : 0);
        }
    }

    /// <summary>Composes byte-aligned groups of eight pixels and a scalar tail.</summary>
    /// <param name="source">One packed region row.</param>
    /// <param name="destination">The visible part of the red-green-blue-alpha row.</param>
    /// <param name="operation">The composition operator.</param>
    /// <param name="cancellationToken">Cancels composition.</param>
    private static void DrawRow(ReadOnlySpan<byte> source, Span<uint> destination, byte operation, CancellationToken cancellationToken)
    {
        var column = Vector128.IsHardwareAccelerated ? DrawVectors(source, destination, operation, cancellationToken) : 0;
        for (; column < destination.Length; column++)
        {
            if ((column & CancellationMask) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            var black = BilevelBitmap.Get(source, 0, column, 0) != 0;
            var destinationBlack = destination[column] == OpaqueBlack;
            destination[column] = Combine(destinationBlack, black, operation) ? OpaqueBlack : uint.MaxValue;
        }
    }

    /// <summary>Composes two four-pixel vectors for each complete packed source byte.</summary>
    /// <param name="source">The packed row.</param>
    /// <param name="destination">The red-green-blue-alpha row.</param>
    /// <param name="operation">The composition operator.</param>
    /// <param name="cancellationToken">Cancels composition.</param>
    /// <returns>The number of pixels processed.</returns>
    private static int DrawVectors(ReadOnlySpan<byte> source, Span<uint> destination, byte operation, CancellationToken cancellationToken)
    {
        var vectorEnd = destination.Length - (destination.Length % BytePixels);
        ref var output = ref MemoryMarshal.GetReference(destination);
        for (var column = 0; column < vectorEnd; column += BytePixels)
        {
            if ((column & CancellationMask) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            var packed = source[column / BytePixels];
            DrawVector(packed >> VectorPixels, ref output, column, operation);
            DrawVector(packed & NibbleMask, ref output, column + VectorPixels, operation);
        }

        return vectorEnd;
    }

    /// <summary>Composes a nibble of region pixels and writes four opaque red-green-blue-alpha pixels.</summary>
    /// <param name="nibble">Four black-one source bits from high to low.</param>
    /// <param name="destination">The first pixel in the output row.</param>
    /// <param name="column">The first column in the vector.</param>
    /// <param name="operation">The composition operator.</param>
    private static void DrawVector(int nibble, ref uint destination, int column, byte operation)
    {
        var alpha = Vector128.Create(OpaqueBlack);
        var incoming = ~Vector128.Equals(Vector128.Create((uint)nibble) & PixelMasks, Vector128<uint>.Zero);
        var previous = Vector128.Equals(Vector128.LoadUnsafe(ref destination, (nuint)column), alpha);
        var combined = operation switch
        {
            0 => previous | incoming,
            1 => previous & incoming,
            ExclusiveOr => previous ^ incoming,
            ExclusiveNor => ~(previous ^ incoming),
            _ => incoming,
        };
        (~combined | alpha).StoreUnsafe(ref destination, (nuint)column);
    }
}
