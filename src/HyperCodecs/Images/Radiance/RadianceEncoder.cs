// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Radiance;

/// <summary>Writes top-down Radiance pictures as planar runs or flat RGBE pixels.</summary>
internal static class RadianceEncoder
{
    /// <summary>The minimum scanline length for planar RGBE packets.</summary>
    private const int MinimumPlanarWidth = 8;

    /// <summary>The maximum scanline length representable in the planar row marker.</summary>
    private const int MaximumPlanarWidth = 32_767;

    /// <summary>The number of bytes in an encoded RGBE pixel.</summary>
    private const int PixelBytes = sizeof(uint);

    /// <summary>The largest flat output request, in pixels.</summary>
    private const int FlatChunkPixels = 4_096;

    /// <summary>Space for the maximum ASCII header, including optional primaries and two decimal Int32 dimensions.</summary>
    private const int HeaderCapacity = 128;

    /// <summary>Writes HDR samples in standard Radiance RGB.</summary>
    /// <param name="pixels">The validated shape of the packed linear pixel buffer.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="destination">The writer receiving the image.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void EncodeLinear(ReadOnlySpan<Vector3> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken) =>
        Encode(pixels, [], size, destination, cancellationToken);

    /// <summary>Linearizes sRGB bytes and writes their RGB samples without compositing alpha.</summary>
    /// <param name="pixels">The validated, packed, top-down, straight RGBA8 pixels.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="destination">The writer receiving the image.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void EncodeRedGreenBlueAlpha(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken) =>
        Encode([], pixels, size, destination, cancellationToken);

    /// <summary>Writes the header and selects the scanline representation for this width.</summary>
    /// <param name="linear">The HDR source, or empty when writing byte pixels.</param>
    /// <param name="redGreenBlueAlpha">The sRGB source, or empty when writing float pixels.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="destination">The writer receiving the image.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    private static void Encode(ReadOnlySpan<Vector3> linear, ReadOnlySpan<byte> redGreenBlueAlpha, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        WriteHeader(size, destination, srgb: !redGreenBlueAlpha.IsEmpty, cancellationToken);
        if (size.Width is >= MinimumPlanarWidth and <= MaximumPlanarWidth)
        {
            WritePlanar(linear, redGreenBlueAlpha, size, destination, cancellationToken);
        }
        else
        {
            WriteFlat(linear, redGreenBlueAlpha, size, destination, cancellationToken);
        }
    }

    /// <summary>Writes an invariant header with the standard top-down resolution order.</summary>
    /// <param name="size">The image dimensions.</param>
    /// <param name="destination">The writer receiving the header.</param>
    /// <param name="srgb">Whether to declare sRGB primaries instead of the Radiance defaults.</param>
    /// <param name="cancellationToken">Cancels writing the header.</param>
    private static void WriteHeader(ImageSize size, IBufferWriter<byte> destination, bool srgb, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var header = destination.GetSpan(HeaderCapacity);
        var prefix = srgb
            ? "#?RADIANCE\nFORMAT=32-bit_rle_rgbe\nPRIMARIES=0.640 0.330 0.300 0.600 0.150 0.060 0.3127 0.3290\n\n"u8
            : "#?RADIANCE\nFORMAT=32-bit_rle_rgbe\n\n"u8;
        prefix.CopyTo(header);

        // HeaderCapacity holds the longest prefix and two Int32 dimensions, so writing the resolution cannot run out of room.
        var resolution = header[prefix.Length..];
        var heightLabel = "-Y "u8;
        var widthLabel = " +X "u8;
        heightLabel.CopyTo(resolution);
        var length = heightLabel.Length;
        _ = size.Height.TryFormat(resolution[length..], out var written, default, CultureInfo.InvariantCulture);
        length += written;
        widthLabel.CopyTo(resolution[length..]);
        length += widthLabel.Length;
        _ = size.Width.TryFormat(resolution[length..], out written, default, CultureInfo.InvariantCulture);
        length += written;
        resolution[length] = (byte)'\n';
        length++;

        destination.Advance(prefix.Length + length);
    }

    /// <summary>Writes flat pixels in bounded chunks without renting a full scanline.</summary>
    /// <param name="linear">The packed linear RGB source.</param>
    /// <param name="redGreenBlueAlpha">The packed sRGB RGBA8 source.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="destination">The writer receiving the pixels.</param>
    /// <param name="cancellationToken">Cancels raster writing.</param>
    private static void WriteFlat(ReadOnlySpan<Vector3> linear, ReadOnlySpan<byte> redGreenBlueAlpha, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        var end = size.Width * size.Height;
        var start = 0;
        while (start < end)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = Math.Min(end - start, FlatChunkPixels);
            var bytes = count * PixelBytes;
            Quantize(linear, redGreenBlueAlpha, start, destination.GetSpan(bytes)[..bytes], cancellationToken);
            destination.Advance(bytes);
            start += count;
        }
    }

    /// <summary>Reuses one RGBE scanline and one byte plane while writing planar rows.</summary>
    /// <param name="linear">The packed linear RGB source.</param>
    /// <param name="redGreenBlueAlpha">The packed sRGB RGBA8 source.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="destination">The writer receiving the scanlines.</param>
    /// <param name="cancellationToken">Cancels raster writing.</param>
    private static void WritePlanar(ReadOnlySpan<Vector3> linear, ReadOnlySpan<byte> redGreenBlueAlpha, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        var rowBytes = size.Width * PixelBytes;
        var buffer = ArrayPool<byte>.Shared.Rent(rowBytes + size.Width);
        try
        {
            var row = buffer.AsSpan(0, rowBytes);
            var plane = buffer.AsSpan(rowBytes, size.Width);
            for (var y = 0; y < size.Height; y++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Quantize(linear, redGreenBlueAlpha, y * size.Width, row, cancellationToken);
                RadiancePlanarWriter.Write(row, plane, destination, cancellationToken);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>Converts the selected input shape to four-byte RGBE pixels.</summary>
    /// <param name="linear">The packed linear RGB source.</param>
    /// <param name="redGreenBlueAlpha">The packed sRGB RGBA8 source.</param>
    /// <param name="start">The first input pixel in this batch.</param>
    /// <param name="target">The exact encoded bytes in this batch.</param>
    /// <param name="cancellationToken">Cancels sample conversion.</param>
    private static void Quantize(ReadOnlySpan<Vector3> linear, ReadOnlySpan<byte> redGreenBlueAlpha, int start, Span<byte> target, CancellationToken cancellationToken)
    {
        if (linear.IsEmpty)
        {
            RadianceQuantizer.WriteRedGreenBlueAlpha(redGreenBlueAlpha.Slice(start * ImageSize.PixelBytes, target.Length), target, cancellationToken);
        }
        else
        {
            RadianceQuantizer.WriteLinear(linear.Slice(start, target.Length / PixelBytes), target, cancellationToken);
        }
    }
}
