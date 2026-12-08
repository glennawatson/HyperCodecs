// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images.Avif;

namespace HyperCodecs.Images;

/// <summary>Reads AVIF dimensions and extracts directly coded primary AV1 items.</summary>
public static class AvifImages
{
    /// <summary>Reads the primary item's dimensions after clean aperture cropping and rotation.</summary>
    /// <param name="source">The complete AVIF file.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The display dimensions in pixels.</returns>
    /// <exception cref="InvalidDataException">The file has an invalid primary image header.</exception>
    /// <exception cref="NotSupportedException">The file does not contain item-based image metadata.</exception>
    public static ImageSize GetSize(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        var metadata = AvifPrimaryItem.GetMetadata(source, cancellationToken);
        var primaryItem = AvifPrimaryItem.ReadIdentifier(source, metadata, cancellationToken);
        return AvifProperties.ReadSize(source, metadata, primaryItem, untransformedOnly: false, cancellationToken);
    }

    /// <summary>Measures the compressed AV1 payload of the primary coded item.</summary>
    /// <param name="source">The complete AVIF file.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The number of bytes written by <see cref="CopyPrimaryAv1"/>.</returns>
    public static int GetPrimaryAv1ByteCount(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        var item = FindPrimaryAv1(source, cancellationToken);
        return AvifItemLocations.Measure(source, item, cancellationToken);
    }

    /// <summary>Copies the primary coded item as stored, without auxiliary images or container properties.</summary>
    /// <param name="source">The complete AVIF file.</param>
    /// <param name="destination">The output buffer, which must not overlap the source.</param>
    /// <param name="cancellationToken">Cancels parsing or copying.</param>
    /// <returns>The number of AV1 bytes copied.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The destination is too short.</exception>
    /// <exception cref="ArgumentException">The destination overlaps the source.</exception>
    /// <exception cref="NotSupportedException">The primary item is not a directly stored, unprotected AV1 image.</exception>
    public static int CopyPrimaryAv1(ReadOnlySpan<byte> source, Span<byte> destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (source.Overlaps(destination))
        {
            throw new ArgumentException("The source and destination must not overlap.", nameof(destination));
        }

        var item = FindPrimaryAv1(source, cancellationToken);
        var length = AvifItemLocations.Measure(source, item, cancellationToken);
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, length, nameof(destination));

        AvifItemLocations.Copy(source, item, destination, cancellationToken);
        return length;
    }

    /// <summary>Decodes untransformed 8-bit monochrome AVIF images with one prediction block per coded item.</summary>
    /// <param name="source">The complete AVIF file.</param>
    /// <param name="destination">The packed RGBA output buffer.</param>
    /// <param name="cancellationToken">Cancels parsing or decoding.</param>
    /// <returns>The decoded dimensions in pixels.</returns>
    /// <exception cref="NotSupportedException">The primary item is not a supported AV1 image or HEIF grid.</exception>
    internal static ImageSize Decode(ReadOnlySpan<byte> source, Span<byte> destination, CancellationToken cancellationToken)
    {
        var metadata = AvifPrimaryItem.GetMetadata(source, cancellationToken);
        var primary = AvifPrimaryItem.ReadIdentifier(source, metadata, cancellationToken);
        var type = AvifPrimaryItem.ReadType(source, metadata, primary, cancellationToken);
        if (type is not (AvifPrimaryItem.Av1 or AvifPrimaryItem.Grid))
        {
            throw new NotSupportedException("The AVIF primary item is not an unprotected AV1 image or HEIF grid.");
        }

        var size = AvifProperties.ReadSize(source, metadata, primary, untransformedOnly: true, cancellationToken);
        if (type == AvifPrimaryItem.Grid)
        {
            AvifGridDecoder.Decode(source, metadata, primary, size, destination, cancellationToken);
            return size;
        }

        AvifPrimaryItem.RequireNoReferences(source, metadata, cancellationToken);
        var item = AvifItemLocations.Find(source, metadata, primary, cancellationToken);
        var target = new Av1RasterTarget(size, size, size.Width);
        DecodeItem(source, in item, in target, destination, cancellationToken);
        return size;
    }

    /// <summary>Decodes a coded AV1 item from one or more extents.</summary>
    /// <param name="source">The AVIF file bytes.</param>
    /// <param name="item">The location and extent table for the coded item.</param>
    /// <param name="target">The coded dimensions and visible raster layout.</param>
    /// <param name="destination">The packed RGBA output buffer.</param>
    /// <param name="cancellationToken">Cancels extraction or decoding.</param>
    internal static void DecodeItem(ReadOnlySpan<byte> source, in AvifItemLocation item, in Av1RasterTarget target, Span<byte> destination, CancellationToken cancellationToken)
    {
        if (item.ExtentCount == 1)
        {
            Av1StillImage.Decode(AvifItemLocations.ReadSingle(source, in item, cancellationToken), in target, destination, cancellationToken);
        }
        else
        {
            DecodeExtents(source, in item, in target, destination, cancellationToken);
        }
    }

    /// <summary>Joins noncontiguous AV1 extents before decoding.</summary>
    /// <param name="source">The AVIF file bytes.</param>
    /// <param name="item">The location and extent table for the primary item.</param>
    /// <param name="target">The coded dimensions and visible raster layout.</param>
    /// <param name="destination">The packed RGBA output buffer.</param>
    /// <param name="cancellationToken">Cancels extraction or decoding.</param>
    /// <exception cref="NotSupportedException">Repeated extents would expand the item beyond the size of its file.</exception>
    private static void DecodeExtents(ReadOnlySpan<byte> source, in AvifItemLocation item, in Av1RasterTarget target, Span<byte> destination, CancellationToken cancellationToken)
    {
        var length = AvifItemLocations.Measure(source, item, cancellationToken);
        if (length > source.Length)
        {
            throw new NotSupportedException("AVIF decoding does not support repeated extents larger than their containing file.");
        }

        var buffer = ArrayPool<byte>.Shared.Rent(length);
        try
        {
            var compressed = buffer.AsSpan(0, length);
            AvifItemLocations.Copy(source, item, compressed, cancellationToken);
            Av1StillImage.Decode(compressed, in target, destination, cancellationToken);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>Locates the extents of a directly coded AV1 primary item.</summary>
    /// <param name="source">The complete AVIF file.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The item's source region and extent table.</returns>
    private static AvifItemLocation FindPrimaryAv1(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        var metadata = AvifPrimaryItem.GetMetadata(source, cancellationToken);
        var primaryItem = AvifPrimaryItem.ReadIdentifier(source, metadata, cancellationToken);
        AvifPrimaryItem.RequireAv1(source, metadata, primaryItem, cancellationToken);
        return AvifItemLocations.Find(source, metadata, primaryItem, cancellationToken);
    }
}
