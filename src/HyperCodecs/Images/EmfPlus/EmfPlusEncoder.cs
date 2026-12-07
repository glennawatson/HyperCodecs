// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images.Emf;

namespace HyperCodecs.Images.EmfPlus;

/// <summary>Wraps one straight-alpha bitmap in an EMF+ only metafile.</summary>
internal static class EmfPlusEncoder
{
    /// <summary>The largest chunk of raster pixels requested from the output writer.</summary>
    private const int PixelChunkBytes = 16_384;

    /// <summary>The outer header, three EMF+ comments, and outer EOF.</summary>
    private const uint OuterRecordCount = 5;

    /// <summary>The largest integer for which all smaller image dimensions are exact in an EmfPlusRectF.</summary>
    private const int MaximumExactDimension = 16_777_216;

    /// <summary>Appends an EMF+ file whose complete drawing is the input raster.</summary>
    /// <param name="pixels">Packed top-down RGBA8 pixels validated by the dispatcher.</param>
    /// <param name="size">The raster dimensions.</param>
    /// <param name="destination">The output writer.</param>
    /// <param name="cancellationToken">Cancels encoding before output and between bounded pixel blocks.</param>
    internal static void Encode(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var maximumDimension = Math.Min(EmfContainerWriter.MaximumFrameDimension, MaximumExactDimension);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(Math.Max(size.Width, size.Height), maximumDimension, nameof(size));
        const int overhead = EmfContainerWriter.EnvelopeByteCount + EmfPlusRasterWriter.CommentOverhead;
        ArgumentOutOfRangeException.ThrowIfGreaterThan(pixels.Length, int.MaxValue - overhead, nameof(pixels));

        EmfContainerWriter.WriteHeader(size, (uint)(pixels.Length + overhead), OuterRecordCount, destination);
        EmfPlusRasterWriter.WriteSettings(destination);
        EmfPlusRasterWriter.WriteBitmapHeader(destination, size, pixels.Length);
        WritePixels(pixels, destination, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        EmfPlusRasterWriter.WriteDrawing(destination, size);
        EmfContainerWriter.WriteEnd(destination);
    }

    /// <summary>Writes the bitmap in bounded blocks, preserving row order and straight alpha.</summary>
    /// <param name="pixels">The packed RGBA8 input.</param>
    /// <param name="destination">The writer at the first bitmap pixel.</param>
    /// <param name="cancellationToken">Cancels between blocks.</param>
    private static void WritePixels(ReadOnlySpan<byte> pixels, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        while (!pixels.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = Math.Min(pixels.Length, PixelChunkBytes);
            EmfPlusPixelOrder.SwapRedBlue(pixels[..count], destination.GetSpan(count));
            destination.Advance(count);
            pixels = pixels[count..];
        }
    }
}
